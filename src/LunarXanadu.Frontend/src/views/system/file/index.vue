<!--
  页面说明：文件管理页（system/file）。
  对应后端：FilesController（接口封装在 src/api/system 的 getFiles/getFileDirectories/uploadFile/downloadFile/getFilePreview/deleteFile）。
  核心流程：左侧展示由后端按相对目录聚合的多级文件目录树，点击目录节点可按该目录及其子目录筛选；
  右侧按文件名/所在目录关键字分页查询已上传文件，展示原始文件名、所在目录、扩展名、大小、MIME 类型、上传人与上传时间；
  支持单文件上传与整个文件夹上传（保留父级目录相对路径，客户端按白名单跳过不支持的类型并汇总结果）；
  点击文件名打开在线预览弹窗：图片直接展示、PDF 内嵌查看、Markdown 安全渲染、CSV/文本表格或文本展示、
  Word（doc/docx）与 Excel（xls/xlsx）服务端解析后展示文档内容或工作表、压缩包（zip/rar）展示内部目录清单；
  表格操作列支持权限控制下的文件下载（请求接口获取 Blob 后触发浏览器保存）与删除（同时清理服务器物理文件）。
-->
<template>
  <div class="file-page">
    <!-- 左侧目录树卡片：按相对目录层级展示全部文件夹并支持点击筛选，与右侧文件列表联动 -->
    <a-card class="page-card directory-card" :bordered="false">
      <div class="directory-card-header">
        <span class="directory-card-title">文件目录</span>
        <a-button
          type="text"
          size="small"
          :loading="directoryLoading"
          title="刷新目录"
          data-testid="file-directory-refresh"
          @click="loadDirectories"
        >
          <template #icon><ReloadOutlined /></template>
        </a-button>
      </div>
      <FileDirectoryTree
        :nodes="directories"
        :selected-path="query.directoryPath"
        :total-count="directoryTotalCount"
        @select="handleDirectorySelect"
      />
    </a-card>

    <div class="file-main">
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按文件名或所在目录关键字检索；上传组件与文件夹上传入口位于表格工具栏左侧并按权限显示 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="文件名或所在目录关键字"
            allow-clear
            style="width: 240px"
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
          <!-- 当前目录筛选标签：提示当前仅查看该目录及子目录文件，可点击关闭恢复全部文件 -->
          <a-tag
            v-if="query.directoryPath"
            class="directory-filter-tag"
            color="blue"
            closable
            data-testid="file-directory-filter-tag"
            @close="handleDirectorySelect('')"
          >
            当前目录：{{ query.directoryPath }}
          </a-tag>
        </div>
      </div>

      <!-- 文件列表表格：文件名可点击打开预览，所在目录展示文件夹上传保留的相对目录，操作列提供下载与删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <!-- 单文件上传入口：限制可选扩展名，隐藏默认文件列表，由 handleUpload 触发上传成功后刷新第一页 -->
          <a-upload
            v-if="can('system:file:upload')"
            :show-upload-list="false"
            :custom-request="handleUpload"
            :disabled="folderUploading"
            :accept="UPLOAD_ACCEPT"
          >
            <a-button type="primary" :disabled="folderUploading" data-testid="file-upload-trigger">
              <template #icon><UploadOutlined /></template>
              上传文件
            </a-button>
          </a-upload>
          <!-- 文件夹上传入口：选择整个文件夹后按白名单筛选并逐文件上传，保留相对目录信息（次要按钮，与单文件上传区分主次） -->
          <a-button
            v-if="can('system:file:upload')"
            :loading="folderUploading"
            data-testid="file-folder-upload-trigger"
            @click="triggerFolderSelect"
          >
            <template #icon><FolderOpenOutlined /></template>
            {{ folderUploading ? `上传中 ${folderProgress.done}/${folderProgress.total}` : '上传文件夹' }}
          </a-button>
          <!-- 隐藏的目录选择输入框：webkitdirectory 让浏览器选择整个文件夹并携带 webkitRelativePath -->
          <input
            ref="folderInputRef"
            class="hidden-folder-input"
            type="file"
            webkitdirectory
            multiple
            data-testid="file-folder-input"
            @change="handleFolderChange"
          />
        </template>
        <template #bodyCell="{ column, record }">
          <!-- 原始文件名列：点击文件名按类型打开在线查看弹窗 -->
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
          <!-- 所在目录列：展示文件夹上传时保留的父级目录相对路径，单文件上传显示短横线 -->
          <template v-else-if="column.key === 'relativePath'">
            <span :title="record.relativePath || ''">{{ record.relativePath || '-' }}</span>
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
    </div>

    <!-- 文件在线预览弹窗：按文件类型展示图片、PDF、Markdown、CSV、文本、Word 文档、Excel 工作表或压缩包目录 -->
    <a-modal
      v-model:open="preview.open"
      :title="previewTitle"
      width="1100px"
      :footer="null"
      destroy-on-close
      wrap-class-name="lx-form-modal"
      @cancel="handlePreviewCancel"
    >
      <a-spin :spinning="preview.loading">
        <a-alert v-if="preview.error" type="warning" show-icon :message="preview.error" />
        <template v-else>
          <!-- 内容截断提示：文件过大或条目过多时仅展示前部分内容，完整内容提示下载 -->
          <a-alert
            v-if="preview.truncated"
            class="file-preview-truncated"
            type="info"
            show-icon
            message="文件内容较长，当前仅展示前部分内容，完整内容请下载查看"
          />
          <template v-if="preview.kind === 'image'">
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
          <template v-else-if="preview.kind === 'html'">
            <div
              v-if="preview.html"
              class="file-preview-doc"
              data-testid="file-preview-doc"
              v-html="preview.html"
            ></div>
            <a-empty v-else description="文档内容为空" />
          </template>
          <template v-else-if="preview.kind === 'csv'">
            <div v-if="preview.csvRows.length" class="file-preview-scroll" data-testid="file-preview-csv">
              <table class="file-preview-table">
                <tbody>
                  <tr v-for="(row, rowIndex) in preview.csvRows" :key="rowIndex">
                    <td v-for="(cell, cellIndex) in row" :key="cellIndex">{{ cell }}</td>
                    <td v-if="!row.length">-</td>
                  </tr>
                </tbody>
              </table>
            </div>
            <a-empty v-else description="CSV 内容为空" />
          </template>
          <template v-else-if="preview.kind === 'sheets'">
            <a-tabs
              v-if="preview.sheets.length"
              v-model:activeKey="preview.activeSheet"
              size="small"
              data-testid="file-preview-sheets"
            >
              <a-tab-pane v-for="(sheet, sheetIndex) in preview.sheets" :key="String(sheetIndex)" :tab="sheet.name">
                <div class="file-preview-scroll">
                  <table v-if="sheet.rows.length" class="file-preview-table">
                    <tbody>
                      <tr v-for="(row, rowIndex) in sheet.rows" :key="rowIndex">
                        <td v-for="(cell, cellIndex) in row" :key="cellIndex">{{ cell }}</td>
                        <td v-if="!row.length">-</td>
                      </tr>
                    </tbody>
                  </table>
                  <a-empty v-else description="工作表内容为空" />
                </div>
              </a-tab-pane>
            </a-tabs>
            <a-empty v-else description="工作簿内容为空" />
          </template>
          <template v-else-if="preview.kind === 'archive'">
            <div v-if="preview.entries.length" class="file-preview-scroll" data-testid="file-preview-archive">
              <div class="file-preview-archive-summary">{{ archiveSummary }}</div>
              <table class="file-preview-table file-preview-archive-table">
                <thead>
                  <tr>
                    <th>名称</th>
                    <th style="width: 90px">类型</th>
                    <th style="width: 120px">大小</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="(entry, entryIndex) in preview.entries" :key="entryIndex">
                    <td>{{ entry.name }}</td>
                    <td>{{ entry.isDirectory ? '目录' : '文件' }}</td>
                    <td>{{ entry.isDirectory ? '-' : formatSize(entry.size) }}</td>
                  </tr>
                </tbody>
              </table>
            </div>
            <a-empty v-else description="压缩包为空" />
          </template>
          <template v-else>
            <pre v-if="preview.text" class="file-preview-text" data-testid="file-preview-text">{{ preview.text }}</pre>
            <a-empty v-else description="文件内容为空" />
          </template>
        </template>
      </a-spin>
      <div v-if="preview.record && !preview.loading" class="file-preview-footer">
        <a-button v-if="preview.objectUrl && ['image', 'pdf'].includes(preview.kind)" @click="openPreviewInNewWindow">
          在新窗口打开
        </a-button>
        <a-button @click="handleDownload(preview.record)">下载文件</a-button>
        <a-button type="primary" @click="closePreview">关闭</a-button>
      </div>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、接口调用、文件夹上传与文件在线预览方法 =====
