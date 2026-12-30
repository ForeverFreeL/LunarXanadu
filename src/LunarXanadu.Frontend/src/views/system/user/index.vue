<!--
  页面说明：系统管理 - 用户管理页（src/LunarXanadu.Frontend/src/views/system/user/index.vue）
  对应后端：system API 的 /system/users 系列接口（分页列表、详情、创建、更新、删除、分配角色、重置密码、导入、导出）
  核心流程：按关键字/状态/所属机构分页筛选用户；新增/编辑弹窗维护账号、姓名、联系方式、性别、状态、机构、角色、职位；
           支持单独分配角色、重置密码、删除（admin 与超级管理员禁用）；支持按当前筛选条件导出 Excel，
           以及上传 .xlsx 批量导入并展示成功/失败统计与前 50 条失败明细。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按关键字/状态/所属机构筛选；导出、导入与新增用户按钮位于表格工具栏左侧并按对应权限码显隐 -->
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
      </div>

      <!-- 用户分页表格：展示账号、姓名、机构、角色/职位、状态、最后登录与创建时间；admin/超级管理员禁用删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1560 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button
            v-if="can('system:user:export')"
            :loading="exporting"
            data-testid="user-export"
            @click="handleExport"
          >
            <template #icon><DownloadOutlined /></template>
            {{ t('user.export') }}
          </a-button>
          <!-- 用户导入：仅接受 .xlsx 文件，通过自定义上传请求调用后端并展示导入结果 -->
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
        </template>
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
      </app-data-table>
    </a-card>

    <!-- 用户新增/编辑弹窗：新增时展示密码字段并应用创建校验规则，编辑时账号不可修改 -->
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
          <!-- 所属租户：超级管理员可手动选择目标租户并加载该租户机构/角色/职位；普通管理员只能归属当前登录租户，只读展示 -->
          <a-col v-if="userStore.isSuperAdmin" :span="12">
            <a-form-item label="所属租户" name="tenantId">
              <a-select
                v-model:value="form.tenantId"
                :options="tenantOptions"
                placeholder="请选择所属租户"
                @change="handleTenantChange"
              />
            </a-form-item>
          </a-col>
          <a-col v-else :span="12">
            <a-form-item label="所属租户">
              <a-input :value="currentTenantDisplay" disabled />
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

    <!-- 分配角色弹窗：多选角色并调用分配接口覆盖用户现有角色 -->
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

    <!-- 重置密码弹窗：输入不少于 6 位的新密码并提交后端重置 -->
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
// ===== 脚本逻辑：用户分页管理、角色分配、密码重置与 Excel 导入导出 =====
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
import { getTenants } from '../../../api/operations';
import { TENANT_ID_KEY } from '../../../api/http';
import { useUserStore } from '../../../stores/user';
import { useLocaleStore } from '../../../stores/locale';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const localeStore = useLocaleStore();
// 国际化辅助方法：按 key 从语言包取文案，缺失时回退 fallback，并支持参数插值
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 用户列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 导出中标记：控制导出按钮 loading，防止重复下载
const exporting = ref(false);
// 导入中标记：控制导入按钮 loading，避免同时发起多次上传
const importing = ref(false);
// 当前页用户列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 完整机构树数据，用于查询条件与用户表单中的“所属机构”树选择
const orgTree = ref([]);
// 全部角色列表，用于角色下拉选项与分配角色弹窗
const roles = ref([]);
// 全部职位列表，用于用户表单中的职位多选
const positions = ref([]);
// 租户列表（仅超级管理员加载）：用于用户弹窗所属租户下拉与确定目标租户 ID
const tenants = ref([]);
// 租户下拉选项：仅展示启用租户，标签包含名称与编码便于区分
const tenantOptions = computed(() =>
  tenants.value
    .filter((item) => item.status === 1)
    .map((item) => ({ value: item.id, label: `${item.name}（${item.code}）` })),
);
// 普通管理员只读展示的当前账号租户名称：来自个人资料 tenantName，兜底显示当前租户编号
const currentTenantDisplay = computed(() => {
  if (userStore.userInfo?.tenantName) return userStore.userInfo.tenantName;
  const tenantId = userStore.userInfo?.tenantId || localStorage.getItem(TENANT_ID_KEY) || 1;
  return `租户 ${tenantId}`;
});
/**
 * 读取当前页面正在查看的租户 ID（超级管理员可通过顶栏切换租户写入本地存储）：
 * 优先使用本地 TENANT_ID_KEY，其次使用个人资料 tenantId，最后回退默认租户 1。
 */
