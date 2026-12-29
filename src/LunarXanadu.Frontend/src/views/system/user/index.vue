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
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const exporting = ref(false);
const importing = ref(false);
const rows = ref([]);
const orgTree = ref([]);
const roles = ref([]);
const positions = ref([]);
const query = reactive({ keyword: '', status: undefined, orgId: undefined });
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
const roleOptions = computed(() => roles.value.map((role) => ({ value: role.id, label: `${role.name} (${role.code})` })));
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

function mapOrgNodes(nodes) {
  return (nodes || []).map((node) => ({
    title: node.name,
    value: node.id,
    ...(node.children?.length ? { children: mapOrgNodes(node.children) } : {}),
  }));
}
const orgTreeSelect = computed(() => mapOrgNodes(orgTree.value));

const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const formRef = ref();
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

const assignModal = reactive({ open: false, saving: false, userId: null, userName: '' });
const assignForm = reactive({ roleIds: [] });
const resetModal = reactive({ open: false, saving: false, userId: null, userName: '' });
const resetForm = reactive({ newPassword: '' });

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

function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

function handleSearch() {
  pagination.current = 1;
  loadData();
}

function handleReset() {
  query.keyword = '';
  query.status = undefined;
  query.orgId = undefined;
  pagination.current = 1;
  loadData();
}

function resetFormObject(values = {}) {
  Object.assign(form, emptyForm(), values);
}

function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  resetFormObject();
  modal.open = true;
}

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

function openAssign(record) {
  assignModal.userId = record.id;
  assignModal.userName = record.name || record.account;
  assignForm.roleIds = [...(record.roleIds || [])];
  assignModal.open = true;
}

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

function openReset(record) {
  resetModal.userId = record.id;
  resetModal.userName = record.name || record.account;
  resetForm.newPassword = '';
  resetModal.open = true;
}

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

function buildQueryParams() {
  return {
    keyword: query.keyword || undefined,
    status: query.status ?? undefined,
    orgId: query.orgId ?? undefined,
  };
}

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
