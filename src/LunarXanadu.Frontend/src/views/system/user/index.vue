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
          <!-- 导出按钮改用 AuthButton 统一处理 system:user:export 权限校验，其他属性与图标插槽原样透传 -->
          <auth-button
            permission="system:user:export"
            :loading="exporting"
            data-testid="user-export"
            @click="handleExport"
          >
            <template #icon><DownloadOutlined /></template>
            {{ t('user.export') }}
          </auth-button>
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
          <!-- 新增按钮使用 AuthButton 统一校验 system:user:create 权限并保留主按钮图标插槽 -->
          <auth-button permission="system:user:create" type="primary" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增用户
          </auth-button>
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
            <!-- 跨租户全局超级管理员账号仅展示只读标签；普通行操作按钮统一交给 TableActions 按动作配置渲染 -->
            <div v-if="isCrossTenantGlobalUser(record)" class="table-actions">
              <a-tag color="blue">全局超级管理员</a-tag>
            </div>
            <table-actions v-else :actions="getUserActions(record)" />
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 用户新增/编辑弹窗：弹窗加宽至 1160px 并使用响应式栅格（宽屏一行 4 个基础输入项，中等宽度一行 3 个），
         新增时展示密码字段并应用创建校验规则，编辑时账号不可修改；超级管理员新增时可选择全部启用租户，
         编辑超级管理员自身时所属租户与所属机构两个字段禁用并保持空白 -->
    <form-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增用户' : '编辑用户'"
      :loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form
        ref="formRef"
        :model="form"
        :rules="formRules"
        layout="vertical"
      >
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="账号" name="account">
              <a-input v-model:value="form.account" :disabled="modal.mode === 'edit'" placeholder="请输入账号" />
            </a-form-item>
          </a-col>
          <a-col v-if="modal.mode === 'create'" :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="密码" name="password">
              <a-input-password v-model:value="form.password" placeholder="请输入密码" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="姓名" name="name">
              <a-input v-model:value="form.name" placeholder="请输入姓名" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="邮箱" name="email">
              <a-input v-model:value="form.email" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="手机号" name="phone">
              <a-input v-model:value="form.phone" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="性别" name="gender">
              <a-select v-model:value="form.gender" :options="genderOptions" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <!-- 所属租户：超级管理员新增用户可选择全部启用租户，切换后动态加载目标租户的机构/角色/职位；
               普通管理员新增/编辑仅只读展示所选机构自动带出的租户，编辑超级管理员自身时平台级账号不归属租户，字段留空 -->
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="所属租户" name="tenantId">
              <a-select
                v-if="isSuperAdminCreate"
                v-model:value="form.tenantId"
                :options="tenantOptions"
                placeholder="请选择所属租户"
                show-search
                option-filter-prop="label"
                data-testid="user-tenant"
                @change="handleTenantChange"
              />
              <a-input
                v-else
                :value="formTenantDisplay"
                :placeholder="formTenantPlaceholder"
                disabled
                data-testid="user-tenant-readonly"
              />
            </a-form-item>
          </a-col>
          <!-- 所属机构：超级管理员新增时需先选择租户再选择该租户下机构；编辑超级管理员自身时禁用留空；
               普通用户新增/编辑从当前租户机构树必选，用户归属租户仍由所选机构 TenantId 决定 -->
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="所属机构" name="orgId">
              <a-tree-select
                v-model:value="form.orgId"
                :tree-data="formOrgTreeSelect"
                :disabled="isOrgSelectDisabled"
                :placeholder="orgSelectPlaceholder"
                :loading="formOptionsLoading"
                tree-default-expand-all
                data-testid="user-org"
              />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="角色" name="roleIds">
              <a-select v-model:value="form.roleIds" mode="multiple" placeholder="请选择角色" :options="formRoleOptions" allow-clear />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="职位" name="positionIds">
              <a-select v-model:value="form.positionIds" mode="multiple" placeholder="请选择职位" :options="formPositionOptions" allow-clear />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-textarea v-model:value="form.remark" :rows="3" :maxlength="512" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </form-modal>

    <!-- 分配角色弹窗：多选角色并调用分配接口覆盖用户现有角色 -->
    <a-modal
      v-model:open="assignModal.open"
      :title="`分配角色 - ${assignModal.userName}`"
      :confirm-loading="assignModal.saving"
      :width="760"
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

    <!-- 重置密码弹窗：输入必填的新密码并提交后端重置（不做长度与复杂度拦截） -->
    <a-modal
      v-model:open="resetModal.open"
      :title="`重置密码 - ${resetModal.userName}`"
      :confirm-loading="resetModal.saving"
      :width="760"
      destroy-on-close
      @ok="handleResetSave"
    >
      <a-form layout="vertical">
        <a-form-item label="新密码" required>
          <a-input-password v-model:value="resetForm.newPassword" placeholder="请输入新密码" />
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
import { useUserStore } from '../../../stores/user';
import { TENANT_ID_KEY } from '../../../api/http';
import { useLocaleStore } from '../../../stores/locale';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';
import AuthButton from '../../../components/AuthButton.vue';
import FormModal from '../../../components/FormModal.vue';
import TableActions from '../../../components/TableActions.vue';