import { computed, onBeforeUnmount, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { FolderOpenOutlined, ReloadOutlined, SearchOutlined, UploadOutlined } from '@ant-design/icons-vue';
import { deleteFile, downloadFile, getFileDirectories, getFilePreview, getFiles, uploadFile } from '../../../api/system';
import FileDirectoryTree from '../../../components/FileDirectoryTree.vue';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { renderMarkdown } from '../../../utils/markdown';
import {
  ALLOWED_UPLOAD_EXTENSIONS,
  IMAGE_MIME_MAP,
  UPLOAD_ACCEPT,
  parseCsv,
  resolvePreviewKind,
} from '../../../utils/filePreview';

const userStore = useUserStore();
// 权限判断工具：上传/下载/删除分别校验 system:file:upload/list/delete
const can = (code) => userStore.hasPermission(code);

// 文件列表加载中标志
const loading = ref(false);
// 当前页文件列表数据
const rows = ref([]);
// 目录树加载中标志
const directoryLoading = ref(false);
// 目录树顶级节点集合（children 递归嵌套下级目录）
const directories = ref([]);
// 全部未删除文件总数，用于“全部文件”根节点计数
const directoryTotalCount = ref(0);
// 文件查询条件：keyword 按原始文件名或所在目录模糊搜索，directoryPath 为当前选中的目录层级筛选（空表示全部目录）
const query = reactive({ keyword: '', directoryPath: '' });
// 文件列表分页参数：当前页、每页条数、总条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 文件列表表头定义：原始文件名、所在目录、扩展名、大小、类型、上传人、上传时间与操作列
const columns = [
  { title: '原始文件名', dataIndex: 'originalName', key: 'originalName', width: 240, ellipsis: true },
  { title: '所在目录', dataIndex: 'relativePath', key: 'relativePath', width: 190, ellipsis: true },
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

// 分页加载文件列表：携带当前页、关键字与目录路径，回填列表与总条数
async function loadData() {
  loading.value = true;
  try {
    const data = await getFiles({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      directoryPath: query.directoryPath || undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 加载多级文件目录树：后端按全部未删除文件的相对目录聚合出层级目录与累计文件数
async function loadDirectories() {
  directoryLoading.value = true;
  try {
    const data = await getFileDirectories();
    directories.value = Array.isArray(data?.directories) ? data.directories : [];
    directoryTotalCount.value = data?.totalFileCount || 0;
  } catch {
    // 错误提示由拦截器处理，保留上一次目录树展示避免界面空白。
  } finally {
    directoryLoading.value = false;
  }
}

// 点击目录树节点：更新当前目录筛选路径并回到第一页重新查询文件列表
function handleDirectorySelect(path) {
  const nextPath = path || '';
  if (query.directoryPath === nextPath) {
    return;
  }
  query.directoryPath = nextPath;
  pagination.current = 1;
  loadData();
}

// 文件表格分页变化：同步页码/每页条数并重新拉取列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按关键字查询
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置查询：清空关键字与目录筛选并回到第一页刷新列表
function handleReset() {
  query.keyword = '';
  query.directoryPath = '';
  pagination.current = 1;
  loadData();
}

// 单文件上传自定义请求：把选中的 File 提交给后端，成功后回调 onSuccess 并切到第一页刷新列表与目录树；
// 失败时回调 onError，由拦截器统一提示错误
async function handleUpload(options) {
  try {
    await uploadFile(options.file);
    message.success('上传成功');
    options.onSuccess?.('ok');
    pagination.current = 1;
    loadData();
    loadDirectories();
  } catch (error) {
    options.onError?.(error);
  }
}

// ===== 文件夹上传：选择整个文件夹后按白名单过滤，并逐个提交文件及其父级相对目录 =====
// 隐藏目录选择输入框引用
const folderInputRef = ref(null);
// 文件夹上传中标志，用于禁用单文件上传入口并展示上传进度
const folderUploading = ref(false);
// 文件夹上传进度：done 已处理文件数，total 本次待上传文件总数
const folderProgress = reactive({ done: 0, total: 0 });

// 点击上传文件夹按钮触发隐藏的 webkitdirectory 文件选择框
function triggerFolderSelect() {
  if (folderUploading.value) {
    return;
  }
  folderInputRef.value?.click();
}

// 提取文件名小写扩展名：无扩展名或点位于开头（如 .env）时返回空字符串，交由白名单过滤
function getFileExtension(fileName) {
  const name = String(fileName || '');
  const dotIndex = name.lastIndexOf('.');
  return dotIndex > 0 ? name.slice(dotIndex).toLowerCase() : '';
}

// 从浏览器提供的 webkitRelativePath 中截取父级目录相对路径（去掉最后的文件名部分）
function extractRelativeDir(file) {
  const relative = String(file.webkitRelativePath || '').replace(/\\/g, '/');
  const segments = relative.split('/').filter(Boolean);
  segments.pop();
  return segments.join('/');
}

// 文件夹选择变更处理：重置输入框以允许重复选择同一目录，过滤不支持扩展名后逐个上传并汇总成功/跳过/失败数量
async function handleFolderChange(event) {
  const input = event.target;
  const selectedFiles = Array.from(input.files || []);
  input.value = '';
  if (!selectedFiles.length) {
    return;
  }

  const allowedExtensions = new Set(ALLOWED_UPLOAD_EXTENSIONS);
  const pendingFiles = [];
  let skippedCount = 0;
  for (const file of selectedFiles) {
    if (!allowedExtensions.has(getFileExtension(file.name))) {
      skippedCount += 1;
      continue;
    }
    pendingFiles.push(file);
  }

  if (!pendingFiles.length) {
    message.warning(`所选文件夹中没有可上传的文件，已跳过 ${skippedCount} 个不支持的文件`);
    return;
  }

  folderUploading.value = true;
  folderProgress.done = 0;
  folderProgress.total = pendingFiles.length;
  let successCount = 0;
  let failedCount = 0;

  try {
    // 逐个上传以避免瞬间并发大量请求压垮服务，同时每个文件独立捕获失败，保证其余文件继续上传
    for (const file of pendingFiles) {
      try {
        await uploadFile(file, extractRelativeDir(file));
        successCount += 1;
      } catch {
        failedCount += 1;
      }
      folderProgress.done += 1;
    }
  } finally {
    folderUploading.value = false;
  }

  const summaryParts = [`成功 ${successCount} 个`];
  if (skippedCount > 0) {
    summaryParts.push(`跳过不支持的类型 ${skippedCount} 个`);
  }
  if (failedCount > 0) {
    summaryParts.push(`失败 ${failedCount} 个`);
  }
  const summary = `文件夹上传完成：${summaryParts.join('，')}`;
  if (failedCount > 0 || successCount === 0) {
    message.warning(summary);
  } else {
    message.success(summary);
  }

  if (successCount > 0) {
    pagination.current = 1;
    await loadData();
    // 文件夹上传可能新增多级目录，同步刷新左侧目录树与累计文件计数
    await loadDirectories();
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
        // 删除目录中最后一个文件后该目录会从树中消失，需同步刷新目录树与计数
        loadDirectories();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// ===== 文件在线预览：前端直接渲染图片/PDF/Markdown/CSV/文本，服务端解析 Word/Excel/压缩包 =====
// 预览弹窗状态：open 显隐、loading 加载中、record 当前文件、kind 预览类型、objectUrl 图片/PDF 对象地址、
// html 文档 HTML、text 纯文本、markdownHtml Markdown 渲染结果、csvRows CSV 表格、sheets Excel 工作表、
// entries 压缩包条目、truncated 内容截断标记、error 失败提示、activeSheet 当前激活工作表索引
const preview = reactive({
  open: false,
  loading: false,
  record: null,
  kind: 'text',
  objectUrl: '',
  html: '',
  text: '',
  markdownHtml: '',
  csvRows: [],
  sheets: [],
  entries: [],
  truncated: false,
  error: '',
  activeSheet: '0',
});

// 预览弹窗标题：优先展示「相对目录/文件名」，让文件夹上传的文件来源更清晰
const previewTitle = computed(() => {
  const record = preview.record;
  if (!record) {
    return '文件预览';
  }
  const dir = record.relativePath ? `${record.relativePath}/` : '';
  return `${dir}${record.originalName || '文件预览'}`;
});

// 压缩包摘要：统计目录与文件条目数量，便于快速了解压缩包规模
const archiveSummary = computed(() => {
  const directoryCount = preview.entries.filter((entry) => entry.isDirectory).length;
  const fileCount = preview.entries.length - directoryCount;
  return `共 ${preview.entries.length} 个条目（目录 ${directoryCount} 个，文件 ${fileCount} 个）`;
});

// 释放当前预览生成的 Blob 对象 URL，避免切换文件或关闭弹窗后内存泄漏
function releasePreviewUrl() {
  if (preview.objectUrl) {
    window.URL.revokeObjectURL(preview.objectUrl);
    preview.objectUrl = '';
  }
}

// 重置预览内容状态：每次打开新文件前清空旧内容，避免短暂闪现上一个文件的预览结果
function resetPreviewContent(record) {
  releasePreviewUrl();
  preview.record = record;
  preview.kind = 'text';
  preview.html = '';
  preview.text = '';
  preview.markdownHtml = '';
  preview.csvRows = [];
  preview.sheets = [];
  preview.entries = [];
  preview.truncated = false;
  preview.error = '';
  preview.activeSheet = '0';
}

// 打开文件预览：结构化类型调用服务端解析接口，其余类型下载原始 Blob 后在前端按类型渲染
async function openPreview(record) {
  if (!record?.id) {
    return;
  }
  resetPreviewContent(record);
  preview.open = true;
  preview.loading = true;
  const extension = String(record.extension || '').toLowerCase();
  const kind = resolvePreviewKind(extension);

  try {
    if (kind === 'structured') {
      // Word/Excel/压缩包：调用服务端解析接口获取结构化内容（已做访问权限复核与内容转义）
      const data = await getFilePreview(record.id);
      preview.kind = data?.kind || 'text';
      preview.html = data?.html || '';
      preview.text = data?.text || '';
      preview.sheets = Array.isArray(data?.sheets) ? data.sheets : [];
      preview.entries = Array.isArray(data?.entries) ? data.entries : [];
      preview.truncated = Boolean(data?.truncated);
      return;
    }

    const blob = await downloadFile(record.id);
    if (kind === 'image') {
      preview.kind = 'image';
      const typedBlob = new Blob([blob], { type: IMAGE_MIME_MAP[extension] || 'application/octet-stream' });
      preview.objectUrl = window.URL.createObjectURL(typedBlob);
    } else if (kind === 'pdf') {
      preview.kind = 'pdf';
      const typedBlob = new Blob([blob], { type: 'application/pdf' });
      preview.objectUrl = window.URL.createObjectURL(typedBlob);
    } else if (kind === 'markdown') {
      preview.kind = 'markdown';
      preview.markdownHtml = renderMarkdown(await blob.text());
    } else if (kind === 'csv') {
      preview.kind = 'csv';
      const parsed = parseCsv(await blob.text());
      preview.csvRows = parsed.rows;
      preview.truncated = parsed.truncated;
    } else {
      preview.kind = 'text';
      preview.text = await blob.text();
    }
  } catch {
    // 服务端错误已由拦截器弹出提示；弹窗内保留可读失败说明，用户仍可直接下载文件
    preview.error = '文件在线预览失败，可尝试下载文件后使用本地应用查看';
  } finally {
    preview.loading = false;
  }
}

// 在新窗口打开当前图片/PDF 的 Blob 对象 URL，便于更大画布查看
function openPreviewInNewWindow() {
  if (!preview.objectUrl) {
    return;
  }
  window.open(preview.objectUrl, '_blank', 'noopener,noreferrer');
}

// 弹窗关闭（点击遮罩/关闭按钮）时释放对象 URL，保证下一次打开不会残留旧地址
function handlePreviewCancel() {
  releasePreviewUrl();
}

// 点击弹窗底部关闭按钮：先释放预览对象 URL 再关闭弹窗，避免 Blob 内存泄漏
function closePreview() {
  releasePreviewUrl();
  preview.open = false;
}

// 页面首次挂载时并行加载第一页文件列表与左侧目录树
onMounted(() => {
  loadData();
  loadDirectories();
});
// 页面卸载时释放可能仍存在的预览对象 URL，避免路由切换后内存泄漏
onBeforeUnmount(releasePreviewUrl);
</script>

<style scoped>
/* 页面两栏布局：左侧目录树固定宽度，右侧文件列表自适应占满剩余空间 */
.file-page {
  display: flex;
  align-items: flex-start;
  gap: 16px;
}
.directory-card {
  width: 240px;
  flex: 0 0 240px;
}
.directory-card :deep(.ant-card-body) {
  padding: 12px;
}
/* 目录卡片标题栏：左侧标题、右侧刷新按钮 */
.directory-card-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 8px;
  padding: 0 2px;
}
.directory-card-title {
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
  font-size: 14px;
  font-weight: 600;
}
/* 目录树滚动区域：目录较多时在卡片内独立滚动，避免撑长整个页面 */
.directory-card :deep(.file-directory-tree) {
  max-height: calc(100vh - 240px);
  overflow-y: auto;
  padding-right: 2px;
}
/* 右侧文件列表容器：min-width 为 0 防止表格宽列撑破弹性布局 */
.file-main {
  flex: 1;
  min-width: 0;
}
/* 当前目录筛选标签：过长目录路径省略显示，悬浮可查看完整路径 */
.directory-filter-tag {
  max-width: 320px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  vertical-align: middle;
}
/* 移动端/窄屏：目录树改为上方横向铺满，避免挤压文件表格操作区 */
@media (max-width: 768px) {
  .file-page {
    flex-direction: column;
    align-items: stretch;
  }
  .directory-card {
    width: 100%;
    flex-basis: auto;
  }
  /* 手机端文件列表容器撑满整行并允许内部表格横向滚动，避免最大内容宽度撑出页面 */
  .file-main {
    width: 100%;
    min-width: 0;
  }
  .directory-card :deep(.file-directory-tree) {
    max-height: 220px;
  }
  .directory-filter-tag {
    max-width: 100%;
  }
}
/* 隐藏文件夹选择输入框：由「上传文件夹」按钮点击触发 */
.hidden-folder-input {
  display: none;
}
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
/* 预览截断提示与内容之间保持统一间距 */
.file-preview-truncated {
  margin-bottom: 12px;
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
/* Word 文档预览：只读排版，保留标题/段落/列表/表格样式并支持滚动 */
.file-preview-doc {
  max-height: 68vh;
  overflow: auto;
  padding: 16px 20px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-card-bg, #fff);
  line-height: 1.75;
  word-break: break-word;
  white-space: pre-wrap;
}
.file-preview-doc :deep(h1),
.file-preview-doc :deep(h2),
.file-preview-doc :deep(h3),
.file-preview-doc :deep(h4),
.file-preview-doc :deep(h5),
.file-preview-doc :deep(h6) {
  margin: 14px 0 8px;
  font-weight: 600;
  line-height: 1.4;
}
.file-preview-doc :deep(h1) {
  font-size: 22px;
}
.file-preview-doc :deep(h2) {
  font-size: 19px;
}
.file-preview-doc :deep(h3) {
  font-size: 17px;
}
.file-preview-doc :deep(p) {
  margin: 0 0 8px;
}
.file-preview-doc :deep(.doc-list-item) {
  padding-left: 8px;
}
.file-preview-doc :deep(.doc-empty) {
  margin: 0;
  min-height: 8px;
}
.file-preview-doc :deep(.doc-table) {
  width: 100%;
  margin: 8px 0 12px;
  border-collapse: collapse;
}
.file-preview-doc :deep(.doc-table td) {
  padding: 6px 10px;
  border: 1px solid var(--lx-border, #d9d9d9);
  vertical-align: top;
}
/* 电子表格/CSV/压缩包通用滚动容器与只读表格样式 */
.file-preview-scroll {
  max-height: 68vh;
  overflow: auto;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-card-bg, #fff);
}
.file-preview-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 13px;
}
.file-preview-table th,
.file-preview-table td {
  padding: 6px 10px;
  border: 1px solid var(--lx-border, #f0f0f0);
  text-align: left;
  vertical-align: top;
  white-space: pre-wrap;
  word-break: break-word;
}
.file-preview-table th {
  position: sticky;
  top: 0;
  z-index: 1;
  background: var(--lx-canvas-bg, #fafafa);
  font-weight: 600;
}
/* 电子表格与 CSV 首行按表头视觉突出，便于快速阅读数据 */
.file-preview-table tbody tr:first-child td {
  background: var(--lx-canvas-bg, #fafafa);
  font-weight: 600;
}
/* 压缩包摘要条：位于条目表格上方，展示条目统计 */
.file-preview-archive-summary {
  padding: 8px 12px;
  border-bottom: 1px solid var(--lx-border, #f0f0f0);
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 13px;
}
/* 压缩包表格首行是真实表头，不再对第一行数据加粗 */
.file-preview-archive-table tbody tr:first-child td {
  background: transparent;
  font-weight: 400;
}
/* 预览弹窗底部操作区：按钮右对齐并保留统一间距 */
.file-preview-footer {
  display: flex;
  justify-content: flex-end;
  gap: 12px;
  margin-top: 16px;
}
</style>
