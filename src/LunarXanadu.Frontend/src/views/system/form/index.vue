<!--
  页面说明：在线表单设计与管理页（system/form）。
  对应后端：FormsController（接口封装在 src/api/forms 的 getForms/createForm/updateForm/submitFormData 等）。
  核心流程：① 表单列表：按名称/编码与状态分页查询，展示字段数量（由 schemaJson 解析）、启用状态；
  ② 表单设计弹窗：通过拖拽或点击组件库添加字段，在画布中拖拽调整字段顺序，右侧属性面板配置字段标识/名称/类型/必填/下拉选项，
  保存时将字段数组序列化为 schemaJson，并可绑定审批流程（提交后自动发起审批并回写 approvalInstanceId）；
  ③ 填写弹窗：按字段类型动态渲染输入控件并提交/编辑表单数据（含必填校验）；
  ④ 数据弹窗：按表单字段动态生成数据列，查看审批状态与审批实例关联、打开业务关联详情弹窗、
  编辑、删除提交记录并导出 CSV。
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
            查询
          </a-button>
          <a-button @click="handleReset">
            <template #icon><ReloadOutlined /></template>
            重置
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
              <a-button v-if="can('system:form:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:form:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 表单设计器弹窗：宽度加宽至 1160px 并使用响应式栅格，基础信息 + 三栏式字段设计器（组件库 / 画布 / 属性面板） -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增在线表单' : '编辑在线表单'"
      width="1160px"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="表单名称" name="name">
              <a-input v-model:value="form.name" :maxlength="128" data-testid="form-name" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="表单编码" name="code">
              <a-input v-model:value="form.code" :maxlength="64" placeholder="仅字母、数字、下划线和短横线" data-testid="form-code" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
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
          <a-col :span="24">
            <a-form-item label="表单说明" name="description">
              <a-input v-model:value="form.description" :maxlength="500" />
            </a-form-item>
          </a-col>
        </a-row>
        <a-form-item label="表单字段（拖拽排序 / 从左侧拖入或点击添加）" required>
          <!-- 表单设计器主体：左侧组件库可拖拽/点击添加，中间画布拖拽排序，右侧属性面板配置选中字段 -->
          <div class="form-designer" data-testid="form-designer">
            <!-- 组件库：列出支持的字段类型，点击或拖拽到画布即可新增字段 -->
            <div class="designer-palette">
              <div class="panel-title">组件库</div>
              <div
                v-for="item in fieldTypes"
                :key="item.value"
                class="palette-item"
                draggable="true"
                :data-testid="`form-palette-${item.value}`"
                @click="addFieldOfType(item.value)"
                @dragstart="onPaletteDragStart($event, item.value)"
              >
                {{ item.label }}
              </div>
            </div>
            <!-- 画布区：已添加字段卡片可点击选中、拖拽调整顺序、删除；从组件库拖入画布末尾新增字段 -->
            <div class="designer-canvas" data-testid="form-canvas" @dragover.prevent @drop.prevent="onCanvasDrop">
              <div
                v-for="(field, index) in form.fields"
                :key="field.uid"
                class="canvas-field"
                :class="{ active: selectedIndex === index }"
                draggable="true"
                :data-testid="`form-field-card-${index}`"
                @click="selectedIndex = index"
                @dragstart="onFieldDragStart($event, index)"
                @dragover.prevent
                @drop.stop.prevent="onFieldDrop(index)"
              >
                <span class="drag-handle">⋮⋮</span>
                <div class="canvas-field-body">
                  <div class="canvas-label">
                    {{ field.label || '未命名字段' }}
                    <span v-if="field.required" class="required-mark">*</span>
                  </div>
                  <div class="canvas-key">{{ field.key || 'field_key' }} · {{ typeLabel(field.type) }}</div>
                </div>
                <a-button type="link" danger size="small" @click.stop="removeField(index)">删除</a-button>
              </div>
              <div v-if="!form.fields.length" class="canvas-empty">从左侧拖入或点击组件添加字段</div>
            </div>
            <!-- 属性面板：编辑当前选中字段的标识、名称、类型、必填及下拉选项；未选中字段时展示空态提示 -->
            <div class="designer-panel" v-if="selectedField">
              <div class="panel-title">字段属性（第 {{ selectedIndex + 1 }} 项）</div>
              <a-form-item label="字段标识" required>
                <a-input
                  v-model:value="selectedField.key"
                  placeholder="如 userName"
                  :maxlength="32"
                  :data-testid="`form-field-key-${selectedIndex}`"
                />
              </a-form-item>
              <a-form-item label="字段名称" required>
                <a-input
                  v-model:value="selectedField.label"
                  placeholder="如 姓名"
                  :maxlength="64"
                  :data-testid="`form-field-label-${selectedIndex}`"
                />
              </a-form-item>
              <a-form-item label="字段类型">
                <a-select v-model:value="selectedField.type" style="width: 100%" :options="fieldTypes" />
              </a-form-item>
              <a-form-item>
                <a-checkbox v-model:checked="selectedField.required">必填字段</a-checkbox>
              </a-form-item>
              <a-form-item v-if="selectedField.type === 'select'" label="选项（英文逗号分隔）">
                <a-input v-model:value="selectedField.optionsText" placeholder="选项A,选项B" />
              </a-form-item>
            </div>
            <div v-else class="designer-panel">
              <a-empty description="点击画布中的字段进行属性配置" />
            </div>
          </div>
        </a-form-item>
      </a-form>
    </a-modal>

    <!-- 填写/编辑数据弹窗：宽度加宽至 1160px 并使用响应式栅格，按字段类型动态渲染输入控件，editingId 存在时为编辑已提交记录 -->
    <a-modal
      v-model:open="fill.open"
      :title="fill.editingId ? `编辑数据：${fill.form?.name || ''}` : `填写表单：${fill.form?.name || ''}`"
      :confirm-loading="fill.saving"
      width="1160px"
      destroy-on-close
      @ok="handleFillSubmit"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col
            v-for="field in fill.fields"
            :key="field.key"
            :xs="24"
            :sm="field.type === 'textarea' ? 24 : 12"
            :md="field.type === 'textarea' ? 24 : 8"
            :lg="field.type === 'textarea' ? 24 : 6"
          >
            <a-form-item
              :label="field.label"
              :required="field.required"
            >
              <a-input
                v-if="field.type === 'text'"
                v-model:value="fill.values[field.key]"
                :maxlength="2000"
                :data-testid="`form-input-${field.key}`"
              />
              <a-textarea
                v-else-if="field.type === 'textarea'"
                v-model:value="fill.values[field.key]"
                :rows="3"
                :maxlength="2000"
                :data-testid="`form-input-${field.key}`"
              />
              <a-input-number
                v-else-if="field.type === 'number'"
                v-model:value="fill.values[field.key]"
                style="width: 100%"
                :data-testid="`form-input-${field.key}`"
              />
              <a-select
                v-else-if="field.type === 'select'"
                v-model:value="fill.values[field.key]"
                style="width: 100%"
                :options="(field.options || []).map((item) => ({ value: item, label: item }))"
                :data-testid="`form-input-${field.key}`"
              />
              <a-input
                v-else-if="field.type === 'date'"
                v-model:value="fill.values[field.key]"
                type="date"
                :data-testid="`form-input-${field.key}`"
              />
              <a-switch
                v-else-if="field.type === 'switch'"
                v-model:checked="fill.values[field.key]"
                :data-testid="`form-input-${field.key}`"
              />
            </a-form-item>
          </a-col>
        </a-row>
        <a-empty v-if="!fill.fields.length" description="该表单暂无字段" />
      </a-form>
    </a-modal>

    <!-- 表单数据弹窗：宽度加宽至 1160px，导出 CSV 工具栏 + 按表单字段动态生成列的提交数据表格 -->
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
              编辑
            </a-button>
            <a-button
              v-if="can('system:form:delete')"
              type="link"
              size="small"
              danger
              data-testid="form-data-delete"
              @click="handleDeleteData(record)"
            >
              删除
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
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { DownloadOutlined, PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createForm,
  deleteForm,
  deleteFormData,
  exportFormData,
  getFormDataList,
  getForms,
  submitFormData,
  updateForm,
  updateFormData,
} from '../../../api/forms';
import { getEnabledApprovalFlows } from '../../../api/approval';
import BizAssociationModal from '../../../components/BizAssociationModal.vue';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断工具：表单创建/填写/数据/编辑/删除分别校验 system:form:create/submit/data/update/delete
const can = (code) => userStore.hasPermission(code);

