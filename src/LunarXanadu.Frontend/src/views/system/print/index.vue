<!--
  页面说明：系统管理 - 打印模板管理页（src/LunarXanadu.Frontend/src/views/system/print/index.vue）
  对应后端：Ecosystem API 的 /system/print-templates 系列接口（分页列表、创建、更新、删除、模板渲染、PDF 渲染）
  核心流程：分页维护 HTML 打印模板（支持 {{变量}} 占位符）；编辑弹窗维护名称、编码、HTML 内容、状态与备注；
           预览弹窗输入变量 JSON 后调用后端渲染得到 HTML 写入 iframe 预览，支持浏览器打印当前 iframe 与导出 PDF 下载。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 打印模板查询栏：按模板名称/编码关键字与状态筛选；新增模板按钮位于表格工具栏左侧并受 system:print:create 权限控制 -->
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
      </div>

      <!-- 打印模板分页表格：展示模板名称、编码、备注、状态与创建时间，操作列按权限提供预览打印、编辑与删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 980 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:print:create')" type="primary" data-testid="print-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增模板
          </a-button>
        </template>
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
      </app-data-table>
    </a-card>

    <!-- 打印模板编辑弹窗：维护模板名称、编码、HTML 内容（含 {{变量}} 占位符）、启用状态与备注 -->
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

    <!-- 打印预览弹窗：编辑变量 JSON，支持重新渲染、浏览器打印与导出 PDF -->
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
      <!-- 打印预览 iframe：srcdoc 加载后端渲染后的完整 HTML，隔离页面样式并作为浏览器打印目标 -->
      <iframe ref="previewFrame" class="print-frame" title="打印预览" :srcdoc="preview.html" data-testid="print-frame" />
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：打印模板 CRUD、变量渲染预览、浏览器打印与 PDF 导出 =====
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
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 打印模板列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页打印模板列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 列表筛选条件：keyword 模糊匹配模板名称/编码，status 为启用状态（undefined 表示不限）
const query = reactive({ keyword: '', status: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 模板状态选项：1=启用、0=停用
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
];
// 模板列表列定义：模板名称、编码、备注、状态、创建时间与固定右侧操作列
const columns = [
  { title: '模板名称', dataIndex: 'name', key: 'name', width: 190 },
  { title: '模板编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '状态', key: 'status', width: 90 },
  { title: '创建时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 210, fixed: 'right' },
];
// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 新建模板预置的 HTML 示例内容：包含基础打印样式及 {{title}}/{{name}}/{{date}}/{{amount}} 占位符
const defaultContent =
  '<style>body{font-family:sans-serif;padding:24px} h1{font-size:22px} table{width:100%;border-collapse:collapse} td,th{border:1px solid #999;padding:6px 10px}</style>\n' +
  '<h1>{{title}}</h1>\n' +
  '<p>姓名：{{name}}</p>\n' +
  '<p>日期：{{date}}</p>\n' +
  '<p>金额：{{amount}}</p>';
// 打印模板新增/编辑表单：内容默认使用示例 HTML，状态默认启用
const form = reactive({ name: '', code: '', content: defaultContent, remark: '', status: 1 });

// 分页加载打印模板：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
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
// 表格分页变化时同步页码与每页条数并重新加载模板列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 点击查询或回车：回到第一页按当前条件重新加载模板列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 清空关键字与状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}
// 打开新增模板弹窗：重置表单为默认值并预填示例 HTML 模板
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', code: '', content: defaultContent, remark: '', status: 1 });
  modal.open = true;
}
// 打开编辑模板弹窗：将模板行数据（含 HTML 内容）回填到表单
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
// 保存打印模板：校验名称/编码/内容必填后按创建/编辑模式提交，成功后关闭弹窗并刷新列表
async function handleSave() {
  if (!form.name.trim() || !form.code.trim() || !form.content.trim()) {
    message.warning('请填写模板名称、编码和内容');
    return;
  }
  modal.saving = true;
  // 组装提交数据：名称与编码去首尾空白，HTML 内容保留原始格式，备注为空传 undefined
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    content: form.content,
    remark: form.remark.trim() || undefined,
    status: form.status,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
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
// 删除打印模板：二次确认后调用删除接口并刷新列表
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

// 打印预览状态：open 控制显隐、template 当前模板、variablesText 变量 JSON 文本、html 后端渲染结果（iframe srcdoc）、exporting 导出 PDF 中标记
const preview = reactive({
  open: false,
  template: null,
  variablesText: '{"title":"打印通知","name":"张三","date":"2026-12-30","amount":"100.00"}',
  html: '',
  exporting: false,
});
// 预览 iframe DOM 引用，浏览器打印时通过其 contentWindow 触发打印对话框
const previewFrame = ref();
// 打开打印预览弹窗：记录当前模板并清空旧渲染结果，随后立即按当前变量文本渲染预览
function openPreview(record) {
  preview.template = record;
  preview.html = '';
  preview.open = true;
  renderPreview();
}
// 渲染打印预览：校验变量 JSON 必须为普通对象，调用后端替换模板占位符得到 HTML 并写入 iframe
async function renderPreview() {
  if (!preview.template) return;
  // 解析变量 JSON：空文本按空对象处理，解析失败或结果不是普通对象时提示并中止渲染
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
    // 调用后端渲染接口，把模板中的 {{变量}} 占位符替换为变量值并返回标题与 HTML 片段
    const data = await renderPrintTemplate({ templateId: preview.template.id, variables });
    // 拼装带 UTF-8 声明的完整 HTML 文档写入 iframe srcdoc，确保打印样式与中文正常显示
    const wrap = `<!doctype html><html><head><meta charset="utf-8"><title>${data.title || ''}</title></head><body>${data.html || ''}</body></html>`;
    preview.html = wrap;
  } catch {
    preview.html = '';
  }
}
// 浏览器打印：聚焦预览 iframe 后调用其 contentWindow.print()，按当前渲染结果弹出打印对话框
function printFrame() {
  const frame = previewFrame.value;
  if (frame?.contentWindow) {
    frame.contentWindow.focus();
    frame.contentWindow.print();
  }
}
// 导出 PDF：解析变量 JSON 后调用后端 PDF 渲染接口，将返回 Blob 通过临时链接触发下载
async function exportPdf() {
  if (!preview.template) return;
  let variables = {};
  try {
    variables = preview.variablesText.trim() ? JSON.parse(preview.variablesText) : {};
  } catch {
    message.warning('变量 JSON 格式不正确');
    return;
  }
  // 解析并校验变量 JSON 通过后进入导出中状态，防止重复生成 PDF
  preview.exporting = true;
  try {
    // 请求后端按模板与变量渲染 PDF，返回二进制 Blob
    const blob = await renderPrintPdf({ templateId: preview.template.id, variables });
    // 通过临时对象 URL 自动下载 PDF，文件名使用模板编码加时间戳，随后释放对象 URL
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

// 页面挂载后加载第一页打印模板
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
