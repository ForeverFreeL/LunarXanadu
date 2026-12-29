<template>
  <div>
    <a-card class="page-card" :bordered="false">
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
        <div>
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
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'size'">
            {{ formatSize(record.size) }}
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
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
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined, UploadOutlined } from '@ant-design/icons-vue';
import { deleteFile, downloadFile, getFiles, uploadFile } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '' });
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

const columns = [
  { title: '原始文件名', dataIndex: 'originalName', key: 'originalName', ellipsis: true },
  { title: '扩展名', dataIndex: 'extension', key: 'extension', width: 90 },
  { title: '大小', dataIndex: 'size', key: 'size', width: 110 },
  { title: '类型', dataIndex: 'contentType', key: 'contentType', width: 150, ellipsis: true },
  { title: '上传人', dataIndex: 'createBy', key: 'createBy', width: 120 },
  { title: '上传时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 140, fixed: 'right' },
];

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
  pagination.current = 1;
  loadData();
}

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

async function handleDownload(record) {
  try {
    const blob = await downloadFile(record.id);
    const url = window.URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = record.originalName || `file-${record.id}`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    window.URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  }
}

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

onMounted(loadData);
</script>
