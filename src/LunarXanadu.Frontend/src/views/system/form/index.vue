<!--
  页面说明：在线表单设计与管理页（system/form）。
  设计参考：基于 Vue3 + Ant Design Vue 生态成熟低代码表单方案 FormCreate（@form-create/antd-designer + @form-create/ant-design-vue），
  替换原有自研简易字段编排器，提供拖拽组件库、栅格/卡片/折叠/标签页/子表单/表格表单等布局组件、校验规则、事件联动、样式配置、
  大纲树、撤销重做、多端预览与 JSON 预览能力；同时保留表单基础信息维护、审批流程绑定、填写/编辑数据、数据列表与 CSV 导出。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按表单名称/编码与状态筛选；新增表单按钮位于表格工具栏左侧并受权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="表单名称 / 编码"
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

      <!-- 表单列表：字段列解析 schemaJson 统计字段数；操作列按权限与状态提供填写/数据/编辑/删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:form:create')" type="primary" data-testid="form-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增表单
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'fields'">{{ fieldCount(record.schemaJson) }} 个字段</template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <!-- 操作列：仅启用状态的表单可填写，填写需 system:form:submit 权限；数据/编辑/删除分别校验对应权限 -->
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button
                v-if="record.status === 1 && can('system:form:submit')"
                type="link"
                size="small"
                data-testid="form-fill"
                @click="openFill(record)"
              >
                填写
              </a-button>
              <a-button v-if="can('system:form:data')" type="link" size="small" data-testid="form-data" @click="openData(record)">
                数据
              </a-button>
              <a-button v-if="can('system:form:update')" type="link" size="small" data-testid="form-edit" @click="openEdit(record)">{{ t('common.edit') }}</a-button>
              <a-button v-if="can('system:form:delete')" type="link" size="small" danger data-testid="form-delete" @click="handleDelete(record)">{{ t('common.delete') }}</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 表单设计弹窗：顶部为基础信息，主体集成 FormCreate 可视化设计器（组件库/画布/属性面板/预览/大纲/JSON） -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增在线表单' : '编辑在线表单'"
      width="96vw"
      :style="{ top: '16px', paddingBottom: 0 }"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal lx-fc-designer-modal"
    >
      <!-- 手机端设计器提示：设计器画布较宽，弹窗铺满屏幕并允许横向滑动查看 -->
      <a-alert
        v-if="isMobile"
        class="mobile-designer-tip"
        type="info"
        show-icon
        message="手机端可左右滑动查看完整设计画布，复杂表单设计建议使用电脑端编辑。"
      />
      <a-spin :spinning="modal.loading">
        <a-form ref="formRef" :model="form" :rules="rules" layout="vertical" class="fc-basic-form">
          <a-row :gutter="[16, 0]">
            <a-col :xs="24" :sm="12" :md="6" :lg="5">
              <a-form-item label="表单名称" name="name">
                <a-input v-model:value="form.name" :maxlength="128" placeholder="请输入表单名称" data-testid="form-name" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="6" :lg="4">
              <a-form-item label="表单编码" name="code">
                <a-input v-model:value="form.code" :maxlength="64" placeholder="仅字母、数字、下划线和短横线" data-testid="form-code" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="4" :lg="3">
              <a-form-item label="状态" name="status">
                <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="审批流程" name="approvalFlowId">
                <!-- 可选绑定启用的审批流程：表单提交时自动发起审批并关联来源表单数据 -->
                <a-select
                  v-model:value="form.approvalFlowId"
                  placeholder="提交后不发起审批"
                  allow-clear
                  show-search
                  option-filter-prop="label"
                  :options="approvalFlowOptions"
                  :loading="approvalFlowLoading"
                  data-testid="form-approval-flow"
                />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="6" :lg="6">
              <a-form-item label="表单说明" name="description">
                <a-input v-model:value="form.description" :maxlength="500" placeholder="可选" />
              </a-form-item>
            </a-col>
          </a-row>
        </a-form>

        <!-- 设计器工具栏：导出设计 JSON 供备份与外部复用 -->
        <div class="fc-designer-toolbar">
          <span class="fc-designer-tip">
            从左侧拖拽或点击组件到中间画布；选中组件后在右侧配置字段标识、标题、校验规则、事件联动与样式；可使用右上角预览查看真实填写效果。
          </span>
          <a-space :size="8">
            <a-button size="small" data-testid="form-export-schema" @click="exportDesigner">导出设计 JSON</a-button>
          </a-space>
        </div>

        <!-- FormCreate 可视化设计器：禁止 AI 模块，关闭内置保存按钮，保留预览、JSON 预览、大纲树与撤销重做 -->
        <div class="fc-designer-wrap" data-testid="form-designer">
          <fc-designer
            ref="designerRef"
            :config="designerConfig"
            height="62vh"
          />
        </div>
      </a-spin>
    </a-modal>

    <!-- 填写/编辑数据弹窗：使用 FormCreate 渲染设计器规则，支持所有组件与校验规则，编辑时回填已提交数据 -->
    <a-modal
      v-model:open="fill.open"
      :title="fill.editingId ? `编辑数据：${fill.form?.name || ''}` : `填写表单：${fill.form?.name || ''}`"
      :confirm-loading="fill.saving"
      width="900px"
      destroy-on-close
      @ok="handleFillSubmit"
      wrap-class-name="lx-form-modal"
    >
      <form-create
        v-if="fillRule.length"
        :key="fill.renderKey"
        v-model="fillModel"
        v-model:api="fillApi"
        :rule="fillRule"
        :option="fillOption"
      />
      <a-empty v-else description="该表单暂无可填写组件" />
    </a-modal>

    <!-- 表单数据弹窗：导出 CSV 工具栏 + 按表单字段动态生成列的提交数据表格 -->
    <a-modal
      v-model:open="dataModal.open"
      :title="`表单数据：${dataModal.form?.name || ''}`"
      width="1160px"
      :footer="null"
      destroy-on-close
      wrap-class-name="lx-form-modal"
    >
      <!-- 提交数据表格：字段列 key 以 field_ 为前缀，从每行 dataJson 中解析对应字段值并按类型格式化；导出按钮位于表格工具栏左侧 -->
      <app-data-table @refresh="refreshDataRows"
        row-key="id"
        size="small"
        :loading="dataModal.loading"
        :columns="dataModal.columns"
        :data-source="dataModal.rows"
        :scroll="{ x: 900 }"
        :pagination="{ pageSize: 10, showTotal: (total) => `共 ${total} 条` }"
        data-testid="form-data-table"
      >
        <!-- 导出当前表单全部提交记录为 CSV 文件 -->
        <template #toolbar-buttons>
          <a-button v-if="can('system:form:data')" data-testid="form-data-export" @click="handleExportData">
            <template #icon><DownloadOutlined /></template>
            导出 CSV
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'submitTime'">{{ formatTime(record.submitTime) }}</template>
          <template v-else-if="column.key === 'approvalStatus'">
            <a-tag
              v-if="record.approvalStatus !== null && record.approvalStatus !== undefined"
              :color="approvalStatusColor(record.approvalStatus)"
            >
              {{ record.approvalStatusText || '-' }}
            </a-tag>
            <span v-else>-</span>
          </template>
          <template v-else-if="column.key === 'approvalInstanceId'">
            <a-tag v-if="record.approvalInstanceId" color="blue">#{{ record.approvalInstanceId }}</a-tag>
            <span v-else>-</span>
          </template>
          <template v-else-if="column.key.startsWith('field_')">
            {{ formatFieldValue(fieldValue(record, column.key.slice(6)), column.field) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <a-button
              v-if="can('system:form:update')"
              type="link"
              size="small"
              data-testid="form-data-edit"
              @click="openEditData(record)"
            >
              {{ t('common.edit') }}
            </a-button>
            <a-button
              v-if="can('system:form:delete')"
              type="link"
              size="small"
              danger
              data-testid="form-data-delete"
              @click="handleDeleteData(record)"
            >
              {{ t('common.delete') }}
            </a-button>
            <!-- 查看当前表单数据的业务关联详情（审批、附件、支付、消息、打印记录） -->
            <a-button
              type="link"
              size="small"
              data-testid="form-data-association"
              @click="openAssociation(record)"
            >
              关联
            </a-button>
          </template>
        </template>
      </app-data-table>
      <a-empty v-if="!dataModal.loading && !dataModal.rows.length" description="暂无提交数据" />
    </a-modal>

    <!-- 业务关联详情弹窗：按当前表单数据 ID 聚合展示审批、附件、支付、消息与打印记录 -->
    <biz-association-modal
      v-model:open="assoc.open"
      :biz-type="assoc.bizType"
      :biz-id="assoc.bizId"
    />
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：列表查询、FormCreate 设计器存取、填写提交、数据管理与导出 =====
import { nextTick, onBeforeUnmount, onMounted, reactive, ref } from 'vue';
import { useIsMobile } from '../../../composables/useResponsive';
import { message, Modal } from 'ant-design-vue';
import { DownloadOutlined, PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createForm,
  deleteForm,
  deleteFormData,
  exportFormData,
  getForm,
  getFormDataList,
  getForms,
  submitFormData,
  updateForm,
  updateFormData,
} from '../../../api/forms';
import { getEnabledApprovalFlows } from '../../../api/approval';
import formCreatePlugin from '@form-create/ant-design-vue';
import FcDesigner from '@form-create/antd-designer';
import BizAssociationModal from '../../../components/BizAssociationModal.vue';
import {
  buildFillOption,
  buildSchemaFieldsFromRules,
  parseJsonSafe,
  resolveDesignerConfig,
  validateDesignerRules,
} from '../../../utils/formDesigner';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// FormCreate 表单渲染组件与可视化设计器按需在本页面注册，避免进入主包影响其他页面首屏加载
const FormCreate = formCreatePlugin.$form();

const userStore = useUserStore();
// 权限判断工具：表单创建/填写/数据/编辑/删除分别校验 system:form:create/submit/data/update/delete
const can = (code) => userStore.hasPermission(code);

// 表单列表加载中标志
const loading = ref(false);
// 是否手机视口（≤768px）：用于给宽画布设计器弹窗展示移动端提示并配合全屏适配样式。
const isMobile = useIsMobile();
// 当前页在线表单列表数据
const rows = ref([]);
// 表单列表筛选条件：keyword 匹配表单名称/编码，status 为启用状态
const query = reactive({ keyword: '', status: undefined });
// 表单列表分页参数：当前页、每页条数、总条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 表单启用状态选项：1 启用、0 停用
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
], { valueType: 'number' });
// 表单列表表头定义：字段列展示解析后的字段数量，操作列包含填写/数据/编辑/删除
const columns = [
  { title: '表单名称', dataIndex: 'name', key: 'name', width: 180 },
  { title: '表单编码', dataIndex: 'code', key: 'code', width: 150 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '字段', key: 'fields', width: 100 },
  { title: t('common.status'), key: 'status', width: 90 },
  { title: '创建时间', key: 'createTime', width: 165 },
  { title: t('common.actions'), key: 'actions', width: 230, fixed: 'right' },
];

