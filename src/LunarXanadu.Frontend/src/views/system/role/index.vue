<!--
  页面说明：系统管理 - 角色管理与菜单授权页（src/LunarXanadu.Frontend/src/views/system/role/index.vue）
  对应后端：system API 的 /system/roles 系列接口（分页列表、详情、创建、更新、删除）与 /system/roles/{id}/menus 菜单授权接口
  核心流程：分页维护角色编码/名称/所属机构/排序/状态/数据范围，新增与编辑时角色必须绑定当前租户有效机构；数据范围为“自定义”时通过机构树多选可见机构；
           分配菜单权限时并行加载菜单树与角色详情，仅回填已授权叶子节点，提交时合并全选/半选并补齐祖先菜单；
           super_admin 超级管理员角色禁止删除且编辑时锁定角色编码。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按角色编码/名称关键字与状态筛选；新增按钮位于表格工具栏左侧并受 system:role:create 权限控制 -->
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
            {{ t('common.search') }}
          </a-button>
          <a-button @click="handleReset">
            <template #icon><ReloadOutlined /></template>
            {{ t('common.reset') }}
          </a-button>
        </div>
      </div>

      <!-- 角色分页表格：展示角色绑定的所属机构名称，数据范围翻译为中文展示，super_admin 禁用删除，操作列含编辑/分配菜单/删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1250 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <!-- 新增按钮使用 AuthButton 统一校验 system:role:create 权限并透传图标插槽 -->
          <auth-button permission="system:role:create" type="primary" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增角色
          </auth-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'name'">
            {{ record.name }}
            <a-tag v-if="isCrossTenantGlobalRole(record)" color="blue">全局</a-tag>
          </template>
          <template v-else-if="column.key === 'dataScope'">
            {{ dataScopeLabels[record.dataScope] || '-' }}
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <!-- 跨租户的全局超级管理员角色仅展示只读标签；普通行操作按钮统一由 TableActions 按动作配置渲染 -->
            <div v-if="isCrossTenantGlobalRole(record)" class="table-actions">
              <a-tag color="blue">全局超级管理员角色</a-tag>
            </div>
            <table-actions v-else :actions="getRoleActions(record)" />
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 角色编辑弹窗：宽度加宽至 1160px 并使用响应式栅格（宽屏 4 列/中屏 3 列），维护角色编码/名称/所属机构/排序/状态/数据范围；所属机构必选用于绑定角色归属，选择“自定义”数据范围时展示机构树多选，super_admin 编辑时禁用编码 -->
    <form-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增角色' : '编辑角色'"
      :loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="formRules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="角色编码" name="code">
              <a-input
                v-model:value="form.code"
                :disabled="codeRuleConfig.configured || (modal.mode === 'edit' && modal.isSuperAdminRole)"
                :placeholder="
                  codeRuleConfig.configured
                    ? modal.mode === 'edit'
                      ? '已配置编码规则，编辑时编码不可修改'
                      : '保存时按编码规则自动生成'
                    : '例如 operator'
                "
                data-testid="role-code-input"
              />
              <!-- 已配置编码规则时展示规则说明，帮助用户理解编码由规则生成且编辑时保持不变 -->
              <div v-if="codeRuleConfig.configured" class="code-rule-tip" data-testid="role-code-rule-tip">
                编码规则：<code>{{ codeRuleConfig.rule }}</code>；新增角色保存时自动生成，编辑角色时不可修改。
              </div>
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="角色名称" name="name">
              <a-input v-model:value="form.name" placeholder="请输入角色名称" />
            </a-form-item>
          </a-col>
          <!-- 所属机构：角色必须绑定当前租户内未删除机构，下拉树复用页面加载的当前租户机构树 -->
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="所属机构" name="orgId">
              <a-tree-select
                v-model:value="form.orgId"
                :tree-data="orgTreeSelect"
                placeholder="请选择所属机构"
                tree-default-expand-all
                allow-clear
                data-testid="role-org-select"
              />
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
            <a-form-item label="数据范围" name="dataScope">
              <a-select v-model:value="form.dataScope" :options="dataScopeOptions" />
            </a-form-item>
          </a-col>
          <a-col v-if="form.dataScope === 5" :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="自定义机构" name="dataScopeOrgIds">
              <a-tree-select
                v-model:value="form.dataScopeOrgIds"
                :tree-data="orgTreeSelect"
                multiple
                placeholder="请选择可查看数据的机构"
                tree-default-expand-all
                allow-clear
              />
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

    <!-- 分配菜单权限弹窗：以可勾选菜单树展示角色已有权限，支持父子联动勾选 -->
    <a-modal
      v-model:open="assignModal.open"
      :title="`分配菜单权限 - ${assignModal.roleName}`"
      :confirm-loading="assignModal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleAssignSave"
      wrap-class-name="lx-form-modal"
    >
      <!-- 菜单树加载遮罩：菜单树与角色详情并行请求期间阻止操作 -->
      <a-spin :spinning="assignModal.loading">
        <!-- 提示角色可选菜单仅限当前租户套餐已授权范围，与后端保存校验保持一致 -->
        <div class="api-scope-tip" style="margin-bottom: 10px">
          仅展示当前租户套餐允许的菜单，套餐范围外的菜单不可分配。
        </div>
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

    <!-- 接口级数据范围配置弹窗：按接口覆盖角色默认数据范围，未覆盖的接口继承角色基础范围 -->
    <a-modal
      v-model:open="apiScopeModal.open"
      :title="`接口数据范围 - ${apiScopeModal.roleName}`"
      :width="1160"
      centered
      :confirm-loading="apiScopeModal.saving"
      destroy-on-close
      @ok="handleApiScopeSave"
      wrap-class-name="lx-form-modal"
    >
      <div class="api-scope-tip">
        可为指定业务接口单独覆盖数据范围；选择“继承角色数据范围”表示沿用角色基础数据范围。
        多角色用户合并权限时按各角色覆盖后的范围取并集。
      </div>
      <a-spin :spinning="apiScopeModal.loading">
        <div v-for="scope in apiScopeModal.items" :key="scope.apiCode" class="api-scope-row">
          <div class="api-scope-info">
            <div class="api-scope-name">{{ scope.apiName }}</div>
            <div class="api-scope-code">{{ scope.apiCode }}</div>
          </div>
          <div class="api-scope-controls">
            <a-select
              v-model:value="scope.dataScope"
              :options="apiScopeOptions"
              style="width: 190px"
              :data-testid="`api-scope-select-${scope.apiCode}`"
              @change="() => handleApiScopeChange(scope)"
            />
            <a-tree-select
              v-if="scope.dataScope === 5"
              v-model:value="scope.orgIds"
              :tree-data="orgTreeSelect"
              multiple
              show-search
              tree-default-expand-all
              allow-clear
              placeholder="选择可见机构"
              style="width: 300px"
            />
          </div>
        </div>
      </a-spin>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：角色维护、数据范围机构树与菜单权限树授权 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  assignRoleMenus,
  createRole,
  deleteRole,
  getMenuCodeRuleConfig,
  getOrgTree,
  getRole,
  getRoleAssignableMenus,
  getRoleApiScopes,
  getRoles,
  saveRoleApiScopes,
  updateRole,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { TENANT_ID_KEY } from '../../../api/http';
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
// 当前生效租户编号：超级管理员切换租户后写入 localStorage，缺省为平台默认租户 1；用于识别跨租户的全局超级管理员角色
const effectiveTenantId = Number(localStorage.getItem(TENANT_ID_KEY)) || 1;
// 判断角色是否为跨租户的全局超级管理员角色：超级管理员角色在每个租户可见，但跨租户时仅允许查看不允许编辑或删除
function isCrossTenantGlobalRole(record) {
  return record?.code === 'super_admin' && Number(record.tenantId) !== effectiveTenantId;
}

