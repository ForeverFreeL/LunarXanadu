<!--
  页面说明：系统管理 - 机构（组织架构）管理页（src/LunarXanadu.Frontend/src/views/system/org/index.vue）
  对应后端：system API 的 /system/orgs 系列接口（机构树查询、创建、更新、删除）
  核心流程：树形表格展示多级组织架构；支持新增根机构或子机构、编辑、删除（存在下级机构或用户时后端拒绝）；
           弹窗维护上级机构、名称、唯一编码、排序、状态及负责人/电话/邮箱等联系信息。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 页面标题栏：提示当前页用于维护树形组织架构；新增根机构与刷新按钮位于表格工具栏左侧 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <span style="font-weight: 600">机构管理</span>
          <span style="color: rgba(0, 0, 0, 0.45)">维护树形组织架构</span>
        </div>
      </div>

      <!-- 机构树形表格：展示所属租户、机构名称、编码、排序、负责人、电话、邮箱、状态与创建时间；跨租户使用 tenantId:id 组合 rowKey 避免主键重复 -->
      <app-data-table @refresh="loadData"
        row-key="rowKey"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="false"
        :expanded-row-keys="expandedKeys"
        @expanded-rows-change="(keys) => (expandedKeys = keys)"
      >
        <template #toolbar-buttons>
          <!-- 新增按钮改用 AuthButton 统一处理 system:org:create 权限并透传图标插槽 -->
          <auth-button permission="system:org:create" type="primary" @click="openCreate(null)">
            <template #icon><PlusOutlined /></template>
            新增机构
          </auth-button>
          <a-button @click="loadData">
            <template #icon><ReloadOutlined /></template>
            {{ t('common.refresh') }}
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <!-- 机构行操作统一交给 TableActions 渲染，权限码、危险样式与删除二次确认在动作配置中声明 -->
            <table-actions :actions="getOrgActions(record)" />
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 机构编辑弹窗：宽度加宽至 1160px 并使用响应式栅格（宽屏 4 列/中屏 3 列），上级机构通过树选择指定，机构编码需符合格式校验，联系信息均为选填 -->
    <form-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增机构' : '编辑机构'"
      :loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="上级机构" name="parentId">
              <a-tree-select
                v-model:value="form.parentKey"
                :tree-data="orgTreeSelect"
                placeholder="不选则为根机构"
                tree-default-expand-all
                allow-clear
                @change="handleParentChange"
              />
            </a-form-item>
          </a-col>
          <!-- 所属租户：新增根机构时必填（超级管理员可选择目标租户，普通管理员默认当前租户只读）；子机构自动继承上级机构租户只读；编辑时租户不可修改 -->
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="所属租户" name="tenantId">
              <a-select
                v-if="userStore.isSuperAdmin && modal.mode === 'create' && form.parentId === 0"
                v-model:value="form.tenantId"
                :options="tenantOptions"
                placeholder="请选择所属租户"
                data-testid="org-tenant"
              />
              <a-input v-else :value="currentOrgTenantDisplay" disabled />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="机构名称" name="name">
              <a-input v-model:value="form.name" placeholder="请输入机构名称" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="机构编码" name="code">
              <a-input v-model:value="form.code" placeholder="例如 HQ" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="排序" name="sort">
              <a-input-number v-model:value="form.sort" :min="0" style="width: 100%" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="负责人" name="leader">
              <a-input v-model:value="form.leader" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="联系电话" name="phone">
              <a-input v-model:value="form.phone" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="邮箱" name="email">
              <a-input v-model:value="form.email" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-textarea v-model:value="form.remark" :rows="2" :maxlength="512" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </form-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：树形机构维护、上级机构树选择与机构信息表单校验 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined } from '@ant-design/icons-vue';
import { createOrg, deleteOrg, getOrgTree, updateOrg } from '../../../api/system';
import { getTenants } from '../../../api/operations';
import { TENANT_ID_KEY } from '../../../api/http';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';
import AuthButton from '../../../components/AuthButton.vue';
import FormModal from '../../../components/FormModal.vue';
import TableActions from '../../../components/TableActions.vue';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const userStore = useUserStore();

// 机构树加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 机构树形列表数据，作为表格 dataSource 并用于构建上级机构选择树
const rows = ref([]);
// 表格当前展开的机构行 ID 集合，加载后默认展开全部层级
const expandedKeys = ref([]);

