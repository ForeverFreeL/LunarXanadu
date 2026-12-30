<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/print/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="模板名称 / 编码"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select v-model:value="query.status" placeholder="状态" allow-clear style="width: 120px" :options="statusOptions" />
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
          <a-button v-if="can('system:print:create')" type="primary" data-testid="print-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增模板
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 980 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:print:render')" type="link" size="small" data-testid="print-preview" @click="openPreview(record)">
                预览打印
              </a-button>
              <a-button v-if="can('system:print:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:print:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增打印模板' : '编辑打印模板'"
      width="820px"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="模板名称" required>
              <a-input v-model:value="form.name" :maxlength="128" data-testid="print-name" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="模板编码" required>
              <a-input v-model:value="form.code" :maxlength="64" placeholder="字母、数字、下划线和短横线" data-testid="print-code" />
            </a-form-item>
          </a-col>
        </a-row>
        <a-form-item label="模板内容（HTML，支持 {{变量}} 占位符）" required>
          <a-textarea
            v-model:value="form.content"
            :rows="12"
            :maxlength="50000"
            placeholder="<h1>{{title}}</h1><p>姓名：{{name}}</p>"
            data-testid="print-content"
          />
        </a-form-item>
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="状态">
              <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="备注">
              <a-input v-model:value="form.remark" :maxlength="500" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <a-modal
      v-model:open="preview.open"
      :title="`打印预览：${preview.template?.name || ''}`"
      width="860px"
      destroy-on-close
    >
      <div class="toolbar">
        <div class="toolbar-left" style="flex: 1">
          <a-textarea
            v-model:value="preview.variablesText"
            :rows="2"
            placeholder='变量 JSON，例如 {"name":"张三","date":"2026-12-30"}'
            style="flex: 1; min-width: 420px"
            data-testid="print-variables"
          />
        </div>
        <div>
          <a-button type="primary" data-testid="print-render" @click="renderPreview">渲染</a-button>
          <a-button data-testid="print-do" @click="printFrame">浏览器打印</a-button>
          <a-button :loading="preview.exporting" data-testid="print-pdf" @click="exportPdf">导出 PDF</a-button>
        </div>
      </div>
      <iframe ref="previewFrame" class="print-frame" title="打印预览" :srcdoc="preview.html" data-testid="print-frame" />
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createPrintTemplate,
  deletePrintTemplate,
  getPrintTemplates,
  renderPrintPdf,
  renderPrintTemplate,
  updatePrintTemplate,
} from '../../../api/ecosystem';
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
const columns = [
  { title: '模板名称', dataIndex: 'name', key: 'name', width: 190 },
  { title: '模板编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '状态', key: 'status', width: 90 },
  { title: '创建时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 210, fixed: 'right' },
];
// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const defaultContent =
  '<style>body{font-family:sans-serif;padding:24px} h1{font-size:22px} table{width:100%;border-collapse:collapse} td,th{border:1px solid #999;padding:6px 10px}</style>\n' +
  '<h1>{{title}}</h1>\n' +
  '<p>姓名：{{name}}</p>\n' +
  '<p>日期：{{date}}</p>\n' +
  '<p>金额：{{amount}}</p>';
// 响应式状态/监听：form（表单数据）
const form = reactive({ name: '', code: '', content: defaultContent, remark: '', status: 1 });

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getPrintTemplates({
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
  Object.assign(form, { name: '', code: '', content: defaultContent, remark: '', status: 1 });
  modal.open = true;
}
// 方法说明：openEdit —— 打开编辑
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    name: record.name,
    code: record.code,
    content: record.content,
    remark: record.remark || '',
    status: record.status,
  });
  modal.open = true;
}
// 方法说明：handleSave —— 处理保存
async function handleSave() {
  if (!form.name.trim() || !form.code.trim() || !form.content.trim()) {
    message.warning('请填写模板名称、编码和内容');
    return;
  }
  modal.saving = true;
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    content: form.content,
    remark: form.remark.trim() || undefined,
    status: form.status,
  };
  try {
    if (modal.mode === 'create') {
      await createPrintTemplate(payload);
      message.success('新增成功');
    } else {
      await updatePrintTemplate(modal.editingId, payload);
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
    title: `确认删除打印模板「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await deletePrintTemplate(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}

// 响应式状态/监听：preview（预览）
const preview = reactive({
  open: false,
  template: null,
  variablesText: '{"title":"打印通知","name":"张三","date":"2026-12-30","amount":"100.00"}',
  html: '',
  exporting: false,
});
// 响应式状态/监听：previewFrame（预览 Frame）
const previewFrame = ref();
// 方法说明：openPreview —— 打开预览
function openPreview(record) {
  preview.template = record;
  preview.html = '';
  preview.open = true;
  renderPreview();
}
// 方法说明：renderPreview —— 渲染预览
async function renderPreview() {
  if (!preview.template) return;
  let variables = {};
  try {
    variables = preview.variablesText.trim() ? JSON.parse(preview.variablesText) : {};
    if (!variables || typeof variables !== 'object' || Array.isArray(variables)) {
      message.warning('变量必须是 JSON 对象');
      return;
    }
  } catch {
    message.warning('变量 JSON 格式不正确');
    return;
  }
  try {
    const data = await renderPrintTemplate({ templateId: preview.template.id, variables });
    const wrap = `<!doctype html><html><head><meta charset="utf-8"><title>${data.title || ''}</title></head><body>${data.html || ''}</body></html>`;
    preview.html = wrap;
  } catch {
    preview.html = '';
  }
}
// 方法说明：printFrame —— 打印 Frame
function printFrame() {
  const frame = previewFrame.value;
  if (frame?.contentWindow) {
    frame.contentWindow.focus();
    frame.contentWindow.print();
  }
}
// 方法说明：exportPdf —— 导出 PDF
async function exportPdf() {
  if (!preview.template) return;
  let variables = {};
  try {
    variables = preview.variablesText.trim() ? JSON.parse(preview.variablesText) : {};
  } catch {
    message.warning('变量 JSON 格式不正确');
    return;
  }
  preview.exporting = true;
  try {
    const blob = await renderPrintPdf({ templateId: preview.template.id, variables });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `${preview.template.code}_${Date.now()}.pdf`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
    message.success('PDF 已生成');
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    preview.exporting = false;
  }
}

onMounted(loadData);
</script>

<style scoped>
.print-frame {
  width: 100%;
  height: 460px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 6px;
  background: #fff;
  margin-top: 12px;
}
</style>