// 角色列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页角色列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 完整机构树数据，用于“自定义数据范围”时的机构树选择
const orgTree = ref([]);
// 列表筛选条件：keyword 模糊匹配角色编码/名称，status 为启用状态（undefined 表示不限）
const query = reactive({ keyword: '', status: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 角色状态下拉选项：1=启用、0=禁用
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });
// 数据范围选项：1 全部数据、2 本机构及下级、3 本机构、4 仅本人、5 自定义机构；dataScopeLabels 供表格回显
// 选项由公共字典 data_scope 动态加载，数组内容为接口失败时的兜底选项
const dataScopeOptions = useDictOptions('data_scope', [
  { value: 1, label: '全部数据' },
  { value: 2, label: '本机构及下级' },
  { value: 3, label: '本机构' },
  { value: 4, label: '仅本人' },
  { value: 5, label: '自定义' },
], { valueType: 'number' });
const dataScopeLabels = computed(() => Object.fromEntries(dataScopeOptions.map((item) => [item.value, item.label])));
// 接口数据范围下拉选项：0 表示继承角色基础范围，其余值复用角色数据范围枚举
const apiScopeOptions = [
  { value: 0, label: '继承角色数据范围' },
  ...dataScopeOptions.map((item) => ({ value: item.value, label: item.label })),
];
// 接口数据范围配置弹窗状态：保存角色 ID/名称、接口配置列表与加载保存标记
const apiScopeModal = reactive({ open: false, loading: false, saving: false, roleId: null, roleName: '', items: [] });

