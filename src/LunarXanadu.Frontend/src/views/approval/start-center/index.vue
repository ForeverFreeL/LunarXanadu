<!--
  发起流程中心页面（approval/start-center/index.vue）
  业务定位：按名称/分类/表单类型筛选当前用户可见的已发布流程，顶部展示流程总数、已发布数与表单类型统计，
  流程以卡片展示；点击发起后按流程绑定的在线表单字段或流程申请变量定义动态渲染填写控件并提交审批申请。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 统计卡片：流程总数、已发布数与各表单类型数量 -->
      <a-row :gutter="12" class="stat-row">
        <a-col :xs="12" :sm="6">
          <div class="stat-card" data-testid="start-center-total">
            <div class="stat-value">{{ center.total }}</div>
            <div class="stat-label">流程总数</div>
          </div>
        </a-col>
        <a-col :xs="12" :sm="6">
          <div class="stat-card" data-testid="start-center-published">
            <div class="stat-value">{{ center.publishedCount }}</div>
            <div class="stat-label">已发布</div>
          </div>
        </a-col>
        <a-col :xs="12" :sm="6">
          <div class="stat-card">
            <div class="stat-value">{{ formTypeCount('custom') }}</div>
            <div class="stat-label">自定义表单流程</div>
          </div>
        </a-col>
        <a-col :xs="12" :sm="6">
          <div class="stat-card">
            <div class="stat-value">{{ formTypeCount('blank') }}</div>
            <div class="stat-label">空白流程</div>
          </div>
        </a-col>
      </a-row>

      <!-- 筛选工具栏 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="流程名称 / 编码"
            allow-clear
            style="width: 220px"
            data-testid="start-center-keyword"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.categoryId"
            placeholder="流程分类"
            allow-clear
            style="width: 140px"
            :options="categoryOptions"
          />
          <a-select
            v-model:value="query.formType"
            placeholder="表单类型"
            allow-clear
            style="width: 140px"
            :options="formTypeOptions"
            data-testid="start-center-form-type"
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

      <!-- 流程卡片列表 -->
      <a-spin :spinning="loading">
        <a-empty v-if="!center.flows.length" description="暂无可发起的流程" data-testid="start-center-empty" />
        <div v-else class="flow-grid" data-testid="start-center-flows">
          <a-card v-for="flow in center.flows" :key="flow.id" size="small" class="flow-card" :data-testid="`start-center-flow-${flow.id}`">
            <div class="flow-card-head">
              <div class="flow-name">{{ flow.name }}</div>
              <a-tag :color="formTypeColor(flow.formType)">{{ formTypeLabel(flow.formType) }}</a-tag>
            </div>
            <div class="flow-meta">
              <span>{{ flow.code }}</span>
              <a-tag v-if="flow.categoryName" color="cyan">{{ flow.categoryName }}</a-tag>
              <span v-if="flow.versionNo">v{{ flow.versionNo }}</span>
            </div>
            <div class="flow-desc">{{ flow.description || '暂无流程说明' }}</div>
            <div v-if="flow.formType === 'custom'" class="flow-form-name">
              绑定表单：{{ flow.formName || '未绑定' }}
            </div>
            <div class="flow-card-footer">
              <a-button
                v-if="can('approval:instance:create')"
                type="primary"
                size="small"
                :data-testid="`start-center-start-${flow.id}`"
                @click="openStart(flow)"
              >
                发起申请
              </a-button>
              <span v-else class="muted-text">无发起权限</span>
            </div>
          </a-card>
        </div>
      </a-spin>
    </a-card>

    <!-- 发起申请弹窗：按绑定表单字段或流程申请变量动态渲染填写控件 -->
    <a-modal
      v-model:open="startModal.open"
      :title="`发起流程 - ${startModal.flow?.name || ''}`"
      :confirm-loading="startModal.saving"
      :width="isMobile ? '94%' : 760"
      destroy-on-close
      @ok="handleStart"
    >
      <a-form layout="vertical" data-testid="start-center-modal">
        <a-row :gutter="12">
          <a-col :xs="24" :sm="14">
            <a-form-item label="申请标题" required>
              <a-input v-model:value="startForm.title" :maxlength="200" placeholder="请输入申请标题" data-testid="start-center-title" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="10">
            <a-form-item label="优先级">
              <a-select v-model:value="startForm.priority" :options="priorityOptions" data-testid="start-center-priority" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="申请说明">
              <a-textarea v-model:value="startForm.content" :rows="2" :maxlength="4000" placeholder="请输入申请说明（可选）" />
            </a-form-item>
          </a-col>
        </a-row>
        <div v-if="initiatorNodes.length" class="initiator-selectors" data-testid="start-center-initiator-selectors">
          <div v-for="node in initiatorNodes" :key="node.nodeId" class="dynamic-field">
            <div class="field-label">
              选择审批人（{{ node.name }}）<span class="required-mark">*</span>
            </div>
            <a-select
              v-model:value="startForm.selectedApprovers[node.nodeId]"
              mode="multiple"
              show-search
              option-filter-prop="label"
              :placeholder="`请选择「${node.name}」审批人`"
              :options="userOptions"
              :data-testid="`start-center-initiator-${node.nodeId}`"
            />
          </div>
        </div>
        <div v-if="renderFields.length" class="dynamic-fields" data-testid="start-center-fields">
          <div v-for="field in renderFields" :key="field.key" class="dynamic-field" :data-testid="`start-center-field-${field.key}`">
            <div class="field-label">
              {{ field.label }}<span v-if="field.required" class="required-mark">*</span>
              <span class="field-key">{{ field.key }}</span>
              <a-tag v-if="field.source === 'form'" color="blue">表单字段</a-tag>
            </div>
            <a-textarea
              v-if="field.type === 'textarea'"
              v-model:value="startForm.values[field.key]"
              :rows="2"
              :maxlength="2000"
              :placeholder="`请输入${field.label}`"
            />
            <a-input-number
              v-else-if="field.type === 'number'"
              v-model:value="startForm.values[field.key]"
              :placeholder="`请输入${field.label}`"
              style="width: 100%"
            />
            <a-select
              v-else-if="field.type === 'boolean'"
              v-model:value="startForm.values[field.key]"
              :placeholder="`请选择${field.label}`"
              :options="booleanOptions"
              style="width: 100%"
            />
            <a-date-picker
              v-else-if="field.type === 'date'"
              v-model:value="startForm.values[field.key]"
              value-format="YYYY-MM-DD"
              :placeholder="`请选择${field.label}`"
              style="width: 100%"
            />
            <a-select
              v-else-if="field.options?.length && (field.type === 'multi' || field.type === 'list')"
              v-model:value="startForm.values[field.key]"
              mode="multiple"
              :placeholder="`请选择${field.label}`"
              :options="optionList(field.options)"
              style="width: 100%"
            />
            <a-select
              v-else-if="field.options?.length"
              v-model:value="startForm.values[field.key]"
              allow-clear
              :placeholder="`请选择${field.label}`"
              :options="optionList(field.options)"
              style="width: 100%"
            />
            <a-input
              v-else
              v-model:value="startForm.values[field.key]"
              :maxlength="1000"
              :placeholder="`请输入${field.label}`"
            />
          </div>
        </div>
        <div v-else class="muted-text">该流程未配置需填写的表单字段或申请变量，填写标题后即可发起。</div>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from 'vue';
import { useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { getApprovalCategories, getApprovalStartCenter, startApproval } from '../../../api/approval';
import { getForm } from '../../../api/forms';
import { getUsers } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { useLocaleStore } from '../../../stores/locale';
import { useIsMobile } from '../../../composables/useResponsive';

const router = useRouter();
const userStore = useUserStore();
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 是否手机视口（≤768px）：发起弹窗手机端使用 94% 宽度
const isMobile = useIsMobile();
// 权限判断辅助函数：控制发起按钮显示与可用性
const can = (code) => userStore.hasPermission(code);

// 筛选条件：关键字、分类与表单类型
const query = reactive({ keyword: '', categoryId: undefined, formType: undefined });
// 发起流程中心聚合数据：总量、已发布数、表单类型统计与流程卡片
const center = reactive({ total: 0, publishedCount: 0, formTypeStats: [], flows: [] });
// 数据加载标记
const loading = ref(false);
// 流程分类下拉数据
const categories = ref([]);
const categoryOptions = computed(() => categories.value.map((item) => ({ value: item.id, label: item.name })));
// 表单类型筛选项与展示标签
const formTypeOptions = [
  { value: 'blank', label: '空白流程' },
  { value: 'custom', label: '自定义表单' },
  { value: 'business', label: '业务表单' },
];
// 申请优先级选项：普通/紧急/特急
const priorityOptions = [
  { value: 0, label: '普通' },
  { value: 1, label: '紧急' },
  { value: 2, label: '特急' },
];
const booleanOptions = [
  { value: true, label: '是' },
  { value: false, label: '否' },
];
// 表单类型中文名称与标签颜色
function formTypeLabel(type) {
  return { blank: '空白流程', custom: '自定义表单', business: '业务表单' }[type] || '空白流程';
}
function formTypeColor(type) {
  return type === 'custom' ? 'blue' : type === 'business' ? 'purple' : 'default';
}
// 查询某表单类型统计数量
function formTypeCount(type) {
  return (center.formTypeStats || []).find((item) => item.formType === type)?.count || 0;
}
// 将字符串选项转为下拉选项结构
function optionList(options) {
  return (options || []).map((item) => ({ value: item, label: item }));
}

// 加载当前用户可见的发起中心数据
async function loadCenter() {
  loading.value = true;
  try {
    const data = await getApprovalStartCenter({
      keyword: query.keyword.trim() || undefined,
      categoryId: query.categoryId,
      formType: query.formType,
    });
    center.total = data?.total || 0;
    center.publishedCount = data?.publishedCount || 0;
    center.formTypeStats = data?.formTypeStats || [];
    center.flows = data?.flows || [];
  } catch {
    center.flows = [];
  } finally {
    loading.value = false;
  }
}
// 加载流程分类下拉选项
async function loadCategories() {
  try {
    categories.value = (await getApprovalCategories()) || [];
  } catch {
    categories.value = [];
  }
}
// 执行查询
function handleSearch() {
  loadCenter();
}
// 重置筛选条件
function handleReset() {
  query.keyword = '';
  query.categoryId = undefined;
  query.formType = undefined;
  loadCenter();
}

// 发起弹窗状态：flow 为当前流程，boundFields 为绑定在线表单字段
const startModal = reactive({ open: false, saving: false, flow: null, boundFields: [] });
// 发起表单数据：标题、说明、优先级、动态字段值与发起人自选审批人映射
const startForm = reactive({ title: '', content: '', priority: 0, values: {}, selectedApprovers: {} });
// 用户下拉选项：供发起人自选审批人节点选择审批人，首次打开弹窗时加载并缓存
const userOptions = ref([]);
// 加载有效用户下拉选项（最多 500 个）
async function loadUserOptions() {
  if (userOptions.value.length) return;
  try {
    const data = await getUsers({ pageIndex: 1, pageSize: 500 });
    userOptions.value = (data?.items || []).map((item) => ({
      value: item.id,
      label: `${item.name || item.account}（${item.account}）`,
    }));
  } catch {
    userOptions.value = [];
  }
}
// 解析流程中需要发起人自选审批人的审批节点列表：仅图流程支持，读取 graphJson 中 assigneeType=initiator_select 的节点
const initiatorNodes = computed(() => {
  const flow = startModal.flow;
  if (!flow?.graphJson) return [];
  try {
    const graph = JSON.parse(flow.graphJson);
    const nodes = Array.isArray(graph?.nodes) ? graph.nodes : [];
    return nodes
      .filter((node) => node?.type === 'approval' && node?.props?.assigneeType === 'initiator_select')
      .map((node) => ({ nodeId: String(node.id), name: String(node.name || node.id) }));
  } catch {
    return [];
  }
});

// 解析流程申请变量定义 JSON，得到可渲染字段数组
function parseFlowVariables(flow) {
  if (!flow?.variableDefsJson) return [];
  try {
    const defs = JSON.parse(flow.variableDefsJson);
    if (!Array.isArray(defs)) return [];
    return defs.map((def) => ({
      key: String(def.key || '').trim(),
      label: String(def.label || def.key || '').trim(),
      type: ['string', 'number', 'boolean', 'list'].includes(def.type) ? def.type : 'string',
      required: !!def.required,
      options: Array.isArray(def.options) ? def.options : [],
      source: 'variable',
    })).filter((item) => item.key);
  } catch {
    return [];
  }
}
// 动态渲染字段集合：优先使用绑定表单字段，再补充流程变量中未与表单字段重名的变量
const renderFields = computed(() => {
  const fields = [];
  const seen = new Set();
  for (const field of startModal.boundFields || []) {
    if (!field.key || seen.has(field.key.toLowerCase())) continue;
    seen.add(field.key.toLowerCase());
    fields.push(field);
  }
  for (const def of parseFlowVariables(startModal.flow)) {
    if (seen.has(def.key.toLowerCase())) continue;
    seen.add(def.key.toLowerCase());
    fields.push(def);
  }
  return fields;
});

// 打开发起申请弹窗：重置表单并加载绑定表单字段
async function openStart(flow) {
  startModal.flow = flow;
  startModal.boundFields = [];
  Object.assign(startForm, { title: '', content: '', priority: 0, values: {}, selectedApprovers: {} });
  await loadUserOptions();
  if (flow.formType === 'custom' && flow.formId) {
    try {
      const form = await getForm(flow.formId);
      const schema = JSON.parse(form?.schemaJson || '[]');
      if (Array.isArray(schema)) {
        startModal.boundFields = schema.map((field) => ({
          key: String(field.key || '').trim(),
          label: String(field.label || field.key || '').trim(),
          type: field.type === 'textarea' ? 'textarea'
            : field.type === 'number' ? 'number'
              : (field.type === 'switch' || field.type === 'boolean') ? 'boolean'
                : field.type === 'date' ? 'date'
                  : (field.type === 'checkbox' || field.type === 'multi' || field.type === 'list') ? 'multi'
                    : 'string',
          required: !!field.required,
          options: Array.isArray(field.options) ? field.options : [],
          source: 'form',
        })).filter((item) => item.key);
      }
    } catch {
      startModal.boundFields = [];
    }
  }
  startModal.open = true;
}

// 校验并收集动态字段值：必填、数字与布尔类型校验
function collectFieldValues() {
  const values = {};
  for (const field of renderFields.value) {
    const value = startForm.values?.[field.key];
    const empty = value === null || value === undefined || (typeof value === 'string' && value.trim() === '') || (Array.isArray(value) && value.length === 0);
    if (empty) {
      if (field.required) return { error: `请填写「${field.label}」` };
      continue;
    }
    if (field.type === 'number') {
      const num = typeof value === 'number' ? value : Number(value);
      if (Number.isNaN(num)) return { error: `「${field.label}」必须是数字` };
      values[field.key] = num;
    } else if (field.type === 'boolean') {
      values[field.key] = typeof value === 'boolean' ? value : value === 'true';
    } else if (field.type === 'multi') {
      values[field.key] = (Array.isArray(value) ? value : [value]).map((item) => String(item).trim()).filter(Boolean);
    } else {
      values[field.key] = String(value).trim();
    }
  }
  return { values };
}

// 提交发起申请：校验标题与字段后调用发起接口，成功跳转“我发起的”页面
async function handleStart() {
  if (!startModal.flow) return;
  if (!String(startForm.title || '').trim()) {
    message.warning('请输入申请标题');
    return;
  }
  const selectedApprovers = {};
  for (const node of initiatorNodes.value) {
    const ids = (startForm.selectedApprovers?.[node.nodeId] || []).filter((id) => Number(id) > 0);
    if (!ids.length) {
      message.warning(`请选择「${node.name}」的审批人`);
      return;
    }
    selectedApprovers[node.nodeId] = ids;
  }
  const collected = collectFieldValues();
  if (collected.error) {
    message.warning(collected.error);
    return;
  }
  const values = collected.values || {};
  const variablesJson = Object.keys(values).length ? JSON.stringify(values) : undefined;
  startModal.saving = true;
  try {
    await startApproval({
      flowId: startModal.flow.id,
      title: startForm.title.trim(),
      content: startForm.content.trim() || undefined,
      variablesJson,
      priority: startForm.priority,
      selectedApprovers: Object.keys(selectedApprovers).length ? selectedApprovers : undefined,
    });
    message.success('发起成功');
    startModal.open = false;
    router.push('/approval/mine').catch(() => {});
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    startModal.saving = false;
  }
}

onMounted(() => {
  loadCategories();
  loadCenter();
});
</script>

<style scoped>
.stat-row {
  margin-bottom: 12px;
}
.stat-card {
  background: #fafafa;
  border: 1px solid #f0f0f0;
  border-radius: 8px;
  padding: 12px 14px;
  text-align: center;
}
.stat-value {
  font-size: 24px;
  font-weight: 600;
  color: #1677ff;
  line-height: 1.2;
}
.stat-label {
  margin-top: 4px;
  font-size: 12px;
  color: #8c8c8c;
}
.flow-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(260px, 1fr));
  gap: 12px;
}
.flow-card {
  border-radius: 8px;
}
.flow-card-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 8px;
}
.flow-name {
  font-size: 15px;
  font-weight: 600;
  color: #262626;
  word-break: break-all;
}
.flow-meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  margin-top: 6px;
  font-size: 12px;
  color: #8c8c8c;
}
.flow-desc {
  margin-top: 8px;
  font-size: 13px;
  color: #595959;
  line-height: 1.5;
  min-height: 40px;
  display: -webkit-box;
  -webkit-line-clamp: 2;
  -webkit-box-orient: vertical;
  overflow: hidden;
}
.flow-form-name {
  margin-top: 4px;
  font-size: 12px;
  color: #1677ff;
}
.flow-card-footer {
  margin-top: 10px;
  display: flex;
  justify-content: flex-end;
}
.muted-text {
  font-size: 12px;
  color: #8c8c8c;
}
.dynamic-fields,
.initiator-selectors {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px 14px;
}
.initiator-selectors {
  margin-bottom: 10px;
}
.dynamic-field {
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.field-label {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: 13px;
  color: #262626;
}
.field-key {
  font-size: 12px;
  color: #8c8c8c;
}
.required-mark {
  color: #ff4d4f;
}
@media (max-width: 768px) {
  .dynamic-fields,
  .initiator-selectors {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