// 表单列表加载中标志
const loading = ref(false);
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
// 表单设计器支持的字段类型：作为组件库列表、字段类型下拉与画布类型文案的数据源
const fieldTypes = [
  { value: 'text', label: '单行文本' },
  { value: 'textarea', label: '多行文本' },
  { value: 'number', label: '数字' },
  { value: 'select', label: '下拉选择' },
  { value: 'date', label: '日期' },
  { value: 'switch', label: '开关' },
];
// 表单列表表头定义：字段列展示解析后的字段数量，操作列包含填写/数据/编辑/删除
const columns = [
  { title: '表单名称', dataIndex: 'name', key: 'name', width: 180 },
  { title: '表单编码', dataIndex: 'code', key: 'code', width: 150 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '字段', key: 'fields', width: 100 },
  { title: '状态', key: 'status', width: 90 },
  { title: '创建时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 230, fixed: 'right' },
];

// 表单设计弹窗状态：open 显隐、saving 提交 loading、mode 新增/编辑、editingId 编辑目标表单 id
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 表单基础信息表单实例引用，保存前校验名称与编码
const formRef = ref();
// 字段 uid 自增种子：为画布字段生成稳定且唯一的 v-for key，避免拖拽/删除时复用错位
let fieldSeed = 1;
// 创建一个新字段对象：uid 自动递增，默认类型为单行文本、非必填
const emptyField = (type = 'text') => ({ uid: fieldSeed++, key: '', label: '', type, required: false, optionsText: '' });
// 表单设计数据：基础信息（名称/编码/说明/状态/绑定审批流程）与字段数组 fields
const form = reactive({ name: '', code: '', description: '', status: 1, approvalFlowId: null, fields: [emptyField()] });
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
// 画布中当前选中字段的下标，用于高亮和属性面板绑定
const selectedIndex = ref(0);
// 当前选中的字段对象：随 selectedIndex 或字段数组变化自动计算，无可选字段时为 null
const selectedField = computed(() => form.fields[selectedIndex.value] || null);
// 画布内字段拖拽排序时被拖动的源字段下标，-1 表示当前没有画布内拖拽
const dragFieldIndex = ref(-1);
// 从组件库拖拽到画布时暂存的字段类型（非响应式即可，仅在一次拖拽会话内使用）
let paletteDragType = '';
// 根据字段类型编码取中文名称，未知类型回退显示原编码
const typeLabel = (type) => fieldTypes.find((item) => item.value === type)?.label || type;
// 表单基础信息校验规则：名称与编码必填
const rules = {
  name: [{ required: true, message: '请输入表单名称', trigger: 'blur' }],
  code: [{ required: true, message: '请输入表单编码', trigger: 'blur' }],
};

// 解析 schemaJson 为设计器字段数组：非法 JSON 返回空数组，并补齐 uid、required 布尔值及 optionsText 逗号拼接文本
function parseSchema(json) {
  try {
    const fields = JSON.parse(json || '[]');
    if (!Array.isArray(fields)) return [];
    return fields.map((field) => ({
      uid: fieldSeed++,
      key: field.key || '',
      label: field.label || '',
      type: field.type || 'text',
      required: !!field.required,
      options: Array.isArray(field.options) ? field.options : [],
      optionsText: Array.isArray(field.options) ? field.options.join(',') : '',
    }));
  } catch {
    return [];
  }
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
// 打开新增表单弹窗：重置基础信息，并默认预置一个空的单行文本字段
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', code: '', description: '', status: 1, approvalFlowId: null, fields: [emptyField()] });
  selectedIndex.value = 0;
  modal.open = true;
}
// 打开编辑表单弹窗：回填基础信息并解析 schemaJson 还原字段列表，无法解析时兜底一个空字段
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  const fields = parseSchema(record.schemaJson);
  Object.assign(form, {
    name: record.name,
    code: record.code,
    description: record.description || '',
    status: record.status,
    // 回填审批流程绑定；后端未配置时为 null，编辑保存时保持不发起审批语义
    approvalFlowId: record.approvalFlowId ?? null,
    fields: fields.length ? fields : [emptyField()],
  });
  selectedIndex.value = 0;
  modal.open = true;
}
// 向画布追加一个默认单行文本字段，并自动选中新字段便于立即配置属性
function addField() {
  form.fields.push(emptyField());
  selectedIndex.value = form.fields.length - 1;
}
// 按指定字段类型追加字段（点击组件库或从组件库拖入画布时调用），并选中新字段
function addFieldOfType(type) {
  form.fields.push(emptyField(type));
  selectedIndex.value = form.fields.length - 1;
}
// 删除画布中指定下标的字段：至少保留一个字段；删除后把选中下标收缩到合法范围
function removeField(index) {
  if (form.fields.length <= 1) {
    message.warning('至少保留一个表单字段');
    return;
  }
  form.fields.splice(index, 1);
  selectedIndex.value = Math.min(selectedIndex.value, form.fields.length - 1);
}
// 组件库项 dragstart：记录被拖动的字段类型，清空画布内拖拽下标，并标记为 copy 复制语义
function onPaletteDragStart(event, type) {
  paletteDragType = type;
  dragFieldIndex.value = -1;
  event.dataTransfer.effectAllowed = 'copy';
  event.dataTransfer.setData('text/plain', type);
}
// 画布字段 dragstart：记录源字段下标并清空组件库拖拽标记，标记为 move 移动语义
function onFieldDragStart(event, index) {
  paletteDragType = '';
  dragFieldIndex.value = index;
  event.dataTransfer.effectAllowed = 'move';
  event.dataTransfer.setData('text/plain', String(index));
}
// 画布 drop：若拖入来源是组件库则在画布末尾新增对应类型字段，并清空拖拽标记
function onCanvasDrop() {
  if (paletteDragType) {
    addFieldOfType(paletteDragType);
    paletteDragType = '';
  }
}
// 字段卡片 drop：实现画布内字段拖拽排序——把源字段从原位置取出并插入目标下标，随后选中该字段
function onFieldDrop(targetIndex) {
  if (paletteDragType) {
    paletteDragType = '';
    return;
  }
  // 源下标无效或拖回原位时无需调整顺序
  if (dragFieldIndex.value < 0 || dragFieldIndex.value === targetIndex) return;
  const [item] = form.fields.splice(dragFieldIndex.value, 1);
  form.fields.splice(targetIndex, 0, item);
  selectedIndex.value = targetIndex;
  dragFieldIndex.value = -1;
}
// 保存表单定义：校验基础信息与每个字段（标识/名称必填、下拉字段至少一个选项），
// 再把字段列表序列化为 schemaJson（下拉选项按中英文逗号拆分去空）提交新增或更新
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  if (!form.fields.length) {
    message.warning('至少添加一个表单字段');
    return;
  }
  for (const field of form.fields) {
    if (!String(field.key || '').trim() || !String(field.label || '').trim()) {
      message.warning('请填写字段标识和字段名称');
      return;
    }
    if (field.type === 'select' && !String(field.optionsText || '').trim()) {
      message.warning(`下拉字段「${field.label}」至少需要一个选项`);
      return;
    }
  }
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    description: form.description.trim() || undefined,
    status: form.status,
    // 未选择审批流程时显式传 null，确保编辑表单时清空旧绑定；选择了流程则提交对应主键
    approvalFlowId: form.approvalFlowId || null,
    schemaJson: JSON.stringify(
      form.fields.map((field) => ({
        key: field.key.trim(),
        label: field.label.trim(),
        type: field.type,
        required: !!field.required,
        // 仅下拉选择字段保留选项数组，其他类型统一存空数组；选项文本支持中英文逗号分隔
        options:
          field.type === 'select'
            ? String(field.optionsText || '')
                .split(/[,，]/)
                .map((item) => item.trim())
                .filter(Boolean)
            : [],
      })),
    ),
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

