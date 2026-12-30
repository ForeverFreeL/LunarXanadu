<!--
  页面说明：文件管理页（system/file）。
  对应后端：FilesController（接口封装在 src/api/system 的 getFiles/uploadFile/downloadFile/deleteFile）。
  核心流程：按文件名关键字分页查询已上传文件，展示原始文件名、扩展名、大小、MIME 类型、上传人与上传时间；
  通过上传按钮选择文件直接调用上传接口（自定义请求，关闭默认上传列表）；表格操作列支持权限控制下的
  文件下载（请求接口获取 Blob 后触发浏览器保存）与删除（会同时移除服务器物理文件）。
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

      <!-- 文件列表表格：大小列格式化为 B/KB/MB，时间列统一格式化；操作列提供下载与删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <!-- 上传入口：限制可选扩展名，隐藏默认文件列表，由 handleUpload 触发上传成功后刷新第一页 -->
          <a-upload
            v-if="can('system:file:upload')"
            :show-upload-list="false"
            :custom-request="handleUpload"
            accept=".jpg,.jpeg,.png,.gif,.webp,.pdf,.doc,.docx,.xls,.xlsx,.txt,.csv,.zip,.rar"
          >
            <a-button type="primary">
              <template #icon><UploadOutlined /></template>
              上传文件
            </a-button>
          </a-upload>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'size'">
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
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined, UploadOutlined } from '@ant-design/icons-vue';
import { deleteFile, downloadFile, getFiles, uploadFile } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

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

// 页面首次挂载时加载第一页文件列表
onMounted(loadData);
</script>
