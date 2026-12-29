<template>
  <div data-testid="backup-page">
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="文件名 / 备注 / 创建人"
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
        </div>
        <div>
          <a-button v-if="can('monitor:backup:create')" type="primary" :loading="creating" data-testid="backup-create" @click="handleCreate">
            <template #icon><PlusOutlined /></template>
            创建备份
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
          <template v-if="column.key === 'sizeBytes'">{{ formatSize(record.sizeBytes) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button type="link" size="small" @click="handleDownload(record)">下载</a-button>
              <a-button v-if="can('monitor:backup:restore')" type="link" size="small" @click="handleRestore(record)">恢复</a-button>
              <a-button v-if="can('monitor:backup:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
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
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createDbBackup,
  deleteDbBackup,
  downloadDbBackup,
  getDbBackups,
  restoreDbBackup,
} from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const creating = ref(false);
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
  { title: '备份文件', dataIndex: 'fileName', key: 'fileName', width: 280, ellipsis: true },
  { title: '大小', dataIndex: 'sizeBytes', key: 'sizeBytes', width: 110 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建人', dataIndex: 'createBy', key: 'createBy', width: 100 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 190, fixed: 'right' },
];

function formatSize(bytes) {
  const value = Number(bytes) || 0;
  if (value >= 1024 * 1024) {
    return `${(value / 1024 / 1024).toFixed(2)} MB`;
  }
  if (value >= 1024) {
    return `${(value / 1024).toFixed(1)} KB`;
  }
  return `${value} B`;
}

async function loadData() {
  loading.value = true;
  try {
    const data = await getDbBackups({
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

async function handleCreate() {
  creating.value = true;
  try {
    await createDbBackup({});
    message.success('备份成功');
    pagination.current = 1;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    creating.value = false;
  }
}

async function handleDownload(record) {
  try {
    const blob = await downloadDbBackup(record.id);
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = record.fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  }
}

function handleRestore(record) {
  Modal.confirm({
    title: `确认恢复到备份「${record.fileName}」？`,
    content: '恢复会覆盖当前数据库内容，请谨慎操作。',
    okText: '恢复',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await restoreDbBackup(record.id);
        message.success('恢复成功');
        loadData();
      } catch {
        return Promise.reject(new Error('恢复失败'));
      }
    },
  });
}

function handleDelete(record) {
  Modal.confirm({
    title: `确认删除备份「${record.fileName}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteDbBackup(record.id);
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