// 填写/编辑数据弹窗状态：open 显隐、saving 提交 loading、editingId 有值表示编辑记录、form 所属表单、fields 解析后的字段、values 按字段 key 存放的值
const fill = reactive({ open: false, saving: false, editingId: null, form: null, fields: [], values: {} });
// 打开发起填写弹窗：解析表单字段并按类型初始化空值（开关 false、数字 null、其他空字符串）
function openFill(record) {
  fill.editingId = null;
  fill.form = record;
  fill.fields = parseSchema(record.schemaJson);
  const values = {};
  for (const field of fill.fields) {
    if (field.type === 'switch') values[field.key] = false;
    else if (field.type === 'number') values[field.key] = null;
    else values[field.key] = '';
  }
  fill.values = values;
  fill.open = true;
}
// 提交填写/编辑数据：按字段类型逐项转换值并校验必填，提交成功后刷新表单列表或当前数据表格
async function handleFillSubmit() {
  const data = {};
  for (const field of fill.fields) {
    const value = fill.values[field.key];
    // 统一判断空值：null/undefined/纯空白字符串都视为未填写
    const empty =
      value === null ||
      value === undefined ||
      (typeof value === 'string' && !value.trim());
    if (field.required && empty) {
      message.warning(`请填写「${field.label}」`);
      return;
    }
    if (empty) continue;
    // 按字段类型做值转换：数字字段转 Number、开关转布尔、文本去首尾空白
    if (field.type === 'number') data[field.key] = Number(value);
    else if (field.type === 'switch') data[field.key] = !!value;
    else data[field.key] = typeof value === 'string' ? value.trim() : value;
  }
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
// 格式化数据表格中的字段展示值：空值显示“-”，开关字段转为“是/否”，其他值转字符串
function formatFieldValue(value, field) {
  if (value === null || value === undefined || value === '') return '-';
  if (field?.type === 'switch') return value ? '是' : '否';
  return String(value);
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
    // 展示提交数据关联审批实例的当前状态文本（审批中/已通过/已驳回/已撤回），未关联时显示占位符
    { title: '审批状态', key: 'approvalStatus', width: 110 },
    // 展示提交数据自动关联的审批实例主键，未配置审批流程时由单元格显示占位符
    { title: '审批实例', key: 'approvalInstanceId', width: 110 },
    ...dataModal.fields.map((field) => ({
      title: field.label,
      key: `field_${field.key}`,
      field,
      width: 140,
      ellipsis: true,
    })),
    { title: '操作', key: 'actions', width: 120, fixed: 'right' },
  ];
  await refreshDataRows();
}
// 从数据表格行打开发起编辑弹窗：解析该行 dataJson 并按字段类型回填到 fill.values，复用填写弹窗
function openEditData(record) {
  const formDef = dataModal.form;
  if (!formDef) return;
  fill.form = formDef;
  fill.fields = parseSchema(formDef.schemaJson);
  let data = {};
  try {
    data = JSON.parse(record.dataJson || '{}') || {};
  } catch {
    data = {};
  }
  const values = {};
  for (const field of fill.fields) {
    const value = data[field.key];
    if (field.type === 'switch') values[field.key] = !!value;
    else if (field.type === 'number') values[field.key] = value === null || value === undefined ? null : Number(value);
    else values[field.key] = value === null || value === undefined ? '' : String(value);
  }
  fill.editingId = record.id;
  fill.values = values;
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
</script>

<style scoped>
.form-designer {
  display: flex;
  gap: 12px;
  align-items: stretch;
  min-height: 320px;
}
.designer-palette {
  width: 130px;
  flex-shrink: 0;
  padding: 10px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
}
.panel-title {
  font-weight: 600;
  margin-bottom: 10px;
  font-size: 13px;
}
.palette-item {
  padding: 8px;
  margin-bottom: 8px;
  text-align: center;
  border: 1px dashed var(--lx-border, #d9d9d9);
  border-radius: 6px;
  background: var(--lx-card-bg, #fff);
  cursor: grab;
  font-size: 13px;
}
.designer-canvas {
  flex: 1;
  min-width: 0;
  padding: 10px;
  border: 1px dashed var(--lx-border, #d9d9d9);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
}
.canvas-field {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 10px 12px;
  margin-bottom: 8px;
  border: 1px solid var(--lx-border, #d9d9d9);
  border-radius: 6px;
  background: var(--lx-card-bg, #fff);
  cursor: pointer;
}
.canvas-field.active {
  border-color: var(--lx-primary, #1677ff);
  box-shadow: 0 0 0 2px rgba(22, 119, 255, 0.12);
}
.drag-handle {
  color: #9ca3af;
  cursor: grab;
  user-select: none;
}
.canvas-field-body {
  flex: 1;
  min-width: 0;
}
.canvas-label {
  font-weight: 600;
  font-size: 14px;
}
.required-mark {
  color: #ff4d4f;
  margin-left: 2px;
}
.canvas-key {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
}
.canvas-empty {
  color: var(--lx-text-secondary, #8c8c8c);
  text-align: center;
  padding: 40px 0;
}
.designer-panel {
  width: 260px;
  flex-shrink: 0;
  padding: 10px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  overflow: auto;
}
</style>