const userStore = useUserStore();
const localeStore = useLocaleStore();
// 国际化辅助方法：按 key 从语言包取文案，缺失时回退 fallback，并支持参数插值
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);
// 当前生效租户编号：超级管理员切换租户后写入 localStorage，缺省为平台默认租户 1；用于识别跨租户全局超级管理员账号
const effectiveTenantId = Number(localStorage.getItem(TENANT_ID_KEY)) || 1;
// 判断用户记录是否为跨租户的全局超级管理员：平台超级管理员账号在每个租户列表可见，但仅允许查看不允许编辑/删除
function isCrossTenantGlobalUser(record) {
  return !!record?.isSuperAdmin && Number(record.tenantId) !== effectiveTenantId;
}

// 用户列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 导出中标记：控制导出按钮 loading，防止重复下载
const exporting = ref(false);
// 导入中标记：控制导入按钮 loading，避免同时发起多次上传
const importing = ref(false);
// 当前页用户列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 当前租户完整机构树数据，用于查询条件中的“所属机构”筛选，并作为普通用户表单的机构选项来源
const orgTree = ref([]);
// 弹窗表单当前可用的机构树：超级管理员新增时随所选目标租户动态加载，普通场景复用当前租户机构树
const formOrgTree = ref([]);
// 当前租户全部角色列表，用于分配角色弹窗及普通用户表单的角色选项
const roles = ref([]);
// 当前租户全部职位列表，用于普通用户表单的职位选项
const positions = ref([]);
// 弹窗表单当前可选的角色列表：超级管理员切换目标租户时按该租户重新加载
const modalRoles = ref([]);
// 弹窗表单当前可选的职位列表：超级管理员切换目标租户时按该租户重新加载
const modalPositions = ref([]);
// 超级管理员可选择的全部租户列表，用于新增用户时选择目标归属租户
const tenants = ref([]);
// 表单跨租户选项加载标记：切换租户加载机构/角色/职位期间驱动选择框 loading
const formOptionsLoading = ref(false);
// 表单跨租户选项请求序号：快速切换租户时丢弃过期响应，避免旧租户选项覆盖新租户
let formTenantOptionsRequestId = 0;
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
// 选项由公共字典 user_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('user_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });
// 选项由公共字典 gender 动态加载，数组内容为接口失败时的兜底选项
const genderOptions = useDictOptions('gender', [
  { value: 0, label: '未知' },
  { value: 1, label: '男' },
  { value: 2, label: '女' },
], { valueType: 'number' });
// 分配角色弹窗的角色下拉选项：由当前租户角色列表计算为 { value: 角色 ID, label: 角色名称(编码) }；
// 跨租户的全局超级管理员角色仅展示不可选择，避免将其分配给其它租户用户导致角色归属校验失败。
const roleOptions = computed(() => roles.value.map((role) => ({
  value: role.id,
  label: `${role.name} (${role.code})`,
  disabled: role.code === 'super_admin' && Number(role.tenantId) !== effectiveTenantId,
})));
// 超级管理员新增用户时可选择的租户选项：仅展示启用租户，标签附带租户编码便于区分同名租户
const tenantOptions = computed(() =>
  tenants.value
    .filter((item) => item.status === 1)
    .map((item) => ({
      value: item.id,
      label: item.code ? `${item.name}（${item.code}）` : item.name || `租户 ${item.id}`,
    })),
);
// 用户表单角色选项：由弹窗当前租户角色列表计算为 { value: 角色 ID, label: 角色名称(编码) }；
// 跨目标租户的全局超级管理员角色禁止选择，避免提交后被后端按当前租户角色归属拒绝。
const formRoleOptions = computed(() => {
  const targetTenantId = userStore.isSuperAdmin && modal.mode === 'create' && form.tenantId
    ? Number(form.tenantId)
    : effectiveTenantId;
  return modalRoles.value.map((role) => ({
    value: role.id,
    label: `${role.name} (${role.code})`,
    disabled: role.code === 'super_admin' && Number(role.tenantId) !== targetTenantId,
  }));
});
// 用户表单职位选项：由弹窗当前租户职位列表计算为 { value: 职位 ID, label: 职位名称(编码) }
const formPositionOptions = computed(() =>
  modalPositions.value.map((position) => ({ value: position.id, label: `${position.name} (${position.code})` })),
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
// 查询条件机构筛选的树选择数据：由当前租户 orgTree 递归转换得到
const orgTreeSelect = computed(() => mapOrgNodes(orgTree.value));
// 用户弹窗表单机构选择数据：由弹窗当前目标租户 formOrgTree 递归转换得到
const formOrgTreeSelect = computed(() => mapOrgNodes(formOrgTree.value));
// 递归在机构树中查找指定 Id 的节点，供用户弹窗根据所选机构回显所属租户名称与租户 id
function findOrgNode(nodes, id) {
  for (const node of nodes || []) {
    if (node.id === id) return node;
    const found = node.children?.length ? findOrgNode(node.children, id) : null;
    if (found) return found;
  }
  return null;
}
// 当前表单所选机构对应的节点；用户所属租户只由该机构的 tenantId 决定，前端仅做只读展示
const selectedOrgNode = computed(() => (form.orgId ? findOrgNode(formOrgTree.value, form.orgId) : null));
// 所属机构自动带出的租户名称：选择机构后展示其 tenantName，未选择时为空由占位提示引导选择机构
const derivedTenantName = computed(() => selectedOrgNode.value?.tenantName || '');

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、
// editingId 记录编辑目标 ID、isSuperAdmin 标记编辑目标是否为平台超级管理员
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null, isSuperAdmin: false });
// 用户表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 生成默认用户表单：状态默认启用、性别未知、租户与机构未选择，角色与职位为空数组
const emptyForm = () => ({
  account: '',
  password: '',
  name: '',
  email: '',
  phone: '',
  gender: 0,
  status: 1,
  tenantId: undefined,
  orgId: undefined,
  roleIds: [],
  positionIds: [],
  remark: '',
});
// 用户新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 用户表单校验规则：新增时账号/密码/姓名/所属机构必填，超级管理员新增还需选择所属租户；
// 编辑时账号不可修改且密码不校验，普通用户所属机构必填；编辑超级管理员自身时平台级账号
// 不归属具体机构与租户，不校验所属机构与所属租户，保证两个字段可以保持空白。
const formRules = computed(() => {
  const rules = {
    account: [{ required: true, message: '请输入账号' }],
    password: [{ required: true, message: '请输入密码' }],
    name: [{ required: true, message: '请输入姓名' }],
    orgId: [{ required: true, message: '请选择所属机构' }],
  };
  if (userStore.isSuperAdmin && modal.mode === 'create') {
    rules.tenantId = [{ required: true, message: '请选择所属租户', trigger: 'change' }];
  }
  if (modal.mode === 'edit') {
    delete rules.account;
    delete rules.password;
    if (modal.isSuperAdmin) {
      delete rules.orgId;
      delete rules.tenantId;
    }
  }
  return rules;
});
// 是否处于超级管理员新增用户场景：此场景下所属租户由下拉框从全部启用租户中选择
const isSuperAdminCreate = computed(() => userStore.isSuperAdmin && modal.mode === 'create');
// 所属机构选择是否禁用：编辑超级管理员自身时禁用留空；超级管理员新增未选择租户前也禁用，避免跨租户错选机构
const isOrgSelectDisabled = computed(
  () =>
    (modal.mode === 'edit' && modal.isSuperAdmin) ||
    (isSuperAdminCreate.value && !form.tenantId),
);
// 所属机构选择框占位提示：超级管理员自身保持空白，超级管理员新增未选租户时提示先选租户，其余提示选择机构
const orgSelectPlaceholder = computed(() => {
  if (modal.mode === 'edit' && modal.isSuperAdmin) return '';
  if (isSuperAdminCreate.value && !form.tenantId) return '请先选择所属租户';
  return '请选择所属机构';
});
// 只读所属租户展示文案：超级管理员自身不归属租户、超级管理员新增由下拉选择租户，两种情况均不回显自动带出租户
const formTenantDisplay = computed(() => {
  if (isSuperAdminCreate.value || (modal.mode === 'edit' && modal.isSuperAdmin)) return '';
  return derivedTenantName.value;
});
// 只读所属租户占位提示：编辑超级管理员自身时保持空白，其他场景提示选择机构后自动带出
const formTenantPlaceholder = computed(() =>
  modal.mode === 'edit' && modal.isSuperAdmin ? '' : '选择所属机构后自动带出',
);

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