// 租户列表（超级管理员加载）与下拉选项：根机构新增时用于选择所属租户，显示名称与编码便于区分
const tenants = ref([]);
const tenantOptions = computed(() =>
  tenants.value
    .filter((item) => item.status === 1)
    .map((item) => ({ value: item.id, label: `${item.name}（${item.code}）` })),
);
// 读取当前页面正在查看的租户 ID：超级管理员顶栏切换租户时写入本地存储，普通用户取个人资料租户
function currentViewTenantId() {
  return Number(localStorage.getItem(TENANT_ID_KEY)) || userStore.userInfo?.tenantId || 1;
}
// 所属租户只读展示文案：优先匹配租户下拉中的名称，普通管理员或下拉未加载时回退个人资料租户名称/编号
const currentOrgTenantDisplay = computed(() => {
  const id = form.tenantId;
  if (!id) return '';
  const option = tenantOptions.value.find((item) => item.value === id);
  if (option) return option.label;
  if (id === (userStore.userInfo?.tenantId || currentViewTenantId())) {
    return userStore.userInfo?.tenantName || `租户 ${id}`;
  }
  return `租户 ${id}`;
});

// 状态选项与表格列定义：状态 1=启用、0=禁用；表格覆盖机构基本信息、所属租户、负责人、联系方式和创建时间
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });
const columns = [
  { title: '机构名称', dataIndex: 'name', key: 'name', width: 220 },
  { title: '所属租户', dataIndex: 'tenantName', key: 'tenantName', width: 140 },
  { title: '机构编码', dataIndex: 'code', key: 'code', width: 140 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 80 },
  { title: '负责人', dataIndex: 'leader', key: 'leader', width: 110 },
  { title: '联系电话', dataIndex: 'phone', key: 'phone', width: 140 },
  { title: '邮箱', dataIndex: 'email', key: 'email', width: 180 },
  { title: t('common.status'), dataIndex: 'status', key: 'status', width: 90 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: t('common.actions'), key: 'actions', width: 230, fixed: 'right' },
];

// 递归把机构树转换为 TreeSelect 结构：节点 value 使用 tenantId:id 组合 rowKey（不同独立库租户机构 Id 可能重复），
// 超级管理员在跨租户机构树中会附带所属租户名称便于区分，并保留 children 层级
function mapNodes(nodes) {
  return (nodes || []).map((node) => {
    const tenantSuffix = userStore.isSuperAdmin && (node.tenantName || node.tenantId) ? `（${node.tenantName || `租户 ${node.tenantId}`}）` : '';
    return {
      title: `${node.name}${tenantSuffix}`,
      value: node.rowKey,
      ...(node.children?.length ? { children: mapNodes(node.children) } : {}),
    };
  });
}
// 上级机构树选择数据：顶层补充“根机构”（value=0），children 为后端返回的机构树
const orgTreeSelect = computed(() => [
  { title: '根机构', value: 0, children: mapNodes(rows.value) },
]);

// 递归收集全部机构 RowKey（tenantId:id），用于加载后默认展开整棵多租户机构树
function collectAllKeys(nodes, result = []) {
  for (const node of nodes || []) {
    result.push(node.rowKey);
    if (node.children?.length) {
      collectAllKeys(node.children, result);
    }
  }
  return result;
}

// 递归在机构树中按 RowKey（tenantId:id）查找节点，用于父机构变化时读取上级机构绑定的租户与数字 Id
function findOrgNodeByKey(nodes, rowKey) {
  for (const node of nodes || []) {
    if (String(node.rowKey) === String(rowKey)) return node;
    if (node.children?.length) {
      const found = findOrgNodeByKey(node.children, rowKey);
      if (found) return found;
    }
  }
  return null;
}

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 机构表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 生成默认机构表单：parentKey 为上级机构树选择值（0 表示根机构），parentId 为提交后端的数字父机构 ID，
// status 默认启用，tenantId 在打开表单时按根机构/父机构规则填充
const emptyForm = () => ({
  parentKey: 0,
  parentId: 0,
  tenantId: undefined,
  name: '',
  code: '',
  sort: 0,
  leader: '',
  phone: '',
  email: '',
  status: 1,
  remark: '',
});
// 机构新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 校验规则：机构名称必填；机构编码必填且仅允许 2-64 位字母、数字、下划线、冒号或短横线；所属租户必填
const rules = {
  name: [{ required: true, message: '请输入机构名称' }],
  code: [
    { required: true, message: '请输入机构编码' },
    { pattern: /^[a-zA-Z0-9_:-]{2,64}$/, message: '2-64 位字母、数字、下划线、冒号或短横线' },
  ],
  tenantId: [{ required: true, message: '请选择所属租户', trigger: 'change' }],
};

// 加载租户下拉选项：仅超级管理员加载启用租户供新增根机构时选择所属租户，普通管理员使用当前租户只读展示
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

// 上级机构变化时同步父机构数字 ID 与所属租户：选择非根父机构则继承父机构 TenantId 不可修改；
// 新增时切回根机构则清空由超级管理员选择或普通管理员默认当前租户
function handleParentChange(value) {
  if (value) {
    const parentNode = findOrgNodeByKey(rows.value, value);
    if (parentNode) {
      form.parentId = parentNode.id;
      form.tenantId = parentNode.tenantId;
    }
    return;
  }
  form.parentId = 0;
  if (modal.mode === 'create') {
    form.tenantId = userStore.isSuperAdmin ? undefined : currentViewTenantId();
  }
}