// 表单设计弹窗状态：open 显隐、loading 加载中、saving 保存中、mode 新增/编辑、editingId 编辑目标表单 id
const modal = reactive({ open: false, loading: false, saving: false, mode: 'create', editingId: null });
// 表单基础信息表单实例引用，保存前校验名称与编码
const formRef = ref();
// 表单基础信息数据：名称、编码、说明、状态、绑定审批流程
const form = reactive({ name: '', code: '', description: '', status: 1, approvalFlowId: null });
// 表单基础信息校验规则：名称与编码必填
const rules = {
  name: [{ required: true, message: '请输入表单名称', trigger: 'blur' }],
  code: [{ required: true, message: '请输入表单编码', trigger: 'blur' }],
};
// 可绑定的审批流程下拉选项：由启用流程接口加载并映射为 value/label 形式，无权限或加载失败时保持为空
const approvalFlowOptions = ref([]);
// 审批流程下拉加载中标志，用于在加载期间展示下拉 loading 状态
const approvalFlowLoading = ref(false);
// 加载已启用的审批流程选项：仅当当前用户具有发起审批权限时调用，避免无权限用户进入表单页产生 403 提示
async function loadApprovalFlows() {
  if (!can('approval:instance:create')) return;
  approvalFlowLoading.value = true;
  try {
    const list = await getEnabledApprovalFlows();
    approvalFlowOptions.value = (list || []).map((item) => ({
      value: item.id,
      label: `${item.name}（${item.code}）`,
    }));
  } catch {
    // 审批流程加载失败不阻断表单管理主流程，保持空选项并沿用后端错误提示。
  } finally {
    approvalFlowLoading.value = false;
  }
}

