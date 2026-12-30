<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/user/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="账号 / 姓名 / 手机号 / 邮箱"
            allow-clear
            style="width: 230px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.status"
            placeholder="状态"
            allow-clear
            style="width: 120px"
            :options="statusOptions"
          />
          <a-tree-select
            v-model:value="query.orgId"
            :tree-data="orgTreeSelect"
            placeholder="所属机构"
            allow-clear
            style="width: 190px"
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
        <div style="display: flex; gap: 8px; align-items: center">
          <a-button
            v-if="can('system:user:export')"
            :loading="exporting"
            data-testid="user-export"
            @click="handleExport"
          >
            <template #icon><DownloadOutlined /></template>
            {{ t('user.export') }}
          </a-button>
          <a-upload
            v-if="can('system:user:import')"
            :show-upload-list="false"
            accept=".xlsx"
            :custom-request="handleImport"
          >
            <a-button :loading="importing" data-testid="user-import">
              <template #icon><UploadOutlined /></template>
              {{ t('user.import') }}
            </a-button>
          </a-upload>
          <a-button v-if="can('system:user:create')" type="primary" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增用户
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1420 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'roles'">
            {{ record.roles?.length ? record.roles.map((item) => item.name).join('、') : '-' }}
          </template>
          <template v-else-if="column.key === 'positions'">
            {{ record.positions?.length ? record.positions.map((item) => item.name).join('、') : '-' }}
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'lastLoginTime'">
            {{ formatTime(record.lastLoginTime) }}
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:user:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:user:assign-role')" type="link" size="small" @click="openAssign(record)">分配角色</a-button>
              <a-button v-if="can('system:user:reset-password')" type="link" size="small" @click="openReset(record)">重置密码</a-button>
              <a-button
                v-if="can('system:user:delete')"
                type="link"
                size="small"
                danger
                :disabled="record.account === 'admin' || record.isSuperAdmin"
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
      :title="modal.mode === 'create' ? '新增用户' : '编辑用户'"
      :confirm-loading="modal.saving"
      :width="640"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form
        ref="formRef"
        :model="form"
        :rules="modal.mode === 'create' ? createRules : updateRules"
        layout="vertical"
      >
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="账号" name="account">
              <a-input v-model:value="form.account" :disabled="modal.mode === 'edit'" placeholder="3-32 位字母/数字/_.-" />
            </a-form-item>
          </a-col>
          <a-col v-if="modal.mode === 'create'" :span="12">
            <a-form-item label="密码" name="password">
              <a-input-password v-model:value="form.password" placeholder="6-64 位密码" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="姓名" name="name">
              <a-input v-model:value="form.name" placeholder="请输入姓名" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="邮箱" name="email">
              <a-input v-model:value="form.email" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="手机号" name="phone">
              <a-input v-model:value="form.phone" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="性别" name="gender">
              <a-select v-model:value="form.gender" :options="genderOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="所属机构" name="orgId">
              <a-tree-select v-model:value="form.orgId" :tree-data="orgTreeSelect" placeholder="请选择机构" allow-clear />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="角色" name="roleIds">
              <a-select v-model:value="form.roleIds" mode="multiple" placeholder="请选择角色" :options="roleOptions" allow-clear />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="职位" name="positionIds">
              <a-select v-model:value="form.positionIds" mode="multiple" placeholder="请选择职位" :options="positionOptions" allow-clear />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-textarea v-model:value="form.remark" :rows="3" :maxlength="512" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <a-modal
      v-model:open="assignModal.open"
      :title="`分配角色 - ${assignModal.userName}`"
      :confirm-loading="assignModal.saving"
      destroy-on-close
      @ok="handleAssignSave"
    >
      <a-form layout="vertical">
        <a-form-item label="角色">
          <a-select
            v-model:value="assignForm.roleIds"
            mode="multiple"
            placeholder="请选择角色"
            :options="roleOptions"
            allow-clear
          />
        </a-form-item>
      </a-form>
    </a-modal>

    <a-modal
      v-model:open="resetModal.open"
      :title="`重置密码 - ${resetModal.userName}`"
      :confirm-loading="resetModal.saving"
      destroy-on-close
      @ok="handleResetSave"
    >
      <a-form layout="vertical">
        <a-form-item label="新密码" required>
          <a-input-password v-model:value="resetForm.newPassword" placeholder="6-64 位新密码" />
        </a-form-item>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, h, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { DownloadOutlined, PlusOutlined, ReloadOutlined, SearchOutlined, UploadOutlined } from '@ant-design/icons-vue';
