<!--
  页面说明：文件管理页（system/file）。
  对应后端：FilesController（接口封装在 src/api/system 的 getFiles/uploadFile/downloadFile/deleteFile）。
  核心流程：按文件名关键字分页查询已上传文件，展示原始文件名、扩展名、大小、MIME 类型、上传人与上传时间；
  通过上传按钮选择文件直接调用上传接口（自定义请求，关闭默认上传列表，支持图片/PDF/Office/文本/CSV/Markdown/压缩包）；
  点击文件名打开预览弹窗：图片直接展示、PDF 内嵌查看、Markdown 安全渲染、文本/CSV 文本展示，其余类型提供
  新窗口打开与下载；表格操作列支持权限控制下的文件下载（请求接口获取 Blob 后触发浏览器保存）与删除。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按文件名关键字检索；上传组件位于表格工具栏左侧并通过 custom-request 接管上传逻辑、按权限显示 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="文件名关键字"
            allow-clear
            style="width: 230px"
            @press-enter="handleSearch"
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

      <!-- 文件列表表格：文件名可点击打开预览，大小列格式化为 B/KB/MB，时间列统一格式化；操作列提供下载与删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <!-- 上传入口：限制可选扩展名（包含 Markdown .md），隐藏默认文件列表，由 handleUpload 触发上传成功后刷新第一页 -->
          <a-upload
            v-if="can('system:file:upload')"
            :show-upload-list="false"
            :custom-request="handleUpload"
            accept=".jpg,.jpeg,.png,.gif,.webp,.pdf,.doc,.docx,.xls,.xlsx,.txt,.csv,.md,.zip,.rar"
          >
            <a-button type="primary" data-testid="file-upload-trigger">
              <template #icon><UploadOutlined /></template>
              上传文件
            </a-button>
          </a-upload>
        </template>
        <template #bodyCell="{ column, record }">
          <!-- 原始文件名列：点击文件名打开在线查看弹窗（图片/PDF/Markdown/文本等按类型渲染） -->
          <template v-if="column.key === 'originalName'">
            <a-button
              type="link"
              size="small"
              class="file-name-link"
              :title="record.originalName"
              data-testid="file-open"
              @click="openPreview(record)"
            >
              {{ record.originalName }}
            </a-button>
          </template>
          <template v-else-if="column.key === 'size'">
            {{ formatSize(record.size) }}
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <!-- 操作列：下载需 system:file:list 权限，删除需 system:file:delete 权限 -->
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:file:list')" type="link" size="small" @click="handleDownload(record)">
                下载
              </a-button>
              <a-button v-if="can('system:file:delete')" type="link" size="small" danger @click="handleDelete(record)">
                删除
              </a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 文件在线预览弹窗：按扩展名渲染图片、PDF、Markdown、文本，其他类型提供新窗口打开与下载 -->
    <a-modal
      v-model:open="preview.open"
      :title="preview.record?.originalName || '文件预览'"
      width="1000px"
      :footer="null"
      destroy-on-close
      wrap-class-name="lx-form-modal"
      @cancel="handlePreviewCancel"
    >
      <a-spin :spinning="preview.loading">
        <a-alert v-if="preview.error" type="warning" show-icon :message="preview.error" />
        <template v-else-if="preview.kind === 'image'">
          <div class="file-preview-center" data-testid="file-preview-image-wrap">
            <img :src="preview.objectUrl" :alt="preview.record?.originalName || '图片预览'" class="file-preview-image" />
          </div>
        </template>
        <template v-else-if="preview.kind === 'pdf'">
          <iframe :src="preview.objectUrl" class="file-preview-pdf" title="PDF 预览" data-testid="file-preview-pdf" />
        </template>
        <template v-else-if="preview.kind === 'markdown'">
          <div class="file-preview-markdown" data-testid="file-preview-markdown" v-html="preview.markdownHtml"></div>
        </template>
        <template v-else-if="preview.kind === 'text'">
          <pre class="file-preview-text" data-testid="file-preview-text">{{ preview.text }}</pre>
        </template>
        <template v-else>
          <a-result
            status="info"
            title="当前文件类型不支持内嵌预览"
            :sub-title="`文件「${preview.record?.originalName || ''}」可在新窗口打开或下载后使用本地应用查看`"
          >
            <template #extra>
              <a-button v-if="preview.objectUrl" type="primary" @click="openPreviewInNewWindow">在新窗口打开</a-button>
            </template>
          </a-result>
        </template>
      </a-spin>
      <div v-if="preview.record && !preview.loading" class="file-preview-footer">
        <a-button v-if="preview.objectUrl && !['image', 'pdf', 'markdown', 'text'].includes(preview.kind)" @click="openPreviewInNewWindow">
          在新窗口打开
        </a-button>
        <a-button @click="handleDownload(preview.record)">下载文件</a-button>
        <a-button type="primary" @click="closePreview">关闭</a-button>
      </div>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onBeforeUnmount, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined, UploadOutlined } from '@ant-design/icons-vue';
