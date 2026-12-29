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
        <a-form-item label="表单字段" required>
          <div v-for="(field, index) in form.fields" :key="index" class="field-row">
            <div class="field-index">字段 {{ index + 1 }}</div>
            <a-row :gutter="10">
              <a-col :span="5">
                <a-input
                  v-model:value="field.key"
                  placeholder="字段标识，如 userName"
                  :maxlength="32"
                  :data-testid="`form-field-key-${index}`"
                />
              </a-col>
              <a-col :span="5">
                <a-input
                  v-model:value="field.label"
                  placeholder="字段名称，如 姓名"
                  :maxlength="64"
                  :data-testid="`form-field-label-${index}`"
                />
              </a-col>
              <a-col :span="4">
                <a-select v-model:value="field.type" style="width: 100%">
                  <a-select-option v-for="item in fieldTypes" :key="item.value" :value="item.value">
                    {{ item.label }}
                  </a-select-option>
                </a-select>
              </a-col>
              <a-col :span="4">
                <a-checkbox v-model:checked="field.required">必填</a-checkbox>
              </a-col>
              <a-col :span="6">
                <a-button type="link" danger size="small" @click="removeField(index)">删除字段</a-button>
              </a-col>
              <a-col v-if="field.type === 'select'" :span="24" style="margin-top: 8px">
                <a-input v-model:value="field.optionsText" placeholder="选项用英文逗号分隔，如：选项A,选项B" />
              </a-col>
            </a-row>
          </div>
          <a-button type="dashed" block @click="addField">+ 添加字段</a-button>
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
import { onMounted, reactive, ref } from 'vue';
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
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', status: undefined });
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

const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const formRef = ref();
const emptyField = () => ({ key: '', label: '', type: 'text', required: false, optionsText: '' });
const form = reactive({ name: '', code: '', description: '', status: 1, fields: [emptyField()] });
const rules = {
  name: [{ required: true, message: '请输入表单名称', trigger: 'blur' }],
  code: [{ required: true, message: '请输入表单编码', trigger: 'blur' }],
};

function parseSchema(json) {
  try {
    const fields = JSON.parse(json || '[]');
    if (!Array.isArray(fields)) return [];
    return fields.map((field) => ({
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
function fieldCount(json) {
  return parseSchema(json).length;
}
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
  pagination.current = 1;
  loadData();
}
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', code: '', description: '', status: 1, fields: [emptyField()] });
  modal.open = true;
}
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
  modal.open = true;
}
function addField() {
  form.fields.push(emptyField());
}
function removeField(index) {
  if (form.fields.length <= 1) {
    message.warning('至少保留一个表单字段');
    return;
  }
  form.fields.splice(index, 1);
}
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

const fill = reactive({ open: false, saving: false, editingId: null, form: null, fields: [], values: {} });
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

const dataModal = reactive({ open: false, loading: false, form: null, fields: [], rows: [], columns: [] });
function fieldValue(record, key) {
  try {
    return (JSON.parse(record.dataJson || '{}') || {})[key];
  } catch {
    return undefined;
  }
}
function formatFieldValue(value, field) {
  if (value === null || value === undefined || value === '') return '-';
  if (field?.type === 'switch') return value ? '是' : '否';
  return String(value);
}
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
.field-row {
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  padding: 12px;
  margin-bottom: 12px;
}
.field-index {
  font-weight: 600;
  margin-bottom: 8px;
}
</style>
