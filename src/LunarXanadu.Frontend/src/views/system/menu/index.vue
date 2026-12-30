<!--
  页面说明：系统管理 - 菜单与权限码管理页（src/LunarXanadu.Frontend/src/views/system/menu/index.vue）
  对应后端：system API 的 /system/menus 系列接口（菜单树查询、页面按钮列表查询、创建/更新同步内嵌按钮、删除）
  核心流程：主列表仅加载目录与页面菜单（includeButtons=false），按钮权限不再作为独立菜单行展示以精简菜单数据量；
           页面菜单（类型 2）的按钮权限统一放在编辑弹窗的“页面按钮权限”区域维护，随页面保存时批量同步；
           弹窗同时维护父级（仅目录/菜单可选）、类型、路由路径、组件路径、图标、权限码及显示/缓存/外链开关。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 页面标题栏：提示当前页用于配置目录、页面菜单和按钮权限码；新增根菜单与刷新按钮位于表格工具栏左侧 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <span style="font-weight: 600">菜单管理</span>
          <span style="color: rgba(0, 0, 0, 0.45)">配置目录、页面菜单；页面按钮权限在对应页面编辑中维护</span>
        </div>
      </div>

      <!-- 菜单树形表格：仅展示目录与页面菜单，按钮权限在各页面编辑弹窗中维护，减少主列表菜单数据量 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="false"
        :expanded-row-keys="expandedKeys"
        :scroll="{ x: 1250 }"
        @expanded-rows-change="(keys) => (expandedKeys = keys)"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:menu:create')" type="primary" @click="openCreate(null)">
            <template #icon><PlusOutlined /></template>
            新增菜单
          </a-button>
          <a-button @click="loadData">
            <template #icon><ReloadOutlined /></template>
            刷新
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'name'">
            <span style="margin-right: 6px">
              <component :is="resolveIcon(record.icon)" v-if="record.icon" />
            </span>
            {{ record.name }}
          </template>
          <template v-else-if="column.key === 'type'">
            <a-tag :color="typeColors[record.type] || 'default'">{{ typeLabels[record.type] || '未知' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'visible'">
            <a-tag :color="record.visible ? 'green' : 'default'">{{ record.visible ? '显示' : '隐藏' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <!-- 仅目录节点允许在列表行内直接新增子页面，页面菜单的按钮统一在编辑弹窗中维护 -->
              <a-button
                v-if="can('system:menu:create') && record.type === 1"
                type="link"
                size="small"
                @click="openCreate(record)"
              >
                新增子项
              </a-button>
              <a-button v-if="can('system:menu:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:menu:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 菜单编辑弹窗：采用“基本信息 / 按钮权限”标签页分离内容，控制弹窗高度在可视区域内并减少纵向冗长感 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增菜单' : '编辑菜单'"
      :confirm-loading="modal.saving"
      :width="820"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical" class="menu-edit-form">
        <a-tabs v-model:activeKey="modal.tab" class="menu-edit-tabs">
          <!-- 标签页一：基本信息，双列紧凑排布 -->
          <a-tab-pane key="basic">
            <template #tab><span data-testid="menu-tab-basic">基本信息</span></template>
            <a-row :gutter="16">
              <a-col :span="12">
                <a-form-item label="父菜单" name="parentId">
                  <a-tree-select
                    v-model:value="form.parentId"
                    :tree-data="menuTreeSelect"
                    placeholder="不选则为根目录"
                    tree-default-expand-all
                    allow-clear
                  />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="名称" name="name">
                  <a-input v-model:value="form.name" placeholder="目录或页面菜单名称" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="类型" name="type">
                  <a-select v-model:value="form.type" :options="typeOptions" @change="onMenuTypeChange" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="路由路径" name="path">
                  <a-input v-model:value="form.path" placeholder="例如 /system/user" />
                </a-form-item>
              </a-col>
              <a-col v-if="form.type === 2" :span="12">
                <a-form-item label="组件路径" name="component">
                  <a-input v-model:value="form.component" placeholder="例如 system/user/index" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="图标" name="icon">
                  <!-- 图标可视化选择器：直接点选 Ant Design 图标并支持搜索，无需手动输入图标组件代码 -->
                  <icon-picker v-model="form.icon" placeholder="点击选择图标" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="权限码" name="permissionCode">
                  <a-input v-model:value="form.permissionCode" placeholder="例如 system:user:list" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="排序" name="sort">
                  <a-input-number v-model:value="form.sort" :min="0" style="width: 100%" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="状态" name="status">
                  <a-select v-model:value="form.status" :options="statusOptions" />
                </a-form-item>
              </a-col>
              <a-col :span="12">
                <a-form-item label="页面选项">
                  <div class="switch-group">
                    <span>显示 <a-switch v-model:checked="form.visible" size="small" /></span>
                    <span>缓存 <a-switch v-model:checked="form.keepAlive" size="small" /></span>
                    <span>外链 <a-switch v-model:checked="form.isExternal" size="small" /></span>
                  </div>
                </a-form-item>
              </a-col>
              <a-col :span="24">
                <a-form-item label="备注" name="remark">
                  <a-textarea v-model:value="form.remark" :rows="2" :maxlength="512" placeholder="选填" />
                </a-form-item>
              </a-col>
            </a-row>
          </a-tab-pane>

          <!-- 标签页二：页面按钮权限（仅页面菜单显示），以紧凑表格行形式集中维护并限制滚动高度 -->
          <a-tab-pane v-if="form.type === 2" key="buttons">
            <template #tab><span data-testid="menu-tab-buttons">按钮权限（{{ form.buttons.length }}）</span></template>
            <div class="button-panel" data-testid="menu-buttons-editor">
              <div class="button-panel-head">
                <span class="button-panel-tip">维护当前页面下的按钮权限码，保存页面时一并同步生效</span>
                <a-button type="primary" size="small" data-testid="menu-button-add" @click="addButton">+ 添加按钮</a-button>
              </div>
              <div v-if="!form.buttons.length" class="button-empty">
                <div class="button-empty-title">暂无按钮权限</div>
                <div class="button-empty-desc">点击右上角“添加按钮”为当前页面配置操作权限码</div>
              </div>
              <template v-else>
                <div class="button-grid button-grid-header">
                  <span>按钮名称</span>
                  <span>权限码</span>
                  <span>排序</span>
                  <span>状态</span>
                  <span>备注</span>
                  <span></span>
                </div>
                <div class="button-grid-list">
                  <div
                    v-for="(btn, index) in form.buttons"
                    :key="btn._key"
                    class="button-grid button-grid-row"
                    :data-testid="`menu-button-row-${index}`"
                  >
                    <a-input
                      v-model:value="btn.name"
                      size="small"
                      placeholder="如 新增用户"
                      :maxlength="64"
                      :data-testid="`menu-button-name-${index}`"
                    />
                    <a-input
                      v-model:value="btn.permissionCode"
                      size="small"
                      placeholder="如 system:user:create"
                      :maxlength="128"
                      :data-testid="`menu-button-code-${index}`"
                    />
                    <a-input-number v-model:value="btn.sort" size="small" :min="0" style="width: 100%" />
                    <a-select v-model:value="btn.status" size="small" :options="statusOptions" style="width: 100%" />
                    <a-input v-model:value="btn.remark" size="small" placeholder="选填" :maxlength="512" />
                    <a-button type="link" size="small" danger style="padding: 0" @click="removeButton(index)">删除</a-button>
                  </div>
                </div>
              </template>
            </div>
          </a-tab-pane>
        </a-tabs>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：树形菜单维护、父菜单树选择转换与权限码配置 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined } from '@ant-design/icons-vue';
import IconPicker from '../../../components/IconPicker.vue';
import { createMenu, deleteMenu, getMenuButtons, getMenuTree, updateMenu } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { resolveIcon } from '../../../utils/icons';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 菜单树加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 菜单树形列表数据（目录 -> 菜单 -> 按钮的嵌套结构），直接作为表格 dataSource
const rows = ref([]);
// 表格当前展开的行 ID 集合，加载后默认全部展开，用户折叠/展开时由表格事件同步
const expandedKeys = ref([]);

// 菜单类型元数据：1=目录、2=菜单（按钮权限作为页面的内嵌子项维护，不再作为独立菜单类型在主表单中选择）
const typeLabels = { 1: '目录', 2: '菜单' };
const typeColors = { 1: 'blue', 2: 'green' };
const typeOptions = [
  { value: 1, label: '目录' },
  { value: 2, label: '菜单' },
];
// 状态选项：1=启用、0=禁用
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];

// 表格列定义：名称（左侧固定）、类型、路由路径、组件路径、权限码、排序、显示、状态与右侧固定操作列
const columns = [
  { title: '名称', dataIndex: 'name', key: 'name', width: 220, fixed: 'left' },
  { title: '类型', dataIndex: 'type', key: 'type', width: 80 },
  { title: '路由路径', dataIndex: 'path', key: 'path', width: 170 },
  { title: '组件路径', dataIndex: 'component', key: 'component', width: 190 },
  { title: '权限码', dataIndex: 'permissionCode', key: 'permissionCode', width: 200 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 70 },
  { title: '显示', dataIndex: 'visible', key: 'visible', width: 80 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '操作', key: 'actions', width: 210, fixed: 'right' },
];

// 递归转换菜单树为 TreeSelect 数据：过滤按钮类型（按钮不能作为父级），仅保留目录/菜单并保留 children 层级
function mapParentNodes(nodes) {
  return (nodes || [])
    .filter((node) => node.type !== 3)
    .map((node) => ({
      title: node.name,
      value: node.id,
      ...(node.children?.length ? { children: mapParentNodes(node.children) } : {}),
    }));
}
// 父菜单树选择数据：顶层补充“根目录”（value=0），children 为过滤后的目录/菜单树
const menuTreeSelect = computed(() => [
  { title: '根目录', value: 0, children: mapParentNodes(rows.value) },
]);

// 深度优先收集树中全部菜单 ID，用于加载后默认展开所有层级
function collectAllKeys(nodes, result = []) {
  for (const node of nodes || []) {
    result.push(node.id);
    if (node.children?.length) {
      collectAllKeys(node.children, result);
    }
  }
  return result;
}

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID，
// tab 记录当前选中的标签页（basic=基本信息，buttons=按钮权限），用于避免弹窗内容纵向堆叠过长
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null, tab: 'basic' });
// 菜单表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 页面内嵌按钮行的本地 key 生成器：用于 v-for 稳定渲染新增但尚未保存到后端的按钮行
let buttonKeySeed = 0;
// 生成按钮行本地唯一 key，避免新增行使用 index 导致输入框状态错位
const nextButtonKey = () => `btn-${++buttonKeySeed}`;
// 生成默认菜单表单：默认类型为目录、父级为根目录(0)、显示且启用，并初始化空的页面按钮权限列表
const emptyForm = () => ({
  parentId: 0,
  name: '',
  type: 1,
  path: '',
  component: '',
  permissionCode: '',
  icon: '',
  sort: 0,
  visible: true,
  keepAlive: false,
  isExternal: false,
  status: 1,
  remark: '',
  buttons: [],
});
// 菜单新增/编辑弹窗的响应式表单数据（buttons 保存当前页面内嵌的按钮权限行）
const form = reactive(emptyForm());
// 表单校验规则：菜单名称与类型必填
const rules = {
  name: [{ required: true, message: '请输入名称' }],
  type: [{ required: true, message: '请选择类型' }],
};