import { deleteFile, downloadFile, getFiles, uploadFile } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { renderMarkdown } from '../../../utils/markdown';

const userStore = useUserStore();
// 权限判断工具：上传/下载/删除分别校验 system:file:upload/list/delete
const can = (code) => userStore.hasPermission(code);

// 文件列表加载中标志
const loading = ref(false);
// 当前页文件列表数据
const rows = ref([]);
// 文件查询条件：keyword 按原始文件名模糊搜索
const query = reactive({ keyword: '' });
// 文件列表分页参数：当前页、每页条数、总条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 文件列表表头定义：原始文件名、扩展名、大小、MIME 类型、上传人、上传时间与操作列
const columns = [
  { title: '原始文件名', dataIndex: 'originalName', key: 'originalName', ellipsis: true },
  { title: '扩展名', dataIndex: 'extension', key: 'extension', width: 90 },
  { title: '大小', dataIndex: 'size', key: 'size', width: 110 },
  { title: '类型', dataIndex: 'contentType', key: 'contentType', width: 150, ellipsis: true },
  { title: '上传人', dataIndex: 'createBy', key: 'createBy', width: 120 },
  { title: '上传时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 140, fixed: 'right' },
];

// 将后端返回的字节数格式化为易读单位：小于 1KB 显示 B，小于 1MB 显示 KB（保留 1 位小数），否则显示 MB（保留 2 位小数）
function formatSize(size) {
  if (size === null || size === undefined) {
    return '-';
  }
  if (size < 1024) {
    return `${size} B`;
  }
  if (size < 1024 * 1024) {
    return `${(size / 1024).toFixed(1)} KB`;
  }
  return `${(size / 1024 / 1024).toFixed(2)} MB`;
}

// 分页加载文件列表：携带当前页与文件名关键字，回填列表与总条数
async function loadData() {
  loading.value = true;
  try {
    const data = await getFiles({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 文件表格分页变化：同步页码/每页条数并重新拉取列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按文件名关键字查询
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置查询：清空文件名关键字并回到第一页刷新列表
function handleReset() {
  query.keyword = '';
  pagination.current = 1;
  loadData();
}

// a-upload 自定义上传请求：把选中的 File 提交给后端，成功后回调 onSuccess 并切到第一页刷新列表；
// 失败时回调 onError，由拦截器统一提示错误
async function handleUpload(options) {
  try {
    await uploadFile(options.file);
    message.success('上传成功');
    options.onSuccess?.('ok');
    pagination.current = 1;
    loadData();
  } catch (error) {
    options.onError?.(error);
  }
}

// 下载文件：请求后端拿到 Blob 后创建临时对象 URL，通过隐藏 <a> 触发浏览器另存为，并释放对象 URL
async function handleDownload(record) {
  try {
    const blob = await downloadFile(record.id);
    // 用 Blob 生成本地下载地址，文件名优先使用原始文件名，缺失时用 file-{id} 兜底
    const url = window.URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = record.originalName || `file-${record.id}`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    // 下载触发后释放 Blob URL，避免内存泄漏
    window.URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 删除文件：二次确认（提示会同时删除物理文件）后调用删除接口并刷新列表，失败时保留确认框
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除文件「${record.originalName}」？`,
    content: '删除后将同时移除服务器上的物理文件。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteFile(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// ===== 文件在线预览：点击文件名按扩展名渲染图片/PDF/Markdown/文本，其他类型支持新窗口打开与下载 =====
// 图片扩展名到 MIME 映射：用于把下载得到的 Blob 重建为正确类型，确保 object URL 在图片标签中正常显示。
const IMAGE_MIME_MAP = {
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.png': 'image/png',
  '.gif': 'image/gif',
  '.webp': 'image/webp',
  '.svg': 'image/svg+xml',
};
// 纯文本扩展名集合：按文本直接展示，避免浏览器把内容当 HTML 执行。
const TEXT_EXTENSIONS = new Set(['.txt', '.csv', '.log', '.json', '.xml', '.yml', '.yaml', '.ini', '.conf', '.sql']);

// 预览弹窗状态：open 控制显隐，loading 加载中，record 当前文件，kind 预览类型，objectUrl 临时对象地址，text 文本内容，markdownHtml 渲染结果，error 失败提示
const preview = reactive({
  open: false,
  loading: false,
  record: null,
  kind: 'other',
  objectUrl: '',
  text: '',
  markdownHtml: '',
  error: '',
});

// 释放当前预览生成的 Blob 对象 URL，避免切换文件或关闭弹窗后内存泄漏。
function releasePreviewUrl() {
  if (preview.objectUrl) {
    window.URL.revokeObjectURL(preview.objectUrl);
    preview.objectUrl = '';
  }
}

// 按文件扩展名区分预览类型：图片、PDF、Markdown、文本，其余类型归为 other 由用户选择新窗口打开或下载。
function resolvePreviewKind(extension) {
  if (IMAGE_MIME_MAP[extension]) return 'image';
  if (extension === '.pdf') return 'pdf';
  if (extension === '.md') return 'markdown';
  if (TEXT_EXTENSIONS.has(extension)) return 'text';
  return 'other';
}

// 打开文件预览：请求下载接口获取 Blob 后按类型生成对象 URL 或文本/Markdown 内容，失败时展示提示并允许继续下载。
async function openPreview(record) {
  if (!record?.id) return;
  releasePreviewUrl();
  preview.record = record;
  preview.kind = 'other';
  preview.text = '';
  preview.markdownHtml = '';
  preview.error = '';
  preview.open = true;
  preview.loading = true;
  const extension = String(record.extension || '').toLowerCase();
  const kind = resolvePreviewKind(extension);
  try {
    const blob = await downloadFile(record.id);
    preview.kind = kind;
    if (kind === 'image') {
      const typedBlob = new Blob([blob], { type: IMAGE_MIME_MAP[extension] || 'application/octet-stream' });
      preview.objectUrl = window.URL.createObjectURL(typedBlob);
    } else if (kind === 'pdf') {
      const typedBlob = new Blob([blob], { type: 'application/pdf' });
      preview.objectUrl = window.URL.createObjectURL(typedBlob);
    } else if (kind === 'markdown') {
      const text = await blob.text();
      preview.markdownHtml = renderMarkdown(text);
    } else if (kind === 'text') {
      preview.text = await blob.text();
    } else {
      // 其他类型也生成对象 URL，供“在新窗口打开”交给浏览器/本地应用处理。
      preview.objectUrl = window.URL.createObjectURL(blob);
    }
  } catch {
    preview.error = '文件加载失败，请稍后重试或直接下载查看';
  } finally {
    preview.loading = false;
  }
}

// 在新窗口打开当前预览的 Blob 对象 URL：对浏览器可处理的类型直接展示，其他类型由浏览器触发下载打开。
function openPreviewInNewWindow() {
  if (!preview.objectUrl) return;
  window.open(preview.objectUrl, '_blank', 'noopener,noreferrer');
}

// 弹窗关闭（点击遮罩/关闭按钮）时释放对象 URL，保证下一次打开不会残留旧地址。
function handlePreviewCancel() {
  releasePreviewUrl();
}

// 点击弹窗底部关闭按钮：先释放预览对象 URL 再关闭弹窗，避免 Blob 内存泄漏。
function closePreview() {
  releasePreviewUrl();
  preview.open = false;
}

// 页面首次挂载时加载第一页文件列表
onMounted(loadData);
// 页面卸载时释放可能仍存在的预览对象 URL，避免路由切换后内存泄漏
onBeforeUnmount(releasePreviewUrl);
</script>

<style scoped>
/* 文件名链接：占满列宽、左对齐并自动省略超长文件名，悬浮时 title 展示完整名称 */
.file-name-link {
  max-width: 100%;
  padding: 0;
  height: auto;
  text-align: left;
}
.file-name-link :deep(span) {
  display: inline-block;
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  vertical-align: bottom;
}
/* 图片预览居中展示并限制最大高度，避免大图撑破弹窗 */
.file-preview-center {
  display: flex;
  justify-content: center;
  align-items: center;
  min-height: 240px;
  padding: 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
}
.file-preview-image {
  max-width: 100%;
  max-height: 68vh;
  object-fit: contain;
}
/* PDF 内嵌预览区：保持足够高度并占满弹窗宽度 */
.file-preview-pdf {
  width: 100%;
  height: 68vh;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-card-bg, #fff);
}
/* 纯文本预览：保留换行与等宽字体，限制高度并允许滚动 */
.file-preview-text {
  margin: 0;
  max-height: 68vh;
  overflow: auto;
  padding: 12px 14px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
  font-family: Consolas, 'Courier New', monospace;
  font-size: 13px;
  line-height: 1.6;
  white-space: pre-wrap;
  word-break: break-word;
}
/* Markdown 渲染区域：限定最大高度滚动并统一标题/代码/引用/链接排版 */
.file-preview-markdown {
  max-height: 68vh;
  overflow: auto;
  padding: 12px 16px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-card-bg, #fff);
  line-height: 1.7;
  word-break: break-word;
}
.file-preview-markdown :deep(h1),
.file-preview-markdown :deep(h2),
.file-preview-markdown :deep(h3),
.file-preview-markdown :deep(h4),
.file-preview-markdown :deep(h5),
.file-preview-markdown :deep(h6) {
  margin: 12px 0 8px;
  font-weight: 600;
}
.file-preview-markdown :deep(p) {
  margin: 0 0 10px;
}
.file-preview-markdown :deep(ul),
.file-preview-markdown :deep(ol) {
  margin: 0 0 10px;
  padding-left: 22px;
}
.file-preview-markdown :deep(blockquote) {
  margin: 0 0 10px;
  padding: 6px 12px;
  border-left: 3px solid var(--lx-primary, #1677ff);
  background: var(--lx-canvas-bg, #fafafa);
  color: var(--lx-text-secondary, #8c8c8c);
}
.file-preview-markdown :deep(code) {
  padding: 1px 5px;
  border-radius: 4px;
  background: var(--lx-canvas-bg, #f5f5f5);
  font-family: Consolas, 'Courier New', monospace;
}
.file-preview-markdown :deep(.md-code-block) {
  margin: 0 0 10px;
  padding: 10px 12px;
  overflow: auto;
  border-radius: 6px;
  background: var(--lx-canvas-bg, #f5f5f5);
}
.file-preview-markdown :deep(.md-code-block code) {
  padding: 0;
  background: transparent;
}
.file-preview-markdown :deep(a) {
  color: var(--lx-primary, #1677ff);
}
.file-preview-markdown :deep(hr) {
  margin: 12px 0;
  border: none;
  border-top: 1px solid var(--lx-border, #f0f0f0);
}
/* 预览弹窗底部操作区：按钮右对齐并保留统一间距 */
.file-preview-footer {
  display: flex;
  justify-content: flex-end;
  gap: 12px;
  margin-top: 16px;
}
</style>