function currentViewTenantId() {
  return Number(localStorage.getItem(TENANT_ID_KEY)) || userStore.userInfo?.tenantId || 1;
}
// 列表筛选条件：keyword 模糊匹配账号/姓名/手机号/邮箱，status 为启用状态，orgId 为所属机构筛选
const query = reactive({ keyword: '', status: undefined, orgId: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 状态与性别选项：状态 1=启用、0=禁用；性别 0=未知、1=男、2=女
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];
const genderOptions = [
  { value: 0, label: '未知' },
  { value: 1, label: '男' },
  { value: 2, label: '女' },
];
// 角色下拉选项：由角色列表计算为 { value: 角色 ID, label: 角色名称(编码) }
const roleOptions = computed(() => roles.value.map((role) => ({ value: role.id, label: `${role.name} (${role.code})` })));
// 职位下拉选项：由职位列表计算为 { value: 职位 ID, label: 职位名称(编码) }
const positionOptions = computed(() =>
  positions.value.map((position) => ({ value: position.id, label: `${position.name} (${position.code})` })),
);

// 表格列定义：账号、所属租户、姓名、所属机构、角色、职位、状态、最后登录、创建时间与操作列
const columns = [
  { title: '账号', dataIndex: 'account', key: 'account', width: 130 },
  { title: '所属租户', dataIndex: 'tenantName', key: 'tenantName', width: 130 },
  { title: '姓名', dataIndex: 'name', key: 'name', width: 110 },
  { title: '所属机构', dataIndex: 'orgName', key: 'orgName', width: 140 },
  { title: '角色', dataIndex: 'roles', key: 'roles', width: 180 },
  { title: '职位', dataIndex: 'positions', key: 'positions', width: 160 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '最后登录', dataIndex: 'lastLoginTime', key: 'lastLoginTime', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 300, fixed: 'right' },
];

// 递归把机构树转换为 TreeSelect 结构：名称映射为 title、ID 映射为 value，并保留 children 层级
function mapOrgNodes(nodes) {
  return (nodes || []).map((node) => ({
    title: node.name,
    value: node.id,
    ...(node.children?.length ? { children: mapOrgNodes(node.children) } : {}),
  }));
}
// 查询条件与用户表单共用的机构树选择数据：由 orgTree 递归转换得到
const orgTreeSelect = computed(() => mapOrgNodes(orgTree.value));

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 用户表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 生成默认用户表单：状态默认启用、性别未知、机构未选择，角色与职位为空数组；tenantId 仅超级管理员创建时可编辑
const emptyForm = () => ({
  account: '',
  password: '',
  tenantId: undefined,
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
// 用户新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 新增用户校验规则：账号必填且为 3-32 位字母/数字/下划线/点/短横线，密码必填且长度 6-64 位，姓名必填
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
// 编辑用户校验规则：账号不可修改，仅校验姓名必填
const updateRules = {
  name: [{ required: true, message: '请输入姓名' }],
};

// 分配角色弹窗状态：open 显隐、saving 保存中标记、userId/userName 记录目标用户
const assignModal = reactive({ open: false, saving: false, userId: null, userName: '' });
// 分配角色弹窗表单：保存目标用户选中的角色 ID 列表
const assignForm = reactive({ roleIds: [] });
// 重置密码弹窗状态：open 显隐、saving 保存中标记、userId/userName 记录目标用户
const resetModal = reactive({ open: false, saving: false, userId: null, userName: '' });
// 重置密码弹窗表单：保存新密码明文供提交后端加密更新
const resetForm = reactive({ newPassword: '' });

// 分页加载用户列表：携带页码、每页条数与筛选条件，空值转 undefined，异常由 http 拦截器统一提示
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

// 并行加载机构树、全部角色与全部职位，一次填充筛选与表单所需的下拉数据源；
// tenantId 传入时作为 X-Tenant-Id 覆盖本地租户上下文，供超级管理员切换目标租户时加载该租户的下拉选项
async function loadOptions(tenantId) {
  try {
    const [orgData, roleData, positionData] = await Promise.all([
      getOrgTree(tenantId),
      getAllRoles(tenantId),
      getAllPositions(tenantId),
    ]);
    orgTree.value = orgData || [];
    roles.value = roleData || [];
    positions.value = positionData || [];
  } catch {
    // 错误提示由 http 拦截器统一处理。
  }
}

// 加载租户下拉选项：仅超级管理员需要，分页取前 100 条未删除租户供用户弹窗选择所属租户
async function loadTenants() {
  if (!userStore.isSuperAdmin) {
    tenants.value = [];
    return;
  }
  try {
    const data = await getTenants({ pageIndex: 1, pageSize: 100 });
    tenants.value = data.items || [];
  } catch {
    tenants.value = [];
  }
}

// 超级管理员在用户弹窗中切换所属租户时：清空原租户的机构/角色/职位选择并重新加载目标租户的可选项，
// 避免把源租户的机构/角色 ID 提交到目标租户形成无效关联。
async function handleTenantChange(tenantId) {
  form.orgId = undefined;
  form.roleIds = [];
  form.positionIds = [];
  await loadOptions(tenantId);
}

// 表格分页变化时同步页码与每页条数并重新加载
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按当前筛选条件重新加载用户列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字/状态/机构筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  query.orgId = undefined;
  pagination.current = 1;
  loadData();
}

// 将表单重置为默认空白值并合并传入数据，统一新增与编辑回填逻辑
function resetFormObject(values = {}) {
  Object.assign(form, emptyForm(), values);
}

// 以默认空白表单打开新增用户弹窗并清空编辑目标 ID；超级管理员默认选中当前查看租户并加载该租户下拉选项，普通管理员不携带租户由后端自动取当前租户
async function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  resetFormObject({ tenantId: userStore.isSuperAdmin ? currentViewTenantId() : undefined });
  if (userStore.isSuperAdmin) {
    await loadOptions(form.tenantId);
  }
  modal.open = true;
}

// 打开编辑用户弹窗：先按 ID 拉取用户详情，再拷贝字段到表单并切换编辑模式；超级管理员回填租户并加载该租户下拉选项
async function openEdit(record) {
  try {
    // 先获取用户详情，确保 roleIds/positionIds/orgId 等完整字段可用于回填
    const detail = await getUser(record.id);
    modal.mode = 'edit';
    modal.editingId = detail.id;
    // 回填详情数据：数组做浅拷贝避免直接引用接口对象，空值归一为表单默认值
    resetFormObject({
      account: detail.account,
      tenantId: detail.tenantId,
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
    if (userStore.isSuperAdmin && detail.tenantId) {
      await loadOptions(detail.tenantId);
    }
    modal.open = true;
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 组装新增/更新共用载荷：可选文本 trim 后为空转 null，角色与职位以 ID 数组提交；
// 仅超级管理员提交 tenantId，普通管理员不提交租户字段由后端强制当前登录租户。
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
    ...(userStore.isSuperAdmin && form.tenantId ? { tenantId: form.tenantId } : {}),
  };
}

// 保存用户：校验通过后按创建/编辑模式提交，成功后关闭弹窗并刷新列表
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }

  modal.saving = true;
  try {
    if (modal.mode === 'create') {
      // 新增时额外提交账号与初始密码，再展开公共资料字段；超级管理员选择其他租户时通过 X-Tenant-Id 请求头把请求路由到目标租户
      await createUser(
        {
          account: form.account.trim(),
          password: form.password,
          ...buildPayload(),
        },
        userStore.isSuperAdmin ? form.tenantId : undefined,
      );
      message.success('新增成功');
    } else {
      // 编辑仅提交可修改资料，账号与密码不随更新提交；租户调整由后端仅对超级管理员生效
      await updateUser(modal.editingId, buildPayload());
      message.success('修改成功');
    }
    // 保存成功后关闭弹窗并刷新当前列表
    modal.open = false;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    modal.saving = false;
  }
}

// 删除用户：二次确认并提示删除后无法登录及角色关联清理，成功后刷新列表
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

// 打开分配角色弹窗：记录目标用户并复制其现有角色 ID 作为初始选中值
function openAssign(record) {
  assignModal.userId = record.id;
  assignModal.userName = record.name || record.account;
  assignForm.roleIds = [...(record.roleIds || [])];
  assignModal.open = true;
}

// 提交用户角色分配：以选中的角色 ID 列表覆盖用户现有角色，成功后关闭弹窗并刷新列表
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

// 打开重置密码弹窗：记录目标用户并清空上次输入的新密码
function openReset(record) {
  resetModal.userId = record.id;
  resetModal.userName = record.name || record.account;
  resetForm.newPassword = '';
  resetModal.open = true;
}

// 重置用户密码：前端校验新密码非空且不少于 6 位，提交成功后关闭弹窗
async function handleResetSave() {
  // 前端先校验新密码非空且不少于 6 位，减少无效请求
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

// 复用列表筛选参数用于导出：空值统一转 undefined，保证导出结果与当前查询条件一致
function buildQueryParams() {
  return {
    keyword: query.keyword || undefined,
    status: query.status ?? undefined,
    orgId: query.orgId ?? undefined,
  };
}

// 导出用户 Excel：按当前筛选条件请求二进制文件流并通过临时链接触发浏览器下载
async function handleExport() {
  exporting.value = true;
  try {
    const blob = await exportUsers(buildQueryParams());
    const url = window.URL.createObjectURL(blob);
    const link = document.createElement('a');
    // 生成到秒的紧凑时间戳作为下载文件名后缀，避免多次导出重名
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

// 导入用户 Excel：校验文件类型后提交后端解析，统计成功/失败数量并展示失败明细，最后刷新列表
async function handleImport(options) {
  const file = options.file;
  // 仅允许 .xlsx 文件，类型不符时提示并回调 onError 结束上传状态
  if (!file || !file.name.toLowerCase().endsWith('.xlsx')) {
    message.warning(t('user.importFileTypeError'));
    options.onError?.(new Error('invalid file type'));
    return;
  }

  importing.value = true;
  try {
    // 将原始 File 对象提交后端解析导入，成功后回调上传组件 onSuccess
    const result = await importUsers(file);
    options.onSuccess?.('ok');
    // 存在失败行时弹窗展示总数/成功/失败统计及前 50 条按行号的失败原因，否则直接提示全部成功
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
    // 接口异常时回调上传组件 onError 标记失败，错误提示由拦截器统一处理
    options.onError?.(error);
  } finally {
    importing.value = false;
  }
}

// 页面挂载后并行加载租户（仅超管）、机构/角色/职位数据源，再加载用户列表
onMounted(async () => {
  await Promise.all([loadTenants(), loadOptions()]);
  await loadData();
});
</script>
