<!--
  页面说明：代码生成器页（system/codegen）。
  对应后端：CodeGenController（接口封装在 src/api/system 的 getCodeGenTables、getCodeGenColumns、generateCode 等）。
  核心流程：① 左侧展示数据库表清单并支持关键字过滤，点击表行选中；② 右侧配置实体名、模块名、菜单名与父级菜单，
  并展示所选表的字段列；③ 点击生成调用后端按模板输出实体/控制器/前端页面等文件内容与菜单 SQL，
  结果以文件标签页形式预览并支持一键复制，历史表记录每次生成结果。
-->
<template>
  <div class="codegen-page">
    <a-card class="page-card" :bordered="false" :title="t('codegen.title')">
      <!-- 主体左右分栏：左侧选择数据库表，右侧配置生成参数并预览字段 -->
      <a-row :gutter="16">
        <a-col :xs="24" :lg="8">
          <!-- 数据库表选择区：支持按表名过滤，点击行触发 selectTable 加载该表字段 -->
          <div class="panel-title">{{ t('codegen.tables') }} ({{ filteredTables.length }})</div>
          <a-input
            v-model:value="tableFilter"
            :placeholder="t('codegen.tableSearch')"
            allow-clear
            style="margin-bottom: 12px"
          />
          <app-data-table @refresh="reloadAll"
            row-key="tableName"
            size="small"
            data-testid="codegen-table-list"
            :columns="tableColumns"
            :data-source="filteredTables"
            :pagination="{ pageSize: 8, size: 'small' }"
            :custom-row="customTableRow"
            :row-class-name="rowClassName"
          >
            <!-- 页面级刷新按钮统一放在表格工具栏左侧，重新加载数据表、生成历史与菜单树 -->
            <template #toolbar-buttons>
              <a-button :loading="loading" @click="reloadAll">
                <template #icon><ReloadOutlined /></template>
                {{ t('codegen.refresh') }}
              </a-button>
            </template>
          </app-data-table>
        </a-col>

        <a-col :xs="24" :lg="16">
          <!-- 代码生成配置区：实体名/模块名/菜单名/父级菜单及所选表字段列表 -->
          <div class="panel-title">{{ t('codegen.config') }}</div>
          <a-form layout="vertical" :model="form">
            <a-row :gutter="16">
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.tableName')">
                  <a-input v-model:value="form.tableName" readonly data-testid="codegen-table-name" />
                  <!-- 选中数据表的中文注释，便于在生成配置区确认当前操作的业务表用途 -->
                  <div v-if="selectedTableComment" class="selected-table-comment" data-testid="codegen-table-comment">
                    {{ selectedTableComment }}
                  </div>
                </a-form-item>
              </a-col>
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.entityName')">
                  <a-input v-model:value="form.entityName" placeholder="SysDemo" data-testid="codegen-entity" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.moduleName')">
                  <a-input v-model:value="form.moduleName" placeholder="system" data-testid="codegen-module" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.menuName')">
                  <a-input v-model:value="form.menuName" placeholder="演示管理" data-testid="codegen-menu-name" />
                </a-form-item>
              </a-col>
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.parentMenu')">
                  <a-tree-select
                    v-model:value="form.parentMenuId"
                    :tree-data="menuTreeSelect"
                    allow-clear
                    tree-default-expand-all
                    :dropdown-style="{ maxHeight: '300px', overflow: 'auto' }"
                    style="width: 100%"
                  />
                </a-form-item>
              </a-col>
            </a-row>

            <div class="panel-subtitle">{{ t('codegen.columns') }} ({{ columns.length }})</div>
            <app-data-table @refresh="reloadAll"
              row-key="columnName"
              size="small"
              :columns="columnColumns"
              :data-source="columns"
              :pagination="{ pageSize: 5, size: 'small' }"
            />

            <!-- 生成操作区：未选择表或缺少生成权限时禁用按钮，提示文字说明生成所需条件 -->
            <div class="generate-actions">
              <a-button
                type="primary"
                :disabled="!form.tableName || !canGenerate"
                :loading="generating"
                data-testid="codegen-generate"
                @click="handleGenerate"
              >
                {{ t('codegen.generate') }}
              </a-button>
              <span class="hint">{{ t('codegen.hint') }}</span>
            </div>
          </a-form>
        </a-col>
      </a-row>
    </a-card>

    <!-- 生成结果区：按文件路径分标签展示生成代码，并单独展示待执行的菜单 SQL -->
    <a-card
      v-if="result"
      class="page-card"
      :bordered="false"
      :title="t('codegen.result')"
      data-testid="codegen-result"
    >
      <a-alert
        type="success"
        show-icon
        :message="t('codegen.resultMessage', '', { entity: result.entityName, count: result.files.length })"
        style="margin-bottom: 12px"
      >
        <template #description>
          <div data-testid="codegen-write-status">
            <div v-if="result.filesWritten">{{ t('codegen.writtenTo', '', { path: result.outputRoot || '' }) }}</div>
            <div v-else>{{ t('codegen.notWritten') }}</div>
            <div v-if="result.menuId">
              {{ result.menuCreated ? t('codegen.menuCreated', '', { id: result.menuId }) : t('codegen.menuUpdated', '', { id: result.menuId }) }}
              · {{ t('codegen.menuRefreshTip') }}
            </div>
          </div>
        </template>
      </a-alert>
      <a-tabs v-model:active-key="activeFileKey">
        <a-tab-pane v-for="file in result.files" :key="file.path" :tab="file.path">
          <div class="file-actions">
            <a-tag>{{ file.language }}</a-tag>
            <a-button size="small" @click="copyText(file.content)">{{ t('codegen.copy') }}</a-button>
          </div>
          <pre class="code-block">{{ file.content }}</pre>
        </a-tab-pane>
      </a-tabs>

      <div class="panel-subtitle">{{ t('codegen.menuSql') }}</div>
      <div class="file-actions">
        <a-button size="small" @click="copyText(result.menuSql)">{{ t('codegen.copy') }}</a-button>
      </div>
      <pre class="code-block" data-testid="codegen-menu-sql">{{ result.menuSql }}</pre>
    </a-card>

    <!-- 生成历史区：记录最近各次生成的实体、表名、模块与产出文件数 -->
    <a-card class="page-card" :bordered="false" :title="t('codegen.history')">
      <app-data-table @refresh="reloadAll"
        row-key="id"
        size="small"
        :columns="historyColumns"
        :data-source="history"
        :pagination="{ pageSize: 5, size: 'small' }"
      />
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { ReloadOutlined } from '@ant-design/icons-vue';
import {
  generateCode,
  getCodeGenColumns,
  getCodeGenHistory,
  getCodeGenTables,
  getMenuTree,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { useLocaleStore } from '../../../stores/locale';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const localeStore = useLocaleStore();
// 国际化翻译快捷方法：按语言包 key 取文案，缺失时回退到 fallback 并支持 {占位符} 参数替换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 是否拥有代码生成权限（system:codegen:generate），无权限时“生成”按钮置灰
const canGenerate = computed(() => userStore.hasPermission('system:codegen:generate'));

// 页面基础数据（表、历史、菜单）加载中标志
const loading = ref(false);
// 代码生成请求处理中标志，控制“生成”按钮 loading 并防止重复提交
const generating = ref(false);
// 数据库表清单，每项含 tableName、columnCount、entityNameSuggestion
const tables = ref([]);
// 当前选中表的字段列信息（columnName、dataType、isNullable、isPrimaryKey 等）
const columns = ref([]);
// 代码生成历史记录列表
const history = ref([]);
// 后端菜单树原始数据，用于构建“父级菜单”下拉树
const menus = ref([]);
// 最近一次生成结果：含 entityName、files（path/language/content）、menuSql
const result = ref(null);
// 生成结果区当前激活的文件标签页 key（对应 file.path）
const activeFileKey = ref('');
// 表清单本地过滤关键字（按表名模糊匹配，仅前端过滤已加载的表）
const tableFilter = ref('');

// 生成参数表单：tableName 为只读选中表名，entityName/moduleName/menuName 为生成目标命名，parentMenuId 指定生成菜单挂载位置
const form = reactive({
  tableName: '',
  entityName: '',
  moduleName: 'system',
  menuName: '',
  parentMenuId: undefined,
});

// 当前选中数据表的中文注释：从表清单中按表名匹配，显示在生成配置“表名”下方，帮助确认业务表用途
const selectedTableComment = computed(() => {
  if (!form.tableName) return '';
  return tables.value.find((item) => item.tableName === form.tableName)?.comment || '';
});

// 根据 tableFilter 实时过滤后的表列表：空关键字返回全部表，否则按表名不区分大小写包含匹配
const filteredTables = computed(() => {
  const keyword = tableFilter.value.trim().toLowerCase();
  if (!keyword) {
    return tables.value;
  }
  return tables.value.filter((item) => item.tableName.toLowerCase().includes(keyword));
});

// 左侧表清单表格列（表名、表注释、字段数），列标题随语言切换，表注释支持省略与悬停查看全文
const tableColumns = computed(() => [
  { title: t('codegen.tableName'), dataIndex: 'tableName', key: 'tableName', width: 150, ellipsis: true },
  { title: t('codegen.tableComment'), dataIndex: 'comment', key: 'comment', ellipsis: true },
  { title: t('codegen.columnCount'), dataIndex: 'columnCount', key: 'columnCount', width: 64 },
]);

// 右侧字段列表表格列：展示字段名、字段注释、数据类型、是否可空、是否主键
const columnColumns = computed(() => [
  { title: t('codegen.columnName'), dataIndex: 'columnName', key: 'columnName', width: 140, ellipsis: true },
  { title: t('codegen.columnComment'), dataIndex: 'comment', key: 'comment', ellipsis: true },
  { title: t('codegen.dataType'), dataIndex: 'dataType', key: 'dataType', width: 110, ellipsis: true },
  { title: t('codegen.nullable'), dataIndex: 'isNullable', key: 'isNullable', width: 70 },
  { title: t('codegen.primaryKey'), dataIndex: 'isPrimaryKey', key: 'isPrimaryKey', width: 70 },
]);

// 生成历史表格列：实体名、表名、模块、产出文件数、生成时间
const historyColumns = computed(() => [
  { title: t('codegen.entityName'), dataIndex: 'entityName', key: 'entityName' },
  { title: t('codegen.tableName'), dataIndex: 'tableName', key: 'tableName' },
  { title: t('codegen.moduleName'), dataIndex: 'moduleName', key: 'moduleName' },
  { title: t('codegen.result'), dataIndex: 'fileCount', key: 'fileCount', width: 80 },
  { title: t('codegen.historyTime'), dataIndex: 'createTime', key: 'createTime', width: 170 },
]);

// 递归把后端菜单树转换为 TreeSelect 数据：过滤按钮类型菜单（type === 3），节点标题优先取国际化菜单名
function buildMenuOptions(nodes) {
  return (nodes || [])
    .filter((node) => node.type !== 3)
    .map((node) => ({
      title: localeStore.t(`menu.${node.path}`, node.name),
      value: node.id,
      children: node.children?.length ? buildMenuOptions(node.children) : undefined,
    }));
}

// “父级菜单”TreeSelect 使用的树形选项，随菜单数据或语言切换自动重算
const menuTreeSelect = computed(() => buildMenuOptions(menus.value));

// 在菜单树中按菜单名称递归查找节点 id，用于默认把生成菜单挂到“系统管理”下
function findMenuIdByName(nodes, name) {
  for (const node of nodes || []) {
    if (node.name === name) {
      return node.id;
    }
    const matched = findMenuIdByName(node.children, name);
    if (matched) {
      return matched;
    }
  }
  return undefined;
}

// a-table 自定义行属性：点击整行即选中该表并加载字段
function customTableRow(record) {
  return {
    onClick: () => selectTable(record),
  };
}

// 为当前选中的表所在行追加高亮样式类 selected-row
function rowClassName(record) {
  return record.tableName === form.tableName ? 'selected-row' : '';
}

// 选中某张数据库表：记录表名、带出后端建议的实体名，并请求该表字段列表；失败时清空字段
async function selectTable(record) {
  form.tableName = record.tableName;
  form.entityName = record.entityNameSuggestion || '';
  try {
    columns.value = (await getCodeGenColumns(record.tableName)) || [];
  } catch {
    columns.value = [];
  }
}

// 刷新页面全部基础数据：并行加载表清单、生成历史、菜单树，并设置默认父菜单与默认选中表
async function reloadAll() {
  loading.value = true;
  try {
    const [tableData, historyData, menuData] = await Promise.all([
      getCodeGenTables(),
      getCodeGenHistory(),
      getMenuTree(),
    ]);
    tables.value = tableData || [];
    history.value = historyData || [];
    menus.value = menuData || [];
    // 首次加载时默认将父级菜单定位到“系统管理”，用户已选择则不覆盖
    if (form.parentMenuId === undefined) {
      form.parentMenuId = findMenuIdByName(menus.value, '系统管理');
    }
    // 首次加载且尚未选表时，优先选中 sys_config，否则选表清单第一张表
    if (!form.tableName && tables.value.length > 0) {
      const preferred = tables.value.find((item) => item.tableName === 'sys_config') || tables.value[0];
      await selectTable(preferred);
    }
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 提交代码生成：校验表与必填命名后调用 generateCode，保存返回文件与菜单 SQL 并刷新历史列表
async function handleGenerate() {
  if (!form.tableName) {
    message.warning(t('codegen.selectTableFirst'));
    return;
  }
  if (!form.entityName.trim() || !form.moduleName.trim() || !form.menuName.trim()) {
    message.warning(t('codegen.fillRequired'));
    return;
  }

  generating.value = true;
  try {
    const data = await generateCode({
      tableName: form.tableName,
      entityName: form.entityName.trim(),
      moduleName: form.moduleName.trim(),
      menuName: form.menuName.trim(),
      parentMenuId: form.parentMenuId ?? null,
    });
    result.value = data;
    // 默认激活生成结果中的第一个文件标签页
    activeFileKey.value = data.files?.[0]?.path || '';
    message.success(t('codegen.generateSuccess'));
    history.value = (await getCodeGenHistory()) || [];
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    generating.value = false;
  }
}

// 复制代码/SQL 文本：优先使用 Clipboard API，非安全上下文下回退到临时 textarea + execCommand
async function copyText(text) {
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(text);
    } else {
      const area = document.createElement('textarea');
      area.value = text;
      area.style.position = 'fixed';
      area.style.opacity = '0';
      document.body.appendChild(area);
      area.select();
      document.execCommand('copy');
      area.remove();
    }
    message.success(t('codegen.copied'));
  } catch {
    message.warning(t('codegen.copied'));
  }
}

// 页面挂载时加载表清单、历史、菜单树并自动选中默认表
onMounted(reloadAll);
</script>

<style scoped>
.panel-title {
  font-size: 15px;
  font-weight: 600;
  margin-bottom: 12px;
}
.panel-subtitle {
  font-size: 14px;
  font-weight: 600;
  margin: 14px 0 10px;
}
.generate-actions {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 16px;
}
.hint {
  color: var(--lx-text-secondary);
  font-size: 12px;
  line-height: 1.5;
}
/* 选中表注释说明：显示在只读表名输入框下方，帮助确认当前表的业务用途 */
.selected-table-comment {
  margin-top: 6px;
  color: var(--lx-text-secondary);
  font-size: 12px;
  line-height: 1.5;
}
.file-actions {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 8px;
}
.code-block {
  margin: 0;
  padding: 12px;
  border-radius: 8px;
  background: #0f172a;
  color: #e2e8f0;
  font-size: 12px;
  line-height: 1.55;
  overflow: auto;
  max-height: 380px;
  white-space: pre;
}
:deep(.selected-row td) {
  background: rgba(22, 119, 255, 0.12) !important;
}
</style>
