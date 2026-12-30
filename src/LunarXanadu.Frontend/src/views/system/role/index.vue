<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/role/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="角色编码 / 名称"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.status"
            placeholder="状态"
            allow-clear
            style="width: 120px"
            :options="statusOptions"
          />
          <a-button type="primary" @click="handleSearch">
            <template #icon><SearchOutlined /></template>
            查询
          </a-button>
          <a-button @click="handleReset">
            <template #icon><ReloadOutlined /></template>
            重置
          </a-button>
        </div>
        <div>
          <a-button v-if="can('system:role:create')" type="primary" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增角色
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1100 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'dataScope'">
            {{ dataScopeLabels[record.dataScope] || '-' }}
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:role:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:role:assign-menu')" type="link" size="small" @click="openAssign(record)">分配菜单</a-button>
              <a-button
                v-if="can('system:role:delete')"
                type="link"
                size="small"
                danger
                :disabled="record.code === 'super_admin'"
                @click="handleDelete(record)"
              >
                删除
              </a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增角色' : '编辑角色'"
      :confirm-loading="modal.saving"
      :width="560"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-form-item label="角色编码" name="code">
          <a-input v-model:value="form.code" :disabled="modal.mode === 'edit' && modal.isSuperAdminRole" placeholder="例如 operator" />
        </a-form-item>
        <a-form-item label="角色名称" name="name">
          <a-input v-model:value="form.name" placeholder="请输入角色名称" />
        </a-form-item>
        <a-row :gutter="16">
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
        </a-row>
        <a-form-item label="数据范围" name="dataScope">
          <a-select v-model:value="form.dataScope" :options="dataScopeOptions" />
        </a-form-item>
        <a-form-item v-if="form.dataScope === 5" label="自定义机构" name="dataScopeOrgIds">
          <a-tree-select
            v-model:value="form.dataScopeOrgIds"
            :tree-data="orgTreeSelect"
            multiple
            placeholder="请选择可查看数据的机构"
            tree-default-expand-all
            allow-clear
          />
        </a-form-item>
        <a-form-item label="备注" name="remark">
          <a-textarea v-model:value="form.remark" :rows="3" :maxlength="512" placeholder="选填" />
        </a-form-item>
      </a-form>
    </a-modal>

    <a-modal
      v-model:open="assignModal.open"
      :title="`分配菜单权限 - ${assignModal.roleName}`"
      :confirm-loading="assignModal.saving"
      :width="560"
      destroy-on-close
      @ok="handleAssignSave"
    >
      <a-spin :spinning="assignModal.loading">
        <div style="max-height: 480px; overflow: auto; border: 1px solid #f0f0f0; border-radius: 6px; padding: 8px">
          <a-tree
            :tree-data="menuTreeData"
            :field-names="{ children: 'children', title: 'title', key: 'key' }"
            :checked-keys="checkedKeys"
            checkable
            default-expand-all
            @check="handleMenuCheck"
          />
        </div>
      </a-spin>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  assignRoleMenus,
  createRole,
  deleteRole,
  getMenuTree,
  getOrgTree,
  getRole,
  getRoles,
  updateRole,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：orgTree（机构树）
const orgTree = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', status: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];
const dataScopeOptions = [
  { value: 1, label: '全部数据' },
  { value: 2, label: '本机构及下级' },
  { value: 3, label: '本机构' },
  { value: 4, label: '仅本人' },
  { value: 5, label: '自定义' },
];
const dataScopeLabels = Object.fromEntries(dataScopeOptions.map((item) => [item.value, item.label]));

// 方法说明：mapOrgNodes —— 映射机构 Nodes
function mapOrgNodes(nodes) {
  return (nodes || []).map((node) => ({
    title: node.name,
    value: node.id,
    ...(node.children?.length ? { children: mapOrgNodes(node.children) } : {}),
  }));
}
// 响应式状态/监听：orgTreeSelect（机构树 Select）
const orgTreeSelect = computed(() => mapOrgNodes(orgTree.value));

const columns = [
  { title: '角色编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '角色名称', dataIndex: 'name', key: 'name', width: 150 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 80 },
  { title: '数据范围', dataIndex: 'dataScope', key: 'dataScope', width: 140 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 90 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 200, fixed: 'right' },
];

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null, isSuperAdminRole: false });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 方法说明：emptyForm —— empty 表单数据
const emptyForm = () => ({ code: '', name: '', sort: 0, status: 1, dataScope: 1, dataScopeOrgIds: [], remark: '' });
// 响应式状态/监听：form（表单数据）
const form = reactive(emptyForm());
const rules = {
  code: [
    { required: true, message: '请输入角色编码' },
    { pattern: /^[a-zA-Z0-9_:-]{2,64}$/, message: '2-64 位字母、数字、下划线、冒号或短横线' },
  ],
  name: [{ required: true, message: '请输入角色名称' }],
};