// 加载菜单管理主列表树：传 includeButtons=false 仅加载目录与页面菜单，减少主表格行数；
// 加载成功后自动展开全部节点，按钮权限不在此处加载而由编辑弹窗按页面单独请求。
async function loadData() {
  loading.value = true;
  try {
    const data = await getMenuTree({ includeButtons: false });
    rows.value = data || [];
    // 每次重新加载后展开整棵树，便于一次查看完整菜单层级
    expandedKeys.value = collectAllKeys(rows.value);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 打开新增菜单弹窗：从目录行内新增子项时继承父级并创建页面菜单，从工具栏新增时默认创建根级目录
function openCreate(parent) {
  modal.mode = 'create';
  modal.editingId = null;
  modal.tab = 'basic';
  Object.assign(form, emptyForm());
  if (parent) {
    form.parentId = parent.id;
    // 目录下新增子项默认为页面菜单（按钮权限在页面编辑弹窗内维护）
    form.type = 2;
  } else {
    form.parentId = 0;
    form.type = 1;
  }
  modal.open = true;
}

// 将菜单行数据回填到表单并切换编辑模式；页面类型菜单异步加载其内嵌按钮权限列表回显到按钮编辑区
async function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  modal.tab = 'basic';
  Object.assign(form, {
    parentId: record.parentId ?? 0,
    name: record.name || '',
    type: record.type,
    path: record.path || '',
    component: record.component || '',
    permissionCode: record.permissionCode || '',
    icon: record.icon || '',
    sort: record.sort ?? 0,
    visible: !!record.visible,
    keepAlive: !!record.keepAlive,
    isExternal: !!record.isExternal,
    status: record.status ?? 1,
    remark: record.remark || '',
    buttons: [],
  });
  if (record.type === 2) {
    try {
      const buttons = await getMenuButtons(record.id);
      form.buttons = (buttons || []).map((item) => ({
        id: item.id,
        name: item.name || '',
        permissionCode: item.permissionCode || '',
        sort: item.sort ?? 0,
        status: item.status ?? 1,
        remark: item.remark || '',
        _key: nextButtonKey(),
      }));
    } catch {
      // 按钮加载失败时按空列表展示，错误提示由拦截器统一处理。
      form.buttons = [];
    }
  }
  modal.open = true;
}

// 在页面按钮编辑区追加一行空白按钮配置，默认启用并按当前按钮数量给出顺序值
function addButton() {
  form.buttons.push({
    id: null,
    name: '',
    permissionCode: '',
    sort: form.buttons.length + 1,
    status: 1,
    remark: '',
    _key: nextButtonKey(),
  });
}

// 删除页面按钮编辑区中的指定行；已有按钮在保存页面时由后端识别并软删除
function removeButton(index) {
  form.buttons.splice(index, 1);
}

// 菜单类型变更拦截：页面下若已配置按钮权限，则不允许直接改回目录类型，避免按钮挂在目录下形成非法层级
function onMenuTypeChange(value) {
  if (value !== 2 && form.buttons.length > 0) {
    message.warning('当前页面下存在按钮权限，请先删除按钮后再修改类型');
    form.type = 2;
  }
  // 切换为目录类型时按钮权限标签页会被隐藏，主动切回基本信息避免停留在不可见标签页
  if (form.type !== 2) {
    modal.tab = 'basic';
  }
}

// 保存菜单：校验页面字段与内嵌按钮配置后，按创建/编辑模式提交；
// 页面类型会携带 buttons 数组，由后端在同一事务内同步新增、更新和软删除该页面的按钮权限节点。
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  if (form.type === 2) {
    const codes = new Set();
    for (const btn of form.buttons) {
      const name = String(btn.name || '').trim();
      const code = String(btn.permissionCode || '').trim();
      if (!name || !code) {
        message.warning('请填写按钮名称和权限码');
        return;
      }
      if (codes.has(code.toLowerCase())) {
        message.warning(`页面内按钮权限码重复：${code}`);
        return;
      }
      codes.add(code.toLowerCase());
    }
  }

  modal.saving = true;
  const payload = {
    parentId: form.parentId ?? 0,
    name: form.name.trim(),
    type: form.type,
    path: form.path?.trim() || null,
    component: form.type === 2 ? form.component?.trim() || null : null,
    permissionCode: form.permissionCode?.trim() || null,
    icon: form.icon?.trim() || null,
    sort: form.sort || 0,
    visible: form.visible,
    keepAlive: form.keepAlive,
    isExternal: form.isExternal,
    status: form.status,
    remark: form.remark?.trim() || null,
    buttons:
      form.type === 2
        ? form.buttons.map(({ _key, ...btn }) => ({
            id: btn.id || null,
            name: String(btn.name || '').trim(),
            permissionCode: String(btn.permissionCode || '').trim(),
            sort: btn.sort || 0,
            status: btn.status ?? 1,
            remark: btn.remark?.trim() || null,
          }))
        : undefined,
  };
  try {
    // 按弹窗模式调用创建或更新接口，成功后关闭弹窗并刷新菜单树
    if (modal.mode === 'create') {
      await createMenu(payload);
      message.success('新增成功');
    } else {
      await updateMenu(modal.editingId, payload);
      message.success('修改成功');
    }
    modal.open = false;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    modal.saving = false;
  }
}