import {
  assignUserRoles,
  createUser,
  deleteUser,
  exportUsers,
  getAllPositions,
  getAllRoles,
  getOrgTree,
  getUser,
  getUsers,
  importUsers,
  resetUserPassword,
  updateUser,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { useLocaleStore } from '../../../stores/locale';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const localeStore = useLocaleStore();
// 方法说明：t —— t 的业务/交互处理
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：exporting
const exporting = ref(false);
// 响应式状态/监听：importing
const importing = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：orgTree（机构树）
const orgTree = ref([]);
// 响应式状态/监听：roles（角色）
const roles = ref([]);
// 响应式状态/监听：positions
const positions = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', status: undefined, orgId: undefined });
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
const genderOptions = [
  { value: 0, label: '未知' },
  { value: 1, label: '男' },
  { value: 2, label: '女' },
];
// 响应式状态/监听：roleOptions（角色选项列表）
const roleOptions = computed(() => roles.value.map((role) => ({ value: role.id, label: `${role.name} (${role.code})` })));
// 响应式状态/监听：positionOptions（position 选项列表）
const positionOptions = computed(() =>
  positions.value.map((position) => ({ value: position.id, label: `${position.name} (${position.code})` })),
);

const columns = [
  { title: '账号', dataIndex: 'account', key: 'account', width: 130 },
  { title: '姓名', dataIndex: 'name', key: 'name', width: 110 },
  { title: '所属机构', dataIndex: 'orgName', key: 'orgName', width: 140 },
  { title: '角色', dataIndex: 'roles', key: 'roles', width: 180 },
  { title: '职位', dataIndex: 'positions', key: 'positions', width: 160 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '最后登录', dataIndex: 'lastLoginTime', key: 'lastLoginTime', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 250, fixed: 'right' },
];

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

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 方法说明：emptyForm —— empty 表单数据
const emptyForm = () => ({
  account: '',
  password: '',
  name: '',
  email: '',
  phone: '',
  gender: 0,
  status: 1,
  orgId: undefined,
  roleIds: [],
  positionIds: [],
  remark: '',
});
// 响应式状态/监听：form（表单数据）
const form = reactive(emptyForm());
const createRules = {
  account: [
    { required: true, message: '请输入账号' },
    { pattern: /^[a-zA-Z0-9_.-]{3,32}$/, message: '账号需为 3-32 位字母、数字、下划线、点或短横线' },
  ],
  password: [
    { required: true, message: '请输入密码' },
    { min: 6, max: 64, message: '密码长度需为 6-64 位' },
  ],
  name: [{ required: true, message: '请输入姓名' }],
};
const updateRules = {
  name: [{ required: true, message: '请输入姓名' }],
};

// 响应式状态/监听：assignModal（assign 弹窗状态）
const assignModal = reactive({ open: false, saving: false, userId: null, userName: '' });
// 响应式状态/监听：assignForm（assign 表单数据）
const assignForm = reactive({ roleIds: [] });
// 响应式状态/监听：resetModal（重置弹窗状态）
const resetModal = reactive({ open: false, saving: false, userId: null, userName: '' });
// 响应式状态/监听：resetForm（重置表单数据）
const resetForm = reactive({ newPassword: '' });

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getUsers({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      status: query.status ?? undefined,
      orgId: query.orgId ?? undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由 http 拦截器统一处理。
  } finally {
    loading.value = false;
  }
}

// 方法说明：loadOptions —— 加载选项列表
async function loadOptions() {
  try {
    const [orgData, roleData, positionData] = await Promise.all([getOrgTree(), getAllRoles(), getAllPositions()]);
    orgTree.value = orgData || [];
    roles.value = roleData || [];
    positions.value = positionData || [];
  } catch {
    // 错误提示由 http 拦截器统一处理。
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
  query.orgId = undefined;
  pagination.current = 1;
  loadData();
}

// 方法说明：resetFormObject —— 重置表单数据 Object
function resetFormObject(values = {}) {
  Object.assign(form, emptyForm(), values);
}

// 方法说明：openCreate —— 打开创建
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  resetFormObject();
  modal.open = true;
}

// 方法说明：openEdit —— 打开编辑
async function openEdit(record) {
  try {
    const detail = await getUser(record.id);
    modal.mode = 'edit';
    modal.editingId = detail.id;
    resetFormObject({
      account: detail.account,
      name: detail.name || '',
      email: detail.email || '',
      phone: detail.phone || '',
      gender: detail.gender ?? 0,
      status: detail.status ?? 1,
      orgId: detail.orgId ?? undefined,
      roleIds: [...(detail.roleIds || [])],
      positionIds: [...(detail.positionIds || [])],
      remark: detail.remark || '',
    });
    modal.open = true;
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 方法说明：buildPayload —— 构建负载
function buildPayload() {
  return {
    name: form.name.trim(),
    email: form.email?.trim() || null,
    phone: form.phone?.trim() || null,
    gender: form.gender,
    status: form.status,
    orgId: form.orgId ?? null,
    roleIds: form.roleIds || [],
    positionIds: form.positionIds || [],
    remark: form.remark?.trim() || null,
  };
}

// 方法说明：handleSave —— 处理保存
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }

  modal.saving = true;
  try {
    if (modal.mode === 'create') {
      await createUser({
        account: form.account.trim(),
        password: form.password,
        ...buildPayload(),
      });
      message.success('新增成功');
    } else {
      await updateUser(modal.editingId, buildPayload());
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
    title: `确认删除用户「${record.name}」？`,
    content: '删除后该用户将无法登录，且关联角色会被清理。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteUser(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 方法说明：openAssign —— 打开 Assign
function openAssign(record) {
  assignModal.userId = record.id;
  assignModal.userName = record.name || record.account;
  assignForm.roleIds = [...(record.roleIds || [])];
  assignModal.open = true;
}

// 方法说明：handleAssignSave —— 处理 Assign 保存
async function handleAssignSave() {
  assignModal.saving = true;
  try {
    await assignUserRoles(assignModal.userId, { roleIds: assignForm.roleIds });
    message.success('分配角色成功');
    assignModal.open = false;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    assignModal.saving = false;
  }
}

// 方法说明：openReset —— 打开重置
function openReset(record) {
  resetModal.userId = record.id;
  resetModal.userName = record.name || record.account;
  resetForm.newPassword = '';
  resetModal.open = true;
}

// 方法说明：handleResetSave —— 处理重置保存
async function handleResetSave() {
  if (!resetForm.newPassword || resetForm.newPassword.length < 6) {
    message.warning('新密码长度不能少于 6 位');
    return;
  }
  resetModal.saving = true;
  try {
    await resetUserPassword(resetModal.userId, { newPassword: resetForm.newPassword });
    message.success('密码重置成功');
    resetModal.open = false;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    resetModal.saving = false;
  }
}

// 方法说明：buildQueryParams —— 构建查询参数
function buildQueryParams() {
  return {
    keyword: query.keyword || undefined,
    status: query.status ?? undefined,
    orgId: query.orgId ?? undefined,
  };
}

// 方法说明：handleExport —— 处理导出
async function handleExport() {
  exporting.value = true;
  try {
    const blob = await exportUsers(buildQueryParams());
    const url = window.URL.createObjectURL(blob);
    const link = document.createElement('a');
    const stamp = new Date().toISOString().slice(0, 19).replace(/[-:T]/g, '');
    link.href = url;
    link.download = `users-${stamp}.xlsx`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    window.URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    exporting.value = false;
  }
}

// 方法说明：handleImport —— 处理导入
async function handleImport(options) {
  const file = options.file;
  if (!file || !file.name.toLowerCase().endsWith('.xlsx')) {
    message.warning(t('user.importFileTypeError'));
    options.onError?.(new Error('invalid file type'));
    return;
  }

  importing.value = true;
  try {
    const result = await importUsers(file);
    options.onSuccess?.('ok');
    if (result.failedCount > 0) {
      Modal.warning({
        title: t('user.importFailedTitle'),
        width: 640,
        content: h('div', [
          h(
            'p',
            t('user.importSummary', '', {
              total: result.total,
              success: result.successCount,
              failed: result.failedCount,
            }),
          ),
          ...(result.errors || [])
            .slice(0, 50)
            .map((item) =>
              h('div', { style: 'margin-top: 4px' }, `${item.rowNumber}: ${item.account || '-'} - ${item.message}`),
            ),
        ]),
      });
    } else {
      message.success(t('user.importAllSuccess', '', { success: result.successCount }));
    }
    pagination.current = 1;
    await loadData();
  } catch (error) {
    options.onError?.(error);
  } finally {
    importing.value = false;
  }
}

onMounted(async () => {
  await loadOptions();
  await loadData();
});
</script>