// 并行加载当前租户机构树、全部角色与全部职位，一次填充查询筛选、分配角色与普通用户表单所需的数据源
async function loadOptions() {
  try {
    const [orgData, roleData, positionData] = await Promise.all([
      getOrgTree(),
      getAllRoles(),
      getAllPositions(),
    ]);
    orgTree.value = orgData || [];
    roles.value = roleData || [];
    positions.value = positionData || [];
  } catch {
    // 错误提示由 http 拦截器统一处理。
  }
}

// 加载超级管理员可选择的目标租户列表：仅超级管理员请求平台扩展租户分页接口，
// 普通管理员清空租户列表避免无权限请求；失败时保留空列表且由页面表单校验提示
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

// 将当前租户的机构/角色/职位选项同步到弹窗表单：普通用户新增/编辑与编辑普通用户时复用当前租户数据
function applyCurrentTenantFormOptions() {
  formOrgTree.value = orgTree.value;
  modalRoles.value = roles.value;
  modalPositions.value = positions.value;
  formOptionsLoading.value = false;
}

// 按目标租户加载弹窗表单选项：超级管理员新增其他租户用户时通过 X-Tenant-Id 请求头
// 加载该租户的机构树、角色与职位列表，并丢弃快速切换租户产生的过期响应
async function loadTargetTenantFormOptions(tenantId) {
  const requestId = ++formTenantOptionsRequestId;
  if (!tenantId) {
    formOrgTree.value = [];
    modalRoles.value = [];
    modalPositions.value = [];
    formOptionsLoading.value = false;
    return;
  }

  formOptionsLoading.value = true;
  try {
    const [orgData, roleData, positionData] = await Promise.all([
      getOrgTree(tenantId),
      getAllRoles(tenantId),
      getAllPositions(tenantId),
    ]);
    // 仅最新一次租户切换请求的结果可以写入表单选项，避免慢响应覆盖后来选择的租户
    if (requestId !== formTenantOptionsRequestId) {
      return;
    }
    formOrgTree.value = orgData || [];
    modalRoles.value = roleData || [];
    modalPositions.value = positionData || [];
  } catch {
    if (requestId === formTenantOptionsRequestId) {
      formOrgTree.value = [];
      modalRoles.value = [];
      modalPositions.value = [];
    }
  } finally {
    if (requestId === formTenantOptionsRequestId) {
      formOptionsLoading.value = false;
    }
  }
}