// 响应式状态/监听：assignModal（assign 弹窗状态）
const assignModal = reactive({ open: false, loading: false, saving: false, roleId: null, roleName: '' });
// 响应式状态/监听：menuTree（菜单树）
const menuTree = ref([]);
// 响应式状态/监听：checkedKeys（checked 密钥）
const checkedKeys = ref([]);
// 响应式状态/监听：halfCheckedKeys（half Checked 密钥）
const halfCheckedKeys = ref([]);

// 方法说明：mapMenuNodes —— 映射菜单 Nodes
function mapMenuNodes(nodes) {
  return (nodes || []).map((node) => ({
    key: node.id,
    title: node.name,
    children: node.children?.length ? mapMenuNodes(node.children) : undefined,
  }));
}
// 响应式状态/监听：menuTreeData（菜单树数据）
const menuTreeData = computed(() => mapMenuNodes(menuTree.value));

// 方法说明：collectLeafKeys —— collect Leaf 密钥
function collectLeafKeys(nodes, allowed, result = []) {
  for (const node of nodes || []) {
    if (node.children?.length) {
      collectLeafKeys(node.children, allowed, result);
    } else if (allowed.has(node.id)) {
      result.push(node.id);
    }
  }
  return result;
}

// 方法说明：buildParentMap —— 构建父级映射
function buildParentMap(nodes, map = new Map()) {
  for (const node of nodes || []) {
    for (const child of node.children || []) {
      map.set(child.id, node.id);
      buildParentMap([child], map);
    }
  }
  return map;
}

// 方法说明：expandWithAncestors —— expand 带 Ancestors
function expandWithAncestors(keys) {
  const parentMap = buildParentMap(menuTree.value);
  const result = new Set(keys);
  for (const key of [...result]) {
    let parent = parentMap.get(key);
    while (parent) {
      result.add(parent);
      parent = parentMap.get(parent);
    }
  }
  return [...result];
}

// 方法说明：loadOrgs —— 加载 Orgs
async function loadOrgs() {
  try {
    orgTree.value = (await getOrgTree()) || [];
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getRoles({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      status: query.status ?? undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 方法说明：handleTableChange —— 处理表修改
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 方法说明：handleSearch —— 处理搜索
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 方法说明：handleReset —— 处理重置
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 方法说明：openCreate —— 打开创建
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  modal.isSuperAdminRole = false;
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 方法说明：openEdit —— 打开编辑
async function openEdit(record) {
  let detail = record;
  try {
    detail = await getRole(record.id);
  } catch {
    // 获取详情失败时使用列表数据。
  }
  modal.mode = 'edit';
  modal.editingId = detail.id;
  modal.isSuperAdminRole = detail.code === 'super_admin';
  Object.assign(form, {
    code: detail.code,
    name: detail.name,
    sort: detail.sort,
    status: detail.status,
    dataScope: detail.dataScope,
    dataScopeOrgIds: [...(detail.dataScopeOrgIds || [])],
    remark: detail.remark || '',
  });
  modal.open = true;
}

// 方法说明：handleSave —— 处理保存
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }

  modal.saving = true;
  const payload = {
    code: form.code.trim(),
    name: form.name.trim(),
    sort: form.sort || 0,
    status: form.status,
    dataScope: form.dataScope,
    dataScopeOrgIds: form.dataScope === 5 ? form.dataScopeOrgIds || [] : [],
    remark: form.remark?.trim() || null,
  };
  try {
    if (modal.mode === 'create') {
      await createRole(payload);
      message.success('新增成功');
    } else {
      await updateRole(modal.editingId, payload);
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

// 方法说明：handleDelete —— 处理删除
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除角色「${record.name}」？`,
    content: '已分配给用户的角色不能删除。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteRole(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 方法说明：openAssign —— 打开 Assign
async function openAssign(record) {
  assignModal.roleId = record.id;
  assignModal.roleName = record.name;
  assignModal.open = true;
  assignModal.loading = true;
  try {
    const [tree, detail] = await Promise.all([getMenuTree(), getRole(record.id)]);
    menuTree.value = tree || [];
    const allowed = new Set(detail.menuIds || []);
    checkedKeys.value = collectLeafKeys(menuTree.value, allowed);
    halfCheckedKeys.value = [];
  } catch {
    assignModal.open = false;
  } finally {
    assignModal.loading = false;
  }
}

// 方法说明：handleMenuCheck —— 处理菜单检查
function handleMenuCheck(keys, info) {
  checkedKeys.value = keys;
  halfCheckedKeys.value = info.halfCheckedKeys || [];
}

// 方法说明：handleAssignSave —— 处理 Assign 保存
async function handleAssignSave() {
  assignModal.saving = true;
  try {
    const menuIds = expandWithAncestors([...checkedKeys.value, ...halfCheckedKeys.value]);
    await assignRoleMenus(assignModal.roleId, { menuIds });
    message.success('分配权限成功');
    assignModal.open = false;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    assignModal.saving = false;
  }
}

onMounted(async () => {
  await loadOrgs();
  await loadData();
});
</script>
