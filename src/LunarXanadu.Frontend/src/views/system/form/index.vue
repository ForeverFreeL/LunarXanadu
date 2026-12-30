<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/form/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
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
        <div>
          <a-button v-if="can('system:form:create')" type="primary" data-testid="form-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增表单
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'fields'">{{ fieldCount(record.schemaJson) }} 个字段</template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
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
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增在线表单' : '编辑在线表单'"
      width="900px"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="表单名称" name="name">
              <a-input v-model:value="form.name" :maxlength="128" data-testid="form-name" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="表单编码" name="code">
              <a-input v-model:value="form.code" :maxlength="64" placeholder="仅字母、数字、下划线和短横线" data-testid="form-code" />
            </a-form-item>
          </a-col>
        </a-row>
        <a-row :gutter="16">
          <a-col :span="16">
            <a-form-item label="表单说明" name="description">
              <a-input v-model:value="form.description" :maxlength="500" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="状态" name="status">
              <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
            </a-form-item>
          </a-col>
        </a-row>
        <a-form-item label="表单字段（拖拽排序 / 从左侧拖入或点击添加）" required>
          <div class="form-designer" data-testid="form-designer">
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

    <a-modal
      v-model:open="fill.open"
      :title="fill.editingId ? `编辑数据：${fill.form?.name || ''}` : `填写表单：${fill.form?.name || ''}`"
      :confirm-loading="fill.saving"
      width="640px"
      destroy-on-close
      @ok="handleFillSubmit"
    >
      <a-form layout="vertical">
        <a-form-item
          v-for="field in fill.fields"
          :key="field.key"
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
        <a-empty v-if="!fill.fields.length" description="该表单暂无字段" />
      </a-form>
    </a-modal>

    <a-modal
      v-model:open="dataModal.open"
      :title="`表单数据：${dataModal.form?.name || ''}`"
      width="900px"
      :footer="null"
      destroy-on-close
    >
      <div class="toolbar">
        <div class="toolbar-left">
          <a-button v-if="can('system:form:data')" data-testid="form-data-export" @click="handleExportData">
            <template #icon><DownloadOutlined /></template>
            导出 CSV
          </a-button>
        </div>
      </div>
      <a-table
        row-key="id"
        size="small"
        :loading="dataModal.loading"
        :columns="dataModal.columns"
        :data-source="dataModal.rows"
        :scroll="{ x: 900 }"
        :pagination="{ pageSize: 10, showTotal: (total) => `共 ${total} 条` }"
        data-testid="form-data-table"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'submitTime'">{{ formatTime(record.submitTime) }}</template>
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
          </template>
        </template>
      </a-table>
      <a-empty v-if="!dataModal.loading && !dataModal.rows.length" description="暂无提交数据" />
    </a-modal>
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
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', status: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
];
const fieldTypes = [
  { value: 'text', label: '单行文本' },
  { value: 'textarea', label: '多行文本' },
  { value: 'number', label: '数字' },
  { value: 'select', label: '下拉选择' },
  { value: 'date', label: '日期' },
  { value: 'switch', label: '开关' },
];
const columns = [
  { title: '表单名称', dataIndex: 'name', key: 'name', width: 180 },
  { title: '表单编码', dataIndex: 'code', key: 'code', width: 150 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '字段', key: 'fields', width: 100 },
  { title: '状态', key: 'status', width: 90 },
  { title: '创建时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 230, fixed: 'right' },
];

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
let fieldSeed = 1;
// 方法说明：emptyField —— empty 字段
const emptyField = (type = 'text') => ({ uid: fieldSeed++, key: '', label: '', type, required: false, optionsText: '' });
// 响应式状态/监听：form（表单数据）
const form = reactive({ name: '', code: '', description: '', status: 1, fields: [emptyField()] });
// 响应式状态/监听：selectedIndex
const selectedIndex = ref(0);
// 响应式状态/监听：selectedField（selected 字段）
const selectedField = computed(() => form.fields[selectedIndex.value] || null);
// 响应式状态/监听：dragFieldIndex（drag 字段 Index）
const dragFieldIndex = ref(-1);
let paletteDragType = '';
// 方法说明：typeLabel —— 类型标签
const typeLabel = (type) => fieldTypes.find((item) => item.value === type)?.label || type;
const rules = {
  name: [{ required: true, message: '请输入表单名称', trigger: 'blur' }],
  code: [{ required: true, message: '请输入表单编码', trigger: 'blur' }],
};

// 方法说明：parseSchema —— 解析结构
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
// 方法说明：fieldCount —— 字段数量
function fieldCount(json) {
  return parseSchema(json).length;
}
// 方法说明：loadData —— 加载数据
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
  pagination.current = 1;
  loadData();
}
// 方法说明：openCreate —— 打开创建
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', code: '', description: '', status: 1, fields: [emptyField()] });
  selectedIndex.value = 0;
  modal.open = true;
}
// 方法说明：openEdit —— 打开编辑
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  const fields = parseSchema(record.schemaJson);
  Object.assign(form, {
    name: record.name,
    code: record.code,
    description: record.description || '',
    status: record.status,
    fields: fields.length ? fields : [emptyField()],
  });
  selectedIndex.value = 0;
  modal.open = true;
}
// 方法说明：addField —— 新增字段
function addField() {
  form.fields.push(emptyField());
  selectedIndex.value = form.fields.length - 1;
}
// 方法说明：addFieldOfType —— 新增字段的类型
function addFieldOfType(type) {
  form.fields.push(emptyField(type));
  selectedIndex.value = form.fields.length - 1;
}
// 方法说明：removeField —— 移除字段
function removeField(index) {
  if (form.fields.length <= 1) {
    message.warning('至少保留一个表单字段');
    return;
  }
  form.fields.splice(index, 1);
  selectedIndex.value = Math.min(selectedIndex.value, form.fields.length - 1);
}
// 方法说明：onPaletteDragStart —— 事件 Palette Drag 启动
function onPaletteDragStart(event, type) {
  paletteDragType = type;
  dragFieldIndex.value = -1;
  event.dataTransfer.effectAllowed = 'copy';
  event.dataTransfer.setData('text/plain', type);
}
// 方法说明：onFieldDragStart —— 事件字段 Drag 启动
function onFieldDragStart(event, index) {
  paletteDragType = '';
  dragFieldIndex.value = index;
  event.dataTransfer.effectAllowed = 'move';
  event.dataTransfer.setData('text/plain', String(index));
}
// 方法说明：onCanvasDrop —— 事件 Canvas Drop
function onCanvasDrop() {
  if (paletteDragType) {
    addFieldOfType(paletteDragType);
    paletteDragType = '';
  }
}
// 方法说明：onFieldDrop —— 事件字段 Drop
function onFieldDrop(targetIndex) {
  if (paletteDragType) {
    paletteDragType = '';
    return;
  }
  if (dragFieldIndex.value < 0 || dragFieldIndex.value === targetIndex) return;
  const [item] = form.fields.splice(dragFieldIndex.value, 1);
  form.fields.splice(targetIndex, 0, item);
  selectedIndex.value = targetIndex;
  dragFieldIndex.value = -1;
}
// 方法说明：handleSave —— 处理保存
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
    schemaJson: JSON.stringify(
      form.fields.map((field) => ({
        key: field.key.trim(),
        label: field.label.trim(),
        type: field.type,
        required: !!field.required,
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
// 方法说明：handleDelete —— 处理删除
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

// 响应式状态/监听：fill
const fill = reactive({ open: false, saving: false, editingId: null, form: null, fields: [], values: {} });
// 方法说明：openFill —— 打开 Fill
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
// 方法说明：handleFillSubmit —— 处理 Fill Submit
async function handleFillSubmit() {
  const data = {};
  for (const field of fill.fields) {
    const value = fill.values[field.key];
    const empty =
      value === null ||
      value === undefined ||
      (typeof value === 'string' && !value.trim());
    if (field.required && empty) {
      message.warning(`请填写「${field.label}」`);
      return;
    }
    if (empty) continue;
    if (field.type === 'number') data[field.key] = Number(value);
    else if (field.type === 'switch') data[field.key] = !!value;
    else data[field.key] = typeof value === 'string' ? value.trim() : value;
  }
  fill.saving = true;
  try {
    if (fill.editingId) {
      await updateFormData(fill.editingId, data);
      message.success('修改成功');
      fill.open = false;
      await refreshDataRows();
    } else {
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

// 响应式状态/监听：dataModal（数据弹窗状态）
const dataModal = reactive({ open: false, loading: false, form: null, fields: [], rows: [], columns: [] });
// 方法说明：fieldValue —— 字段值
function fieldValue(record, key) {
  try {
    return (JSON.parse(record.dataJson || '{}') || {})[key];
  } catch {
    return undefined;
  }
}
// 方法说明：formatFieldValue —— 格式化字段值
function formatFieldValue(value, field) {
  if (value === null || value === undefined || value === '') return '-';
  if (field?.type === 'switch') return value ? '是' : '否';
  return String(value);
}
// 方法说明：refreshDataRows —— 刷新数据表格数据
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
// 方法说明：openData —— 打开数据
async function openData(record) {
  dataModal.open = true;
  dataModal.form = record;
  dataModal.fields = parseSchema(record.schemaJson);
  dataModal.rows = [];
  dataModal.columns = [
    { title: '提交人', dataIndex: 'submitBy', key: 'submitBy', width: 110 },
    { title: '提交时间', key: 'submitTime', width: 160 },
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
// 方法说明：openEditData —— 打开编辑数据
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
// 方法说明：handleDeleteData —— 处理删除数据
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
// 方法说明：handleExportData —— 处理导出数据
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

onMounted(loadData);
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
  background: #fff;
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
  background: #fff;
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