// 递归将机构树转换为 TreeSelect 数据：名称映射为 title、ID 映射为 value，并保留 children 层级
function mapOrgNodes(nodes) {
  return (nodes || []).map((node) => ({
    title: node.name,
    value: node.id,
    ...(node.children?.length ? { children: mapOrgNodes(node.children) } : {}),
  }));
}
// 自定义数据范围使用的机构选择树：基于已加载的 orgTree 计算得到
const orgTreeSelect = computed(() => mapOrgNodes(orgTree.value));

// 表格列定义：角色编码、名称、所属机构、排序、数据范围、状态、备注、创建时间与操作列
const columns = [
  { title: '角色编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '角色名称', dataIndex: 'name', key: 'name', width: 150 },
  { title: '所属机构', dataIndex: 'orgName', key: 'orgName', width: 150 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 80 },
  { title: '数据范围', dataIndex: 'dataScope', key: 'dataScope', width: 140 },
  { title: t('common.status'), dataIndex: 'status', key: 'status', width: 90 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: t('common.actions'), key: 'actions', width: 260, fixed: 'right' },
];

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID、isSuperAdminRole 标记超级管理员角色
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null, isSuperAdminRole: false });
// 角色表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 生成默认角色表单：所属机构未选择，默认启用、数据范围为全部数据(1)，自定义机构 ID 数组为空
const emptyForm = () => ({ code: '', name: '', orgId: undefined, sort: 0, status: 1, dataScope: 1, dataScopeOrgIds: [], remark: '' });
// 角色新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 角色编码自动生成配置：configured 为 true 表示 sys_role.code 已配置菜单编码规则，rule 保存规则模板用于界面提示
const codeRuleConfig = reactive({
  loaded: false,
  loading: false,
  configured: false,
  rule: '',
});
// 表单校验规则：已配置编码规则时角色编码由后端生成无需前端校验；未配置时要求必填并匹配 2-64 位编码格式；
// 角色名称与所属机构均为必填，确保每个角色都绑定到具体机构
const formRules = computed(() => ({
  code: codeRuleConfig.configured
    ? []
    : [
        { required: true, message: '请输入角色编码' },
        { pattern: /^[a-zA-Z0-9_:-]{2,64}$/, message: '2-64 位字母、数字、下划线、冒号或短横线' },
      ],
  name: [{ required: true, message: '请输入角色名称' }],
  orgId: [{ required: true, message: '请选择所属机构', trigger: 'change' }],
}));

// 分配菜单弹窗状态：open 显隐、loading 菜单树加载遮罩、saving 保存中标记、roleId/roleName 记录目标角色
const assignModal = reactive({ open: false, loading: false, saving: false, roleId: null, roleName: '' });
// 后端返回的完整菜单树原始数据（包含全部目录/菜单/按钮节点）
const menuTree = ref([]);
// 菜单树当前勾选的节点 key 集合，初始只回填角色已有权限中的叶子节点
const checkedKeys = ref([]);
// 菜单树当前半选的父节点 key 集合（子节点部分勾选时由 a-tree 计算）
const halfCheckedKeys = ref([]);

// 递归把菜单树转换为 a-tree 所需结构：key=节点 ID、title=节点名称、children 递归子节点
function mapMenuNodes(nodes) {
  return (nodes || []).map((node) => ({
    key: node.id,
    title: node.name,
    children: node.children?.length ? mapMenuNodes(node.children) : undefined,
  }));
}
// 分配权限弹窗使用的菜单树数据：由 menuTree 递归转换得到的计算属性
const menuTreeData = computed(() => mapMenuNodes(menuTree.value));

// 仅从角色已授权 menuIds 中筛选出叶子节点 key：父节点由 a-tree 根据子节点自动推导勾选状态，避免父级全选误授权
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

// 递归构建“子菜单 ID -> 父菜单 ID”映射表，用于提交授权时向上追溯全部祖先节点
function buildParentMap(nodes, map = new Map()) {
  for (const node of nodes || []) {
    for (const child of node.children || []) {
      map.set(child.id, node.id);
      buildParentMap([child], map);
    }
  }
  return map;
}

// 将勾选/半选节点集合向上补齐所有祖先节点：后端要求保存完整菜单链路，防止仅提交叶子导致父菜单权限缺失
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

