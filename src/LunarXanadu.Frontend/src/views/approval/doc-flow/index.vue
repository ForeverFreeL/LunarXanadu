<!--
  租户单据流程配置页（approval/doc-flow/index.vue）
  业务定位：按租户维度配置“单据 → 审批流程”的启用映射与发起条件，区分不同租户的流程走向：
  超级管理员可为任意租户配置，普通租户管理员只能配置本租户；同一租户、同一单据只允许一条启用配置。
  核心交互：分页查询配置、新增/编辑弹窗选择租户、单据类型与具体表单/单据标识、审批流程、启用状态、字段来源菜单与发起条件；
  发起条件字段只能从所选菜单绑定的数据表/视图真实列中选择，支持多条件组合；保存前校验必填项与唯一启用冲突。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询栏：按租户（超级管理员）、单据类型、启用状态与关键字筛选 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-select
            v-if="canSelectTenant"
            v-model:value="query.tenantId"
            placeholder="全部租户"
            allow-clear
            style="width: 160px"
            :options="tenantFilterOptions"
            data-testid="docflow-query-tenant"
            @change="handleSearch"
          />
          <a-select
            v-model:value="query.docType"
            placeholder="单据类型"
            allow-clear
            style="width: 140px"
            :options="docTypeOptions"
            data-testid="docflow-query-doctype"
          />
          <a-select
            v-model:value="query.enabled"
            placeholder="启用状态"
            allow-clear
            style="width: 120px"
            :options="enabledOptions"
          />
          <a-input
            v-model:value="query.keyword"
            placeholder="单据名称 / 流程 / 备注"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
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

      <!-- 单据流程配置列表：展示租户、单据、流程、发起条件与启用状态 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1200 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('approval:docflow:create')" type="primary" data-testid="docflow-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增配置
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'enabled'">
            <a-tag :color="record.enabled === 1 ? 'green' : 'default'">{{ record.enabled === 1 ? '启用走流程' : '停用不走流程' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'condition'">
            <span class="condition-text">{{ record.conditionText }}</span>
          </template>
          <template v-else-if="column.key === 'updateTime'">{{ formatTime(record.updateTime || record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('approval:docflow:update')" type="link" size="small" @click="openEdit(record)">{{ t('common.edit') }}</a-button>
              <a-button v-if="can('approval:docflow:delete')" type="link" size="small" danger @click="handleDelete(record)">{{ t('common.delete') }}</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 新增/编辑配置弹窗：结构化表单，条件字段从菜单绑定表/视图字段选择 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增单据流程配置' : '编辑单据流程配置'"
      :confirm-loading="modal.saving"
      width="860px"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="租户" required>
              <a-select
                v-model:value="form.tenantId"
                :disabled="!canSelectTenant"
                placeholder="请选择租户"
                :options="tenantFilterOptions"
                data-testid="docflow-tenant"
                @change="handleTenantChange"
              />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="单据类型" required>
              <a-select
                v-model:value="form.docType"
                placeholder="请选择单据类型"
                :options="docTypeOptions"
                data-testid="docflow-doctype"
                @change="handleDocTypeChange"
              />
            </a-form-item>
          </a-col>
          <a-col v-if="form.docType === 'form_data'" :span="12">
            <a-form-item label="具体在线表单" required>
              <a-select
                v-model:value="form.formId"
                show-search
                option-filter-prop="label"
                placeholder="请选择表单"
                :options="formSelectOptions"
                data-testid="docflow-form"
              />
            </a-form-item>
          </a-col>
          <a-col v-else-if="form.docType === 'sys_menu'" :span="12">
            <a-form-item label="具体系统菜单" required>
              <a-select
                v-model:value="form.docMenuId"
                show-search
                option-filter-prop="label"
                placeholder="请选择菜单管理中的菜单"
                :options="docMenuSelectOptions"
                data-testid="docflow-menu-doc"
                @change="handleDocMenuChange"
              />
            </a-form-item>
          </a-col>
          <a-col v-else :span="12">
            <a-form-item label="单据标识">
              <a-input
                v-model:value="form.docKey"
                :maxlength="128"
                placeholder="* 表示该类型全部单据，也可填具体单据编号"
                data-testid="docflow-dockey"
              />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="单据显示名称">
              <a-input v-model:value="form.docName" :maxlength="128" placeholder="不填则自动使用表单或单据类型名称" data-testid="docflow-docname" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="审批流程" required>
              <a-select
                v-model:value="form.flowId"
                show-search
                option-filter-prop="label"
                placeholder="请选择审批流程"
                :options="flowSelectOptions"
                data-testid="docflow-flow"
              />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="启用状态" required>
              <a-radio-group v-model:value="form.enabled" option-type="button" :options="enabledOptions" data-testid="docflow-enabled" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="字段来源菜单">
              <a-select
                v-model:value="form.menuId"
                allow-clear
                show-search
                option-filter-prop="label"
                placeholder="配置发起条件时必选：用于读取字段来源表/视图"
                :options="menuOptions"
                data-testid="docflow-menu"
                @change="handleMenuChange"
              />
            </a-form-item>
          </a-col>
          <a-col v-if="form.menuId" :span="24">
            <a-form-item label="发起条件（可选，全部满足才走审批；字段来自菜单绑定表/视图）">
              <div class="condition-list" data-testid="docflow-conditions">
                <div v-if="!conditionRows.length" class="condition-empty">未配置条件：该单据提交时按启用状态直接走审批</div>
                <div v-for="(row, index) in conditionRows" :key="index" class="condition-row" :data-testid="`docflow-condition-row-${index}`">
                  <a-select
                    v-model:value="row.fieldKey"
                    show-search
                    placeholder="选择表/视图字段"
                    :options="fieldSelectOptions"
                    :data-testid="`docflow-condition-field-${index}`"
                  />
                  <a-select
                    v-model:value="row.operator"
                    placeholder="运算符"
                    :options="operatorOptions"
                    :data-testid="`docflow-condition-operator-${index}`"
                    @change="handleConditionOperatorChange(row)"
                  />
                  <a-select
                    v-if="row.operator === 'in'"
                    v-model:value="row.value"
                    mode="tags"
                    placeholder="输入多个值后回车"
                    :data-testid="`docflow-condition-value-${index}`"
                  />
                  <a-input
                    v-else
                    v-model:value="row.value"
                    placeholder="比较值"
                    :data-testid="`docflow-condition-value-${index}`"
                  />
                  <a-button type="link" size="small" danger @click="removeConditionRow(index)">{{ t('common.delete') }}</a-button>
                </div>
                <a-button type="dashed" size="small" :disabled="!form.menuId" data-testid="docflow-add-condition" @click="addConditionRow">
                  <template #icon><PlusOutlined /></template>
                  添加条件
                </a-button>
              </div>
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注">
              <a-textarea v-model:value="form.remark" :rows="2" :maxlength="500" placeholder="可选说明" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createDocApprovalFlow,
  deleteDocApprovalFlow,
  getDocApprovalFlowOptions,
  getDocApprovalFlows,
  getDocApprovalMenuFields,
  updateDocApprovalFlow,
} from '../../../api/approval';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 用户 store：用于校验新增/编辑/删除配置按钮的权限码。
const userStore = useUserStore();
// 权限判断辅助函数：传入权限码返回当前用户是否具备该操作权限。
const can = (code) => userStore.hasPermission(code);

// 启用状态选项：1 启用走流程、0 停用不走流程。
const enabledOptions = [
  { value: 1, label: '启用走流程' },
  { value: 0, label: '停用不走流程' },
];
// 条件运算符选项：与后端 ApprovalConditionEvaluator 白名单保持一致。
const operatorOptions = [
  { value: 'eq', label: '等于' },
  { value: 'ne', label: '不等于' },
  { value: 'gt', label: '大于' },
  { value: 'gte', label: '大于等于' },
  { value: 'lt', label: '小于' },
  { value: 'lte', label: '小于等于' },
  { value: 'contains', label: '包含' },
  { value: 'in', label: '属于' },
];

// 列表加载标记、配置行数据与分页状态。
const loading = ref(false);
const rows = ref([]);
const query = reactive({ tenantId: undefined, docType: undefined, enabled: undefined, keyword: '' });
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 页面选项：租户、单据类型、表单、流程、菜单（用于列表筛选与弹窗下拉）。
const options = reactive({
  canSelectTenant: false,
  currentTenantId: 1,
  tenants: [],
  docTypes: [],
  forms: [],
  flows: [],
  menus: [],
});
const canSelectTenant = computed(() => !!options.canSelectTenant);
const tenantFilterOptions = computed(() => (options.tenants || []).map((item) => ({ value: item.id, label: `${item.name}（${item.code || item.id}）` })));
const docTypeOptions = computed(() => (options.docTypes || []).map((item) => ({ value: item.bizType, label: item.label })));
const formSelectOptions = computed(() => (options.forms || []).map((item) => ({ value: item.id, label: `${item.name}（${item.code}）${item.status === 1 ? '' : ' [停用]'}` })));
const docMenuSelectOptions = computed(() => (options.docMenus || []).map((item) => ({ value: item.id, label: `${item.name}${item.path ? `（${item.path}）` : ''}` })));
const flowSelectOptions = computed(() => (options.flows || []).map((item) => ({ value: item.id, label: `${item.name}（${item.code}）${item.status === 1 ? '' : ' [停用]'}` })));
const menuOptions = computed(() => (options.menus || []).map((item) => ({
  value: item.id,
  label: `${item.name}（${item.dataSourceName || '数据绑定'}）`,
})));
// 字段目录：所选菜单绑定表/视图的真实列，扁平化为条件字段下拉选项。
const fieldBindings = ref([]);
const fieldSelectOptions = computed(() => {
  const result = [];
  for (const binding of fieldBindings.value) {
    for (const column of binding.columns || []) {
      result.push({
        value: `${binding.key}::${column.name}`,
        label: `${binding.name}.${column.name}${column.dataType ? `（${column.dataType}）` : ''}`,
      });
    }
  }
  return result;
});

// 流程列表列定义：租户、单据类型、单据名称、审批流程、发起条件、启用状态、更新时间与操作列。
const columns = [
  { title: '租户', dataIndex: 'tenantName', key: 'tenantName', width: 130 },
  { title: '单据类型', dataIndex: 'docTypeLabel', key: 'docTypeLabel', width: 110 },
  { title: '单据名称', dataIndex: 'docName', key: 'docName', width: 160, ellipsis: true },
  { title: '审批流程', dataIndex: 'flowName', key: 'flowName', width: 170, ellipsis: true },
  { title: '发起条件', key: 'condition', width: 220 },
  { title: '启用状态', key: 'enabled', width: 130 },
  { title: '更新时间', key: 'updateTime', width: 160 },
  { title: t('common.actions'), key: 'actions', width: 120, fixed: 'right' },
];

// 弹窗状态：open、saving、mode（create/edit）、editingId。
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 配置表单：租户、单据类型/标识/名称、流程、启用状态、来源菜单、备注。
const form = reactive({
  tenantId: undefined,
  docType: undefined,
  formId: undefined,
  docMenuId: undefined,
  docKey: '*',
  docName: '',
  flowId: undefined,
  enabled: 1,
  menuId: undefined,
  remark: '',
});
// 发起条件编辑行：fieldKey 保存“来源标识::字段名”。
const conditionRows = ref([]);

// 加载页面选项：传入租户时按租户刷新在线表单与审批流程列表。
async function loadOptions(tenantId) {
  try {
    const data = await getDocApprovalFlowOptions(tenantId);
    Object.assign(options, data || {});
    if (!options.tenants?.length) {
      options.tenants = [{ id: options.currentTenantId || 1, name: `租户 ${options.currentTenantId || 1}`, code: '' }];
    }
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 分页加载单据流程配置列表。
async function loadData() {
  loading.value = true;
  try {
    const data = await getDocApprovalFlows({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      tenantId: canSelectTenant.value ? query.tenantId : undefined,
      docType: query.docType || undefined,
      enabled: query.enabled,
      keyword: query.keyword.trim() || undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}
// 查询：重置到第一页。
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 重置筛选条件并刷新。
function handleReset() {
  query.tenantId = undefined;
  query.docType = undefined;
  query.enabled = undefined;
  query.keyword = '';
  pagination.current = 1;
  loadData();
}
// 分页变化：同步页码与每页条数后重新加载。
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 加载指定菜单的绑定表/视图字段目录。
async function loadMenuFields(menuId) {
  fieldBindings.value = [];
  if (!menuId) return;
  try {
    const data = await getDocApprovalMenuFields(menuId);
    fieldBindings.value = data?.bindings || [];
  } catch {
    fieldBindings.value = [];
  }
}

// 打开新增弹窗：默认当前租户与启用状态，清空条件。
async function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  const defaultTenantId = options.currentTenantId || options.tenants?.[0]?.id;
  await loadOptions(canSelectTenant.value ? defaultTenantId : undefined);
  const docTypes = options.docTypes || [];
  Object.assign(form, {
    tenantId: defaultTenantId,
    docType: docTypes.some((item) => item.bizType === 'form_data') ? 'form_data' : (docTypes[0]?.bizType || 'form_data'),
    formId: undefined,
    docMenuId: undefined,
    docKey: '*',
    docName: '',
    flowId: undefined,
    enabled: 1,
    menuId: undefined,
    remark: '',
  });
  conditionRows.value = [];
  fieldBindings.value = [];
  modal.open = true;
}
// 打开编辑弹窗：回显配置并把条件来源/字段拆为“来源::字段”供下拉回显。
async function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  await loadOptions(canSelectTenant.value ? record.tenantId : undefined);
  Object.assign(form, {
    tenantId: record.tenantId,
    docType: record.docType,
    formId: record.docType === 'form_data' && /^\d+$/.test(String(record.docKey || '')) ? Number(record.docKey) : undefined,
    docMenuId: record.docType === 'sys_menu' && /^\d+$/.test(String(record.docKey || '')) ? Number(record.docKey) : undefined,
    docKey: record.docKey || '*',
    docName: record.docName || '',
    flowId: record.flowId,
    enabled: record.enabled,
    menuId: record.menuId || undefined,
    remark: record.remark || '',
  });
  let parsed = [];
  try {
    parsed = JSON.parse(record.conditionJson || '[]');
  } catch {
    parsed = [];
  }
  conditionRows.value = (Array.isArray(parsed) ? parsed : []).map((item) => ({
    fieldKey: `${item.source || 'master'}::${item.field}`,
    operator: item.operator || 'eq',
    value: item.operator === 'in' && Array.isArray(item.value) ? item.value.map(String) : toInputValue(item.value),
  }));
  fieldBindings.value = [];
  if (form.menuId) await loadMenuFields(form.menuId);
  modal.open = true;
}
// 条件比较值转输入框显示文本：数组逗号连接，其他字符串化。
function toInputValue(value) {
  if (value === null || value === undefined) return '';
  if (Array.isArray(value)) return value.map(String).join(',');
  if (typeof value === 'boolean') return value ? 'true' : 'false';
  return String(value);
}
// 超级管理员切换租户时刷新该租户的表单与流程选项，普通管理员租户固定不可切换。
async function handleTenantChange(tenantId) {
  form.formId = undefined;
  form.flowId = undefined;
  await loadOptions(tenantId);
}
// 切换单据类型：清空表单/菜单/单据标识与名称。
function handleDocTypeChange() {
  form.formId = undefined;
  form.docMenuId = undefined;
  form.docKey = '*';
  form.docName = '';
}
// 选择系统菜单单据后：如尚未指定字段来源菜单且该菜单绑定了表/视图字段，自动填充字段来源菜单并加载字段。
async function handleDocMenuChange(menuId) {
  form.docName = '';
  if (form.menuId) return;
  await loadMenuFields(menuId);
  if (fieldBindings.value.length > 0) form.menuId = menuId;
}
// 切换字段来源菜单后重新加载字段目录，并清理不再有效的条件字段。
async function handleMenuChange() {
  await loadMenuFields(form.menuId);
  const valid = new Set(fieldSelectOptions.value.map((item) => item.value));
  conditionRows.value = conditionRows.value.filter((row) => valid.has(row.fieldKey));
}
// 添加条件行：默认选中第一个可选字段。
function addConditionRow() {
  const first = fieldSelectOptions.value[0];
  if (!first) {
    message.warning('所选菜单没有可用的绑定字段，请先在菜单管理中绑定数据表或视图');
    return;
  }
  conditionRows.value.push({ fieldKey: first.value, operator: 'eq', value: '' });
}
// 删除条件行。
function removeConditionRow(index) {
  conditionRows.value.splice(index, 1);
}
// 切换条件运算符：in 使用多值数组，其他使用标量文本，切换时清空旧值。
function handleConditionOperatorChange(row) {
  row.value = row.operator === 'in' ? [] : '';
}

// 保存配置：校验必填项与条件字段，按结构化载荷提交并刷新列表。
async function handleSave() {
  if (!form.tenantId) {
    message.warning('请选择租户');
    return;
  }
  if (!form.docType) {
    message.warning('请选择单据类型');
    return;
  }
  let docKey;
  if (form.docType === 'form_data') {
    if (!form.formId) {
      message.warning('请选择具体在线表单');
      return;
    }
    docKey = String(form.formId);
  } else if (form.docType === 'sys_menu') {
    if (!form.docMenuId) {
      message.warning('请选择具体系统菜单');
      return;
    }
    docKey = String(form.docMenuId);
  } else {
    docKey = String(form.docKey || '*').trim() || '*';
  }
  if (!form.flowId) {
    message.warning('请选择审批流程');
    return;
  }
  const conditions = [];
  for (let i = 0; i < conditionRows.value.length; i++) {
    const row = conditionRows.value[i];
    const [source, field] = String(row.fieldKey || '').split('::');
    if (!source || !field) {
      message.warning(`第 ${i + 1} 条发起条件未选择字段`);
      return;
    }
    if (row.operator === 'in') {
      const values = (Array.isArray(row.value) ? row.value : []).map((x) => String(x).trim()).filter(Boolean);
      if (!values.length) {
        message.warning(`第 ${i + 1} 条发起条件的属于值不能为空`);
        return;
      }
      conditions.push({ source, field, operator: 'in', value: values });
    } else {
      const value = String(row.value ?? '').trim();
      if (!value) {
        message.warning(`第 ${i + 1} 条发起条件的比较值不能为空`);
        return;
      }
      conditions.push({ source, field, operator: row.operator, value });
    }
  }
  if (conditions.length && !form.menuId) {
    message.warning('配置发起条件前请先选择字段来源菜单');
    return;
  }
  const payload = {
    tenantId: form.tenantId,
    docType: form.docType,
    docKey,
    docName: form.docName.trim() || undefined,
    flowId: form.flowId,
    enabled: form.enabled,
    menuId: form.menuId || undefined,
    conditionJson: conditions.length ? JSON.stringify(conditions) : undefined,
    remark: form.remark.trim() || undefined,
  };
  modal.saving = true;
  try {
    if (modal.mode === 'create') {
      await createDocApprovalFlow(payload);
      message.success('新增成功');
    } else {
      await updateDocApprovalFlow(modal.editingId, payload);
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
// 删除配置：二次确认后调用删除接口并刷新列表。
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除「${record.docName}」的单据流程配置？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      await deleteDocApprovalFlow(record.id);
      message.success('删除成功');
      loadData();
    },
  });
}

onMounted(async () => {
  await loadOptions(undefined);
  loadData();
});
</script>

<style scoped>
.condition-text {
  font-size: 12px;
  color: #595959;
  white-space: pre-wrap;
  word-break: break-all;
}
.condition-list {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.condition-empty {
  padding: 8px 10px;
  font-size: 12px;
  color: #8c8c8c;
  background: #fafafa;
  border: 1px dashed #d9d9d9;
  border-radius: 6px;
}
.condition-row {
  display: grid;
  grid-template-columns: 1.4fr 0.9fr 1fr auto;
  gap: 6px;
  align-items: center;
}
</style>