// 加载机构树：超级管理员传 allTenants=true 合并展示全部租户机构（不同租户用 tenantName 区分、rowKey 使用 tenantId:id 防主键冲突）；
// 普通用户只返回自己所属租户且受数据范围过滤的机构；更新表格数据后自动展开所有节点，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getOrgTree(undefined, true);
    rows.value = data || [];
    // 每次重新加载后展开全部节点，方便一次查看组织架构
    expandedKeys.value = collectAllKeys(rows.value);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 打开新增机构弹窗：行内新增子机构时挂到该机构下并继承其租户；新增根机构时超级管理员必须手动选择租户，普通管理员默认当前租户
function openCreate(parent) {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  if (parent) {
    form.parentKey = parent.rowKey;
    form.parentId = parent.id;
    form.tenantId = parent.tenantId;
  } else {
    form.parentKey = 0;
    form.parentId = 0;
    form.tenantId = userStore.isSuperAdmin ? undefined : currentViewTenantId();
  }
  modal.open = true;
}

// 将机构行数据回填到表单并切换编辑模式，空字段归一为默认值；所属租户回填原值且只读不可修改
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    parentKey: record.parentId ? `${record.tenantId}:${record.parentId}` : 0,
    parentId: record.parentId ?? 0,
    tenantId: record.tenantId,
    name: record.name || '',
    code: record.code || '',
    sort: record.sort ?? 0,
    leader: record.leader || '',
    phone: record.phone || '',
    email: record.email || '',
    status: record.status ?? 1,
    remark: record.remark || '',
  });
  modal.open = true;
}

// 保存机构：校验通过后按创建/编辑模式提交，成功后关闭弹窗并刷新机构树；
// 超级管理员跨租户维护机构时通过 X-Tenant-Id 请求头路由到目标租户（独立库租户也可正常创建/编辑）
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }

  modal.saving = true;
  // 组装提交数据：必填文本 trim，选填联系信息为空时传 null，parentId 为数字父机构 ID，tenantId 为所属租户绑定值
  const payload = {
    parentId: form.parentId ?? 0,
    tenantId: form.tenantId,
    name: form.name.trim(),
    code: form.code.trim(),
    sort: form.sort || 0,
    leader: form.leader?.trim() || null,
    phone: form.phone?.trim() || null,
    email: form.email?.trim() || null,
    status: form.status,
    remark: form.remark?.trim() || null,
  };
  try {
    // 按弹窗模式调用创建或更新接口，成功后关闭弹窗并刷新树；
    // 超级管理员新增根机构/子机构或编辑其他租户机构时，都按表单所属租户覆盖 X-Tenant-Id，避免操作落到当前顶栏租户上
    const targetTenantId = userStore.isSuperAdmin ? form.tenantId : undefined;
    if (modal.mode === 'create') {
      await createOrg(payload, targetTenantId);
      message.success('新增成功');
    } else {
      await updateOrg(modal.editingId, payload, targetTenantId);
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

/**
 * 组装机构行操作配置：新增子机构、编辑与删除动作统一交给 TableActions 渲染，
 * 权限判断、危险样式以及删除二次确认的提示内容与原模板完全一致。
 * @param {object} record 当前机构行数据（树节点）
 * @returns {Array<object>} TableActions 动作配置数组
 */
function getOrgActions(record) {
  return [
    {
      key: 'add-child',
      label: '新增子机构',
      permission: 'system:org:create',
      onClick: () => openCreate(record),
    },
    {
      key: 'edit',
      label: t('common.edit'),
      permission: 'system:org:update',
      onClick: () => openEdit(record),
    },
    {
      key: 'delete',
      label: t('common.delete'),
      permission: 'system:org:delete',
      danger: true,
      confirm: {
        title: `确认删除机构「${record.name}」？`,
        content: '存在下级机构或用户时不能删除。',
        okText: '删除',
        cancelText: '取消',
        okType: 'danger',
      },
      onClick: () => handleDelete(record),
    },
  ];
}

/**
 * 删除机构：由 TableActions 二次确认后调用，成功后提示并刷新机构树；失败抛出异常保持确认框打开。
 * @param {object} record 当前机构行数据（树节点）
 */
async function handleDelete(record) {
  try {
    // 超级管理员可删除任意租户的机构，通过该机构所属租户覆盖 X-Tenant-Id 路由到目标租户数据库
    await deleteOrg(record.id, userStore.isSuperAdmin ? record.tenantId : undefined);
    message.success('删除成功');
    loadData();
  } catch {
    throw new Error('删除失败');
  }
}

// 页面挂载后并行加载租户选项（仅超管）与机构树
onMounted(async () => {
  await Promise.all([loadTenants(), loadData()]);
});
</script>