// 加载完整机构树，供角色“自定义数据范围”的机构下拉选择使用
async function loadOrgs() {
  try {
    orgTree.value = (await getOrgTree()) || [];
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 分页加载角色列表：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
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

// 表格分页变化时同步页码与每页条数并重新加载
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按当前条件重新加载角色列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字和状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 加载角色编码自动生成配置：仅首次或尚未加载成功时请求后端，失败时按未配置编码规则处理，不影响角色列表
async function loadCodeRuleConfig() {
  if (codeRuleConfig.loaded || codeRuleConfig.loading) return;
  codeRuleConfig.loading = true;
  try {
    const config = await getMenuCodeRuleConfig('sys_role', 'code');
    codeRuleConfig.configured = !!config?.configured;
    codeRuleConfig.rule = config?.rule || '';
    codeRuleConfig.loaded = true;
  } catch {
    // 错误提示由拦截器处理，配置读取失败时退回手动输入角色编码
  } finally {
    codeRuleConfig.loading = false;
  }
}

// 以默认空白表单打开新增角色弹窗，并清除超级管理员标记与编辑目标 ID
async function openCreate() {
  await loadCodeRuleConfig();
  modal.mode = 'create';
  modal.editingId = null;
  modal.isSuperAdminRole = false;
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 打开编辑角色弹窗：优先请求角色详情回填完整字段，失败时退回列表行数据，并识别 super_admin 以锁定编码
async function openEdit(record) {
  await loadCodeRuleConfig();
  let detail = record;
  try {
    // 先按 ID 获取角色详情，确保拿到 dataScopeOrgIds 等列表未返回字段；失败时静默退回列表行数据
    detail = await getRole(record.id);
  } catch {
    // 获取详情失败时使用列表数据。
  }
  modal.mode = 'edit';
  modal.editingId = detail.id;
  // 标记超级管理员角色：编辑时禁止修改角色编码，列表中也禁止删除
  modal.isSuperAdminRole = detail.code === 'super_admin';
  Object.assign(form, {
    code: detail.code,
    name: detail.name,
    orgId: detail.orgId ?? undefined,
    sort: detail.sort,
    status: detail.status,
    dataScope: detail.dataScope,
    dataScopeOrgIds: [...(detail.dataScopeOrgIds || [])],
    remark: detail.remark || '',
  });
  modal.open = true;
}

// 保存角色：校验通过后按创建/编辑模式提交，成功后关闭弹窗并刷新角色列表
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }

  modal.saving = true;
  // 组装提交数据：编码规则启用时新增传空编码由后端生成、编辑保持原编码；未启用时提交手动输入编码
  const payload = {
    code: codeRuleConfig.configured ? (modal.mode === 'edit' ? form.code.trim() : '') : form.code.trim(),
    name: form.name.trim(),
    orgId: form.orgId ?? null,
    sort: form.sort || 0,
    status: form.status,
    dataScope: form.dataScope,
    dataScopeOrgIds: form.dataScope === 5 ? form.dataScopeOrgIds || [] : [],
    remark: form.remark?.trim() || null,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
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

/**
 * 组装角色行操作配置：编辑、分配菜单、接口权限与删除动作统一交给 TableActions 渲染，
 * 权限判断、危险按钮样式、super_admin 禁用删除与二次确认文案均在配置中声明，便于与旧模板逐项对照。
 * @param {object} record 当前角色行数据
 * @returns {Array<object>} TableActions 动作配置数组
 */
function getRoleActions(record) {
  return [
    {
      key: 'edit',
      label: t('common.edit'),
      permission: 'system:role:update',
      onClick: () => openEdit(record),
    },
    {
      key: 'assign',
      label: '分配菜单',
      permission: 'system:role:assign-menu',
      onClick: () => openAssign(record),
    },
    {
      key: 'api-scope',
      label: '接口权限',
      permission: 'system:role:update',
      testId: 'role-api-scope',
      onClick: () => openApiScopes(record),
    },
    {
      key: 'delete',
      label: t('common.delete'),
      permission: 'system:role:delete',
      danger: true,
      disabled: record.code === 'super_admin',
      confirm: {
        title: `确认删除角色「${record.name}」？`,
        content: '已分配给用户的角色不能删除。',
        okText: '删除',
        cancelText: '取消',
        okType: 'danger',
      },
      onClick: () => handleDelete(record),
    },
  ];
}

/**
 * 删除角色：由 TableActions 二次确认后调用，成功后提示并刷新角色列表；失败抛出异常保持确认框打开。
 * @param {object} record 当前角色行数据
 */
async function handleDelete(record) {
  try {
    await deleteRole(record.id);
    message.success('删除成功');
    loadData();
  } catch {
    throw new Error('删除失败');
  }
}

// 打开分配菜单权限弹窗：并行加载当前租户套餐允许的菜单树与角色详情，计算角色已授权的叶子勾选节点
async function openAssign(record) {
  assignModal.roleId = record.id;
  assignModal.roleName = record.name;
  assignModal.open = true;
  assignModal.loading = true;
  try {
    // 并行请求当前租户套餐范围内的可选菜单树与角色详情，缩短等待时间并拿到角色已有 menuIds
    const [tree, detail] = await Promise.all([getRoleAssignableMenus(), getRole(record.id)]);
    menuTree.value = tree || [];
    const allowed = new Set(detail.menuIds || []);
    // 仅勾选角色已授权的叶子节点；父节点由 a-tree 自动呈现为全选或半选
    checkedKeys.value = collectLeafKeys(menuTree.value, allowed);
    halfCheckedKeys.value = [];
  } catch {
    assignModal.open = false;
  } finally {
    assignModal.loading = false;
  }
}

// 菜单树勾选变化时同步全选节点与半选父节点，供提交时合并完整菜单 ID
function handleMenuCheck(keys, info) {
  checkedKeys.value = keys;
  halfCheckedKeys.value = info.halfCheckedKeys || [];
}

// 保存菜单授权：合并全选与半选节点并向上补全祖先菜单后提交后端，成功后关闭弹窗
async function handleAssignSave() {
  assignModal.saving = true;
  try {
    // 合并全选与半选节点并递归补全祖先，形成完整菜单 ID 集合提交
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

// 页面挂载后加载角色编码规则配置与机构树（角色自定义数据范围依赖），再加载角色列表
// 打开角色接口数据范围配置弹窗：拉取受支持接口目录与当前覆盖值，null 显示为 0 表示继承
async function openApiScopes(record) {
  apiScopeModal.roleId = record.id;
  apiScopeModal.roleName = record.name;
  apiScopeModal.open = true;
  apiScopeModal.loading = true;
  apiScopeModal.items = [];
  try {
    const list = (await getRoleApiScopes(record.id)) || [];
    apiScopeModal.items = list.map((item) => ({
      apiCode: item.apiCode,
      apiName: item.apiName,
      dataScope: item.dataScope === null || item.dataScope === undefined ? 0 : item.dataScope,
      orgIds: item.orgIds || [],
    }));
  } catch {
    apiScopeModal.open = false;
  } finally {
    apiScopeModal.loading = false;
  }
}

// 接口数据范围切换时，非自定义范围清空已选机构集合
function handleApiScopeChange(scope) {
  if (scope.dataScope !== 5) {
    scope.orgIds = [];
  }
}

// 保存接口数据范围配置：仅提交非继承项（dataScope > 0），自定义机构范围提交机构集合
async function handleApiScopeSave() {
  const scopes = apiScopeModal.items
    .filter((item) => item.dataScope > 0)
    .map((item) => ({
      apiCode: item.apiCode,
      dataScope: item.dataScope,
      orgIds: item.dataScope === 5 ? item.orgIds : [],
    }));
  apiScopeModal.saving = true;
  try {
    await saveRoleApiScopes(apiScopeModal.roleId, { scopes });
    message.success('保存成功');
    apiScopeModal.open = false;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    apiScopeModal.saving = false;
  }
}

// 页面挂载后加载角色编码规则、组织机构树与角色列表
onMounted(async () => {
  await loadCodeRuleConfig();
  await loadOrgs();
  await loadData();
});
</script>

<style scoped>
/* 角色编码规则提示：禁用编码输入框时在下方说明规则内容与新增/编辑行为，避免用户疑惑为何不能输入 */
.code-rule-tip {
  margin-top: 6px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 12px;
  line-height: 1.5;
}
.api-scope-tip {
  margin-bottom: 12px;
  font-size: 12px;
  line-height: 1.6;
  color: var(--lx-text-secondary);
}
.api-scope-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  padding: 10px 12px;
  margin-bottom: 8px;
  border: 1px solid var(--lx-border-secondary, rgba(128, 128, 128, 0.18));
  border-radius: 6px;
}
.api-scope-name {
  color: var(--lx-text);
}
.api-scope-code {
  margin-top: 2px;
  font-size: 12px;
  color: var(--lx-text-secondary);
}
.api-scope-controls {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
  justify-content: flex-end;
}
.code-rule-tip code {
  padding: 0 4px;
  border-radius: 3px;
  background: rgba(22, 119, 255, 0.08);
  color: #1677ff;
}
</style>
