<template>
  <div data-testid="archive-page">
    <a-card class="page-card" :bordered="false" title="新增日志归档">
      <a-form layout="inline" :model="form" @finish="handleArchive">
        <a-form-item label="日志类型">
          <a-select v-model:value="form.logType" :options="logTypeOptions" style="width: 160px" data-testid="archive-type" />
        </a-form-item>
        <a-form-item label="归档多少天前">
          <a-input-number v-model:value="form.beforeDays" :min="0" :max="3650" style="width: 140px" data-testid="archive-days" />
        </a-form-item>
        <a-form-item>
          <a-button type="primary" :loading="archiving" data-testid="archive-create" @click="handleArchive">
            开始归档
          </a-button>
        </a-form-item>
      </a-form>
      <div class="archive-tip">归档会把指定时间之前的日志写入 JSON 文件并从数据库删除，文件可在下方列表下载。</div>
    </a-card>

    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="文件名 / 创建人"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select v-model:value="query.logType" placeholder="日志类型" allow-clear style="width: 140px" :options="logTypeOptions" />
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

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1100 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'logType'">
            <a-tag :color="record.logType === 'login' ? 'blue' : 'purple'">
              {{ record.logType === 'login' ? '登录日志' : '操作日志' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'minTime'">{{ formatTime(record.minTime) }}</template>
          <template v-else-if="column.key === 'maxTime'">{{ formatTime(record.maxTime) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <a-button type="link" size="small" :loading="downloadingId === record.id" @click="handleDownload(record)">
              下载
            </a-button>
          </template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { archiveLogs, downloadLogArchive, getLogArchives } from '../../../api/operations';
import { formatTime } from '../../../utils/format';

const logTypeOptions = [
  { value: 'login', label: '登录日志' },
  { value: 'operation', label: '操作日志' },
];

const form = reactive({ logType: 'login', beforeDays: 0 });
const archiving = ref(false);
const loading = ref(false);
const rows = ref([]);
const downloadingId = ref(null);
const query = reactive({ keyword: '', logType: undefined });
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
const columns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '日志类型', dataIndex: 'logType', key: 'logType', width: 110 },
  { title: '文件名', dataIndex: 'fileName', key: 'fileName', width: 280, ellipsis: true },
  { title: '记录数', dataIndex: 'recordCount', key: 'recordCount', width: 90 },
  { title: '最早时间', dataIndex: 'minTime', key: 'minTime', width: 165 },
  { title: '最晚时间', dataIndex: 'maxTime', key: 'maxTime', width: 165 },
  { title: '创建人', dataIndex: 'createBy', key: 'createBy', width: 100 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 90, fixed: 'right' },
];

async function loadData() {
  loading.value = true;
  try {
    const data = await getLogArchives({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      logType: query.logType || undefined,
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
  query.logType = undefined;
  pagination.current = 1;
  loadData();
}

async function handleArchive() {
  archiving.value = true;
  try {
    const data = await archiveLogs({ logType: form.logType, beforeDays: form.beforeDays });
    message.success(`归档成功，共 ${data.recordCount} 条记录`);
    pagination.current = 1;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    archiving.value = false;
  }
}

async function handleDownload(record) {
  downloadingId.value = record.id;
  try {
    const blob = await downloadLogArchive(record.id);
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
  } finally {
    downloadingId.value = null;
  }
}

onMounted(loadData);
</script>

<style scoped>
.archive-tip {
  margin-top: 12px;
  font-size: 12px;
  color: var(--lx-text-secondary);
}
</style>