// 删除菜单：二次确认并提示存在下级目录/页面不可删；页面删除会级联删除内嵌按钮并清理角色关联，成功后刷新菜单树
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除「${record.name}」？`,
    content: '存在下级目录或页面时不能删除；删除页面时会同时删除其按钮权限并清理相关角色授权关联。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteMenu(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 页面挂载后加载菜单树
onMounted(loadData);
</script>

<style scoped>
/* 弹窗表单紧凑排布：缩短字段间距，降低弹窗整体高度 */
.menu-edit-form :deep(.ant-form-item) {
  margin-bottom: 14px;
}
.menu-edit-tabs :deep(.ant-tabs-nav) {
  margin-bottom: 16px;
}

/* 页面选项开关组：横向紧凑排列显示/缓存/外链开关 */
.switch-group {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 16px;
  min-height: 32px;
}
.switch-group > span {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-size: 13px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.65));
}

/* 按钮权限面板：顶部说明与新增按钮，下方为紧凑表格行和限高滚动列表 */
.button-panel {
  display: flex;
  flex-direction: column;
  gap: 10px;
}
.button-panel-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.button-panel-tip {
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.button-empty {
  padding: 28px 16px;
  border: 1px dashed var(--lx-border, #d9d9d9);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
  text-align: center;
}
.button-empty-title {
  font-size: 13px;
  font-weight: 600;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
}
.button-empty-desc {
  margin-top: 4px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.button-grid {
  display: grid;
  grid-template-columns: minmax(110px, 1.1fr) minmax(160px, 1.6fr) 74px 86px minmax(100px, 1fr) 48px;
  gap: 8px;
  align-items: center;
}
.button-grid-header {
  padding: 0 8px 6px;
  border-bottom: 1px solid var(--lx-border, #f0f0f0);
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
.button-grid-list {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 280px;
  overflow-y: auto;
  padding-right: 2px;
}
.button-grid-row {
  padding: 6px 8px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 6px;
  background: var(--lx-bg-container, #fff);
}
</style>
