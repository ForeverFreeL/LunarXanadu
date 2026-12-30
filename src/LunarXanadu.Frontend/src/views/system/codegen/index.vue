<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/codegen/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div class="codegen-page">
    <a-card class="page-card" :bordered="false" :title="t('codegen.title')">
      <template #extra>
        <a-button :loading="loading" @click="reloadAll">
          <template #icon><ReloadOutlined /></template>
          {{ t('codegen.refresh') }}
        </a-button>
      </template>

      <a-row :gutter="16">
        <a-col :xs="24" :lg="8">
          <div class="panel-title">{{ t('codegen.tables') }} ({{ filteredTables.length }})</div>
          <a-input
            v-model:value="tableFilter"
            :placeholder="t('codegen.tableSearch')"
            allow-clear
            style="margin-bottom: 12px"
          />
          <a-table
            row-key="tableName"
            size="small"
            data-testid="codegen-table-list"
            :columns="tableColumns"
            :data-source="filteredTables"
            :pagination="{ pageSize: 8, size: 'small' }"
            :custom-row="customTableRow"
            :row-class-name="rowClassName"
          />
        </a-col>

        <a-col :xs="24" :lg="16">
          <div class="panel-title">{{ t('codegen.config') }}</div>
          <a-form layout="vertical" :model="form">
            <a-row :gutter="16">
              <a-col :xs="24" :md="12">
                <a-form-item :label="t('codegen.tableName')">
                  <a-input v-model:value="form.tableName" readonly data-testid="codegen-table-name" />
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
            <a-table
              row-key="columnName"
              size="small"
              :columns="columnColumns"
              :data-source="columns"
              :pagination="{ pageSize: 5, size: 'small' }"
            />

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
      />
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

    <a-card class="page-card" :bordered="false" :title="t('codegen.history')">
      <a-table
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
// 方法说明：t —— t 的业务/交互处理
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 响应式状态/监听：canGenerate（can 生成）
const canGenerate = computed(() => userStore.hasPermission('system:codegen:generate'));

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：generating
const generating = ref(false);
// 响应式状态/监听：tables（表）
const tables = ref([]);
// 响应式状态/监听：columns（表格列）
const columns = ref([]);
// 响应式状态/监听：history（历史）
const history = ref([]);
// 响应式状态/监听：menus（菜单）
const menus = ref([]);
// 响应式状态/监听：result（结果）
const result = ref(null);
// 响应式状态/监听：activeFileKey（激活状态文件密钥）
const activeFileKey = ref('');
// 响应式状态/监听：tableFilter（表过滤器）
const tableFilter = ref('');

// 响应式状态/监听：form（表单数据）
const form = reactive({
  tableName: '',
  entityName: '',
  moduleName: 'system',
  menuName: '',
  parentMenuId: undefined,
});

// 响应式状态/监听：filteredTables（filtered 表）
const filteredTables = computed(() => {
  const keyword = tableFilter.value.trim().toLowerCase();
  if (!keyword) {
    return tables.value;
  }
  return tables.value.filter((item) => item.tableName.toLowerCase().includes(keyword));
});

// 响应式状态/监听：tableColumns（表表格列）
const tableColumns = computed(() => [
  { title: t('codegen.tableName'), dataIndex: 'tableName', key: 'tableName' },
  { title: t('codegen.columnCount'), dataIndex: 'columnCount', key: 'columnCount', width: 64 },
]);

// 响应式状态/监听：columnColumns（列表格列）
const columnColumns = computed(() => [
  { title: t('codegen.columnName'), dataIndex: 'columnName', key: 'columnName' },
  { title: t('codegen.dataType'), dataIndex: 'dataType', key: 'dataType', width: 110 },
  { title: t('codegen.nullable'), dataIndex: 'isNullable', key: 'isNullable', width: 70 },
  { title: t('codegen.primaryKey'), dataIndex: 'isPrimaryKey', key: 'isPrimaryKey', width: 70 },
]);

// 响应式状态/监听：historyColumns（历史表格列）
const historyColumns = computed(() => [
  { title: t('codegen.entityName'), dataIndex: 'entityName', key: 'entityName' },
  { title: t('codegen.tableName'), dataIndex: 'tableName', key: 'tableName' },
  { title: t('codegen.moduleName'), dataIndex: 'moduleName', key: 'moduleName' },
  { title: t('codegen.result'), dataIndex: 'fileCount', key: 'fileCount', width: 80 },
  { title: t('codegen.historyTime'), dataIndex: 'createTime', key: 'createTime', width: 170 },
]);

// 方法说明：buildMenuOptions —— 构建菜单选项列表
function buildMenuOptions(nodes) {
  return (nodes || [])
    .filter((node) => node.type !== 3)
    .map((node) => ({
      title: localeStore.t(`menu.${node.path}`, node.name),
      value: node.id,
      children: node.children?.length ? buildMenuOptions(node.children) : undefined,
    }));
}

// 响应式状态/监听：menuTreeSelect（菜单树 Select）
const menuTreeSelect = computed(() => buildMenuOptions(menus.value));

// 方法说明：findMenuIdByName —— 查找菜单编号按名称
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

// 方法说明：customTableRow —— custom 表 Row
function customTableRow(record) {
  return {
    onClick: () => selectTable(record),
  };
}

// 方法说明：rowClassName —— row Class 名称
function rowClassName(record) {
  return record.tableName === form.tableName ? 'selected-row' : '';
}

// 方法说明：selectTable —— select 表
async function selectTable(record) {
  form.tableName = record.tableName;
  form.entityName = record.entityNameSuggestion || '';
  try {
    columns.value = (await getCodeGenColumns(record.tableName)) || [];
  } catch {
    columns.value = [];
  }
}

// 方法说明：reloadAll —— 重载全部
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
    if (form.parentMenuId === undefined) {
      form.parentMenuId = findMenuIdByName(menus.value, '系统管理');
    }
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

// 方法说明：handleGenerate —— 处理生成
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
    activeFileKey.value = data.files?.[0]?.path || '';
    message.success(t('codegen.generateSuccess'));
    history.value = (await getCodeGenHistory()) || [];
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    generating.value = false;
  }
}

// 方法说明：copyText —— 复制 Text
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