// FormCreate 设计器实例引用：用于新建/编辑时加载与读取规则配置
const designerRef = ref(null);
// 设计器配置：关闭未接入的 AI 助手与内置保存按钮，保留预览、JSON 预览、大纲树、属性/校验/样式配置与撤销重做
const designerConfig = {
  showAi: false,
  showSaveBtn: false,
  showPreviewBtn: true,
  showPreviewForm: true,
  showPreviewComponent: false,
  showPreviewHtml: false,
  showPreviewSql: false,
  showPreviewJson: false,
  showLanguage: false,
  showJsonPreview: true,
  showInputData: false,
  showDevice: true,
  showConfig: true,
  showBaseForm: true,
  showComponentName: true,
  // 允许自定义字段 ID，便于流程条件变量与业务数据按字段标识读取
  fieldReadonly: false,
  showControl: true,
  showPropsForm: true,
  showValidateForm: true,
  showEventForm: true,
  showStyleForm: true,
  showFormConfig: true,
  exitConfirm: false,
};

// 解析后端 schemaJson 为展示用字段数组：用于列表字段计数与数据表格动态列
function parseSchema(json) {
  const fields = parseJsonSafe(json, []);
  return Array.isArray(fields) ? fields.filter((item) => item && typeof item === 'object' && item.key) : [];
}
// 统计表单 schemaJson 中的字段数量，用于列表“X 个字段”列展示
function fieldCount(json) {
  return parseSchema(json).length;
}
// 分页加载表单列表：携带当前筛选条件与分页参数并回填总数
async function loadData() {
  loading.value = true;
  try {
    const data = await getForms({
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
// 表单列表分页变化：同步页码/每页条数后重新加载
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 点击查询或回车：回到第一页按名称/编码与状态筛选
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 重置表单筛选：清空关键字与状态，回到第一页重新加载
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}
// 重置基础信息表单
function resetBasicForm(record = {}) {
  Object.assign(form, {
    name: record.name || '',
    code: record.code || '',
    description: record.description || '',
    status: record.status ?? 1,
    approvalFlowId: record.approvalFlowId ?? null,
  });
}
// 设计器底部推广链接监听器：第三方设计器以行内 !important 样式强制显示推广链接，普通 CSS 无法覆盖，
// 通过 DOM 监听在链接渲染或重建时将其隐藏，保持系统界面纯净。
let designerBrandObserver = null;
function hideDesignerBrandLink() {
  const wrapper = document.querySelector('.fc-designer-wrap');
  if (!wrapper) return;
  const hide = () => {
    wrapper.querySelectorAll('a[href*="form-create.com"]').forEach((el) => {
      el.style.setProperty('display', 'none', 'important');
    });
  };
  hide();
  if (designerBrandObserver) designerBrandObserver.disconnect();
  designerBrandObserver = new MutationObserver(hide);
  designerBrandObserver.observe(wrapper, { childList: true, subtree: true });
}
// 等待设计器渲染完成后加载规则与表单配置，并隐藏底部推广链接
async function applyDesignerConfig(record) {
  const config = resolveDesignerConfig(record);
  await nextTick();
  const designer = designerRef.value;
  if (!designer) return;
  designer.setRule(Array.isArray(config.rule) ? config.rule : []);
  if (typeof designer.setOptions === 'function') {
    designer.setOptions(config.option || {});
  }
  await nextTick();
  hideDesignerBrandLink();
}
// 打开新增表单弹窗：清空基础信息并初始化空白设计器
async function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  modal.loading = true;
  resetBasicForm();
  modal.open = true;
  await nextTick();
  await applyDesignerConfig({ schemaJson: '[]', designerJson: null });
  modal.loading = false;
}
// 打开编辑表单弹窗：加载表单详情并回显基础信息与设计器规则（旧表单自动按 schemaJson 转换）
async function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  modal.loading = true;
  modal.open = true;
  try {
    const detail = await getForm(record.id);
    resetBasicForm(detail);
    await nextTick();
    await applyDesignerConfig(detail);
  } catch {
    modal.open = false;
  } finally {
    modal.loading = false;
  }
}
// 读取当前设计器配置：规则数组与表单配置对象
function currentDesignerConfig() {
  const designer = designerRef.value;
  if (!designer) return { rule: [], option: {} };
  const rule = designer.getRule();
  const option = typeof designer.getOption === 'function' ? designer.getOption() : {};
  return { rule: Array.isArray(rule) ? rule : [], option: option && typeof option === 'object' ? option : {} };
}
// 导出当前设计器配置为 JSON 文件，便于备份、迁移与研发复用
function exportDesigner() {
  const config = currentDesignerConfig();
  if (!config.rule.length) {
    message.warning('当前画布暂无可导出的表单组件');
    return;
  }
  const payload = {
    name: form.name || '',
    code: form.code || '',
    description: form.description || '',
    rule: config.rule,
    option: config.option,
  };
  const blob = new Blob([JSON.stringify(payload, null, 2)], { type: 'application/json;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = `${form.code || 'form'}_design_${Date.now()}.json`;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
  message.success('设计 JSON 已导出');
}
// 保存表单定义：校验基础信息与设计器规则，转换为后端 schemaJson 并保存设计器完整配置
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  const config = currentDesignerConfig();
  const designerError = validateDesignerRules(config.rule);
  if (designerError) {
    message.warning(designerError);
    return;
  }
  const schemaFields = buildSchemaFieldsFromRules(config.rule);
  if (!schemaFields.length) {
    message.warning('请至少添加一个可填写的输入组件');
    return;
  }
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    description: form.description.trim() || undefined,
    status: form.status,
    // 未选择审批流程时显式传 null，确保编辑表单时清空旧绑定；选择了流程则提交对应主键
    approvalFlowId: form.approvalFlowId || null,
    schemaJson: JSON.stringify(schemaFields),
    designerJson: JSON.stringify({ rule: config.rule, option: config.option }),
  };
  modal.saving = true;
  try {
    if (modal.mode === 'create') {
      await createForm(payload);
      message.success('新增成功');
    } else {
      await updateForm(modal.editingId, payload);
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
// 删除表单定义：二次确认后调用删除接口并刷新表单列表
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除在线表单「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await deleteForm(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}

// 填写/编辑数据弹窗状态：open 显隐、saving 提交 loading、editingId 有值表示编辑记录、form 所属表单、renderKey 强制重绘
const fill = reactive({ open: false, saving: false, editingId: null, form: null, renderKey: 0 });
// FormCreate 填写表单独立状态：规则、配置、数据模型与表单 API
const fillRule = ref([]);
const fillOption = ref({});
const fillModel = ref({});
const fillApi = ref({});
// 按表单定义初始化填写表单规则与初始数据
function prepareFillForm(formDef, data) {
  const config = resolveDesignerConfig(formDef);
  fillRule.value = config.rule;
  fillOption.value = buildFillOption(config.option);
  fillModel.value = data && typeof data === 'object' ? { ...data } : {};
  fillApi.value = {};
  fill.form = formDef;
  fill.renderKey += 1;
}
// 打开发起填写弹窗：加载设计器规则并初始化空数据
function openFill(record) {
  fill.editingId = null;
  prepareFillForm(record, {});
  fill.open = true;
}
// 提交填写/编辑数据：先通过 FormCreate 校验并收集数据，再调用后端提交或更新接口
async function handleFillSubmit() {
  if (!fill.form) return;
  const api = fillApi.value;
  if (!api || typeof api.validate !== 'function') {
    message.warning('表单尚未渲染完成，请稍后重试');
    return;
  }
  try {
    await api.validate();
  } catch {
    message.warning('请检查表单必填项与校验规则');
    return;
  }
  const data = typeof api.formData === 'function' ? api.formData() : { ...fillModel.value };
  fill.saving = true;
  try {
    if (fill.editingId) {
      // 编辑已有提交记录：更新后刷新数据弹窗中的表格
      await updateFormData(fill.editingId, data);
      message.success('修改成功');
      fill.open = false;
      await refreshDataRows();
    } else {
      // 新提交：写入后刷新表单列表（可能影响记录数等展示）
      await submitFormData(fill.form.id, data);
      message.success('提交成功');
      fill.open = false;
      loadData();
    }
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    fill.saving = false;
  }
}

// 表单数据弹窗状态：open 显隐、loading 加载中、form 所属表单、fields 字段定义、rows 提交记录、columns 动态表格列
const dataModal = reactive({ open: false, loading: false, form: null, fields: [], rows: [], columns: [] });
// 从提交记录的 dataJson 中解析指定字段值，JSON 非法时返回 undefined 避免表格渲染报错
function fieldValue(record, key) {
  try {
    return (JSON.parse(record.dataJson || '{}') || {})[key];
  } catch {
    return undefined;
  }
}
// 审批状态标签颜色映射：0 审批中橙色、1 已通过绿色、2 已驳回红色、3 已撤回默认灰色
function approvalStatusColor(status) {
  if (status === 0) return 'orange';
  if (status === 1) return 'green';
  if (status === 2) return 'red';
  return 'default';
}
// 格式化数据表格中的字段展示值：空值显示“-”，开关转为“是/否”，数组顿号拼接，对象转 JSON 文本并截断
function formatFieldValue(value, field) {
  if (value === null || value === undefined || value === '') return '-';
  if (field?.type === 'switch') return value ? '是' : '否';
  if (Array.isArray(value)) {
    if (!value.length) return '-';
    const text = value.map((item) => (typeof item === 'object' ? JSON.stringify(item) : String(item))).join('、');
    return text.length > 120 ? `${text.slice(0, 120)}...` : text;
  }
  if (typeof value === 'object') {
    const text = JSON.stringify(value);
    return text.length > 120 ? `${text.slice(0, 120)}...` : text;
  }
  const text = String(value);
  return text.length > 120 ? `${text.slice(0, 120)}...` : text;
}
// 刷新当前表单的提交记录表格（最多拉取 100 条），供打开数据弹窗及编辑/删除后复用
async function refreshDataRows() {
  if (!dataModal.form) return;
  dataModal.loading = true;
  try {
    const data = await getFormDataList({ formId: dataModal.form.id, pageIndex: 1, pageSize: 100 });
    dataModal.rows = data.items || [];
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    dataModal.loading = false;
  }
}
// 打开表单数据弹窗：先按表单字段动态拼出“提交人/提交时间 + 各字段列 + 操作列”，再加载提交记录
async function openData(record) {
  dataModal.open = true;
  dataModal.form = record;
  dataModal.fields = parseSchema(record.schemaJson);
  dataModal.rows = [];
  dataModal.columns = [
    { title: '提交人', dataIndex: 'submitBy', key: 'submitBy', width: 110 },
    { title: '提交时间', key: 'submitTime', width: 160 },
    { title: '审批状态', key: 'approvalStatus', width: 110 },
    { title: '审批实例', key: 'approvalInstanceId', width: 110 },
    ...dataModal.fields.map((field) => ({
      title: field.label,
      key: `field_${field.key}`,
      field,
      width: 140,
      ellipsis: true,
    })),
    { title: t('common.actions'), key: 'actions', width: 175, fixed: 'right' },
  ];
  await refreshDataRows();
}
// 从数据表格行打开发起编辑弹窗：解析该行 dataJson 并回填到 FormCreate 表单
function openEditData(record) {
  const formDef = dataModal.form;
  if (!formDef) return;
  let data = {};
  try {
    data = JSON.parse(record.dataJson || '{}') || {};
  } catch {
    data = {};
  }
  fill.editingId = record.id;
  prepareFillForm(formDef, data);
  fill.open = true;
}
// 删除单条表单提交数据：确认后调用删除接口，成功后刷新数据表格与表单列表
function handleDeleteData(record) {
  Modal.confirm({
    title: '确认删除该条表单数据？',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await deleteFormData(record.id);
        message.success('删除成功');
        await refreshDataRows();
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}
// 导出当前表单的全部提交数据为 CSV：请求返回 Blob 后生成带时间戳文件名的临时下载链接并释放资源
async function handleExportData() {
  if (!dataModal.form) return;
  try {
    const blob = await exportFormData({ formId: dataModal.form.id });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `${dataModal.form.code}_data_${Date.now()}.csv`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 业务关联详情弹窗状态：open 控制显隐，bizType 固定为 form_data，bizId 为当前表单数据主键
const assoc = reactive({ open: false, bizType: 'form_data', bizId: null });
// 打开发起表单数据的业务关联详情弹窗，复用通用组件展示审批、附件、支付、消息与打印记录
function openAssociation(record) {
  assoc.bizType = 'form_data';
  assoc.bizId = record.id;
  assoc.open = true;
}

// 页面首次挂载时加载审批流程选项与第一页表单列表
onMounted(() => {
  loadApprovalFlows();
  loadData();
});
// 卸载页面时断开设计器推广链接的 DOM 监听，避免泄漏观察器
onBeforeUnmount(() => {
  if (designerBrandObserver) {
    designerBrandObserver.disconnect();
    designerBrandObserver = null;
  }
});
</script>

<style scoped>
.fc-basic-form {
  margin-bottom: -8px;
}
.fc-designer-toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  margin: 4px 0 8px;
  padding: 8px 12px;
  border: 1px solid #f0f0f0;
  border-radius: 6px;
  background: #fafafa;
}
.fc-designer-tip {
  color: #8c8c8c;
  font-size: 12px;
}
/* 设计器容器：统一边框与圆角，并隐藏第三方设计器自带的底部推广链接 */
.fc-designer-wrap {
  border: 1px solid #f0f0f0;
  border-radius: 8px;
  overflow: hidden;
  background: #fff;
}
.fc-designer-wrap :deep(._fc-m-con > a[href*="form-create.com"]) {
  display: none !important;
}
.fc-designer-wrap :deep(._fc-designer) {
  border-radius: 8px;
}
/* 弹窗内容不限高，避免设计器高度压缩 */
:deep(.lx-fc-designer-modal .ant-modal-body) {
  max-height: 80vh;
  overflow-y: auto;
}
</style>