// 超级管理员新增用户切换所属租户：清空旧租户已选机构/角色/职位，再加载新租户的选项，
// 防止跨租户提交旧租户主键导致后端校验“无效的角色/职位/机构”
function handleTenantChange(value) {
  form.orgId = undefined;
  form.roleIds = [];
  form.positionIds = [];
  formOrgTree.value = [];
  modalRoles.value = [];
  modalPositions.value = [];
  loadTargetTenantFormOptions(value);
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

// 以默认空白表单打开新增用户弹窗并清空编辑目标 ID：
// 超级管理员新增时所属租户/所属机构均保持空白并等待先选择租户，再从全部启用租户中选择目标租户；
// 普通管理员新增时租户仍由所选机构自动带出，直接使用当前租户的机构/角色/职位选项
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  modal.isSuperAdmin = false;
  resetFormObject();
  formTenantOptionsRequestId += 1;
  if (userStore.isSuperAdmin) {
    formOrgTree.value = [];
    modalRoles.value = [];
    modalPositions.value = [];
    formOptionsLoading.value = false;
    // 每次打开弹窗刷新租户下拉，确保刚创建的租户也能立即被选中
    loadTenants();
  } else {
    applyCurrentTenantFormOptions();
  }
  modal.open = true;
}

// 打开编辑用户弹窗：先按 ID 拉取用户详情，再拷贝字段到表单并切换编辑模式；
// 编辑超级管理员自身时平台级账号无机构/租户归属，两个字段回填为空并禁用；普通用户所属机构必填用于回显与调整归属机构
async function openEdit(record) {
  try {
    // 先获取用户详情，确保 roleIds/positionIds/orgId 等完整字段可用于回填
    const detail = await getUser(record.id);
    modal.mode = 'edit';
    modal.editingId = detail.id;
    modal.isSuperAdmin = !!detail.isSuperAdmin;
    formTenantOptionsRequestId += 1;
    // 回填详情数据：数组做浅拷贝避免直接引用接口对象，空值归一为表单默认值；
    // 超级管理员机构字段强制留空，普通用户沿用详情返回的机构主键
    resetFormObject({
      account: detail.account,
      name: detail.name || '',
      email: detail.email || '',
      phone: detail.phone || '',
      gender: detail.gender ?? 0,
      status: detail.status ?? 1,
      orgId: detail.isSuperAdmin ? undefined : detail.orgId ?? undefined,
      roleIds: [...(detail.roleIds || [])],
      positionIds: [...(detail.positionIds || [])],
      remark: detail.remark || '',
    });
    applyCurrentTenantFormOptions();
    modal.open = true;
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 组装新增/更新共用载荷：可选文本 trim 后为空转 null，roleIds/positionIds 以 ID 数组提交；
// 不提交 tenantId，普通用户所属租户完全由后端按必选的 orgId 对应机构的 TenantId 自动确定；
// 编辑超级管理员自身时 orgId 为 null，后端按平台级账号清空机构绑定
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
      // 新增时额外提交账号与初始密码，再展开公共资料字段；超级管理员新增用户时把所选目标租户
      // 作为 X-Tenant-Id 请求头传给后端，使校验与写入落到目标租户数据库，普通管理员沿用当前租户上下文
      const targetTenantId = userStore.isSuperAdmin ? form.tenantId : undefined;
      const createdId = await createUser(
        {
          account: form.account.trim(),
          password: form.password,
          ...buildPayload(),
        },
        targetTenantId,
      );
      // 用户管理菜单绑定启用的系统菜单审批流程时，后端返回 0 表示新增已进入审批待生效，审批通过后才会出现在用户列表。
      if (Number(createdId) > 0) {
        message.success('新增成功');
      } else {
        message.info('已提交审批，审批通过后生效');
      }
    } else {
      // 编辑仅提交可修改资料，账号与密码不随更新提交；普通用户所属机构必填且租户随机构保持当前租户，
      // 编辑超级管理员自身时所属机构为空，后端按平台级账号清空机构绑定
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

/**
 * 组装用户行操作配置：操作列按钮统一交给 TableActions 渲染，权限码、危险样式、禁用条件与二次确认都在配置中声明。
 * 删除动作的 onClick 失败时会抛出异常让确认弹窗保持不关闭，同时接口拦截器已弹出具体错误提示。
 * @param {object} record 当前用户行数据
 * @returns {Array<object>} TableActions 动作配置数组
 */
function getUserActions(record) {
  return [
    {
      key: 'edit',
      label: '编辑',
      permission: 'system:user:update',
      onClick: () => openEdit(record),
    },
    {
      key: 'assign',
      label: '分配角色',
      permission: 'system:user:assign-role',
      onClick: () => openAssign(record),
    },
    {
      key: 'reset',
      label: '重置密码',
      permission: 'system:user:reset-password',
      onClick: () => openReset(record),
    },
    {
      key: 'delete',
      label: '删除',
      permission: 'system:user:delete',
      danger: true,
      disabled: record.account === 'admin' || record.isSuperAdmin,
      confirm: {
        title: `确认删除用户「${record.name}」？`,
        content: '删除后该用户将无法登录，且关联角色会被清理。',
        okText: '删除',
        cancelText: '取消',
        okType: 'danger',
      },
      onClick: () => handleDelete(record),
    },
  ];
}

/**
 * 删除用户：由 TableActions 二次确认后调用，成功后提示并刷新列表；失败抛出异常保持确认框打开。
 * @param {object} record 当前用户行数据
 */
async function handleDelete(record) {
  try {
    await deleteUser(record.id);
    message.success('删除成功');
    loadData();
  } catch {
    throw new Error('删除失败');
  }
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

// 重置用户密码：前端仅校验新密码必填，提交成功后关闭弹窗
async function handleResetSave() {
  // 前端仅校验新密码必填，不做长度与复杂度限制（与后端重置密码规则保持一致）
  if (!resetForm.newPassword) {
    message.warning('请输入新密码');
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

// 页面挂载后并行加载当前租户机构/角色/职位数据源与超级管理员租户下拉数据，再加载用户列表
onMounted(async () => {
  await Promise.all([loadOptions(), loadTenants()]);
  await loadData();
});
</script>
