<template>
  <div data-testid="event-page">
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="事件名 / 负载 / 错误"
            allow-clear
            style="width: 240px"
            @press-enter="handleSearch"
          />
          <a-input
            v-model:value="query.eventName"
            placeholder="事件名称"
            allow-clear
            style="width: 200px"
            @press-enter="handleSearch"
          />
          <a-select v-model:value="query.status" placeholder="处理结果" allow-clear style="width: 130px" :options="statusOptions" />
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
        :scroll="{ x: 1150 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'payload'">
            <a-tooltip :title="record.payload">
              <span>{{ record.payload || '-' }}</span>
            </a-tooltip>
          </template>
          <template v-else-if="column.key === 'error'">
            <a-tooltip v-if="record.error" :title="record.error">
              <span class="event-error">{{ record.error }}</span>
            </a-tooltip>
            <span v-else>-</span>
          </template>
          <template v-else-if="column.key === 'occurredAt'">{{ formatTime(record.occurredAt) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { getDomainEvents } from '../../../api/operations';
import { formatTime } from '../../../utils/format';

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', eventName: '', status: undefined });
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
const statusOptions = [
  { value: 1, label: '成功' },
  { value: 0, label: '失败' },
];
const columns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '事件名称', dataIndex: 'eventName', key: 'eventName', width: 220 },
  { title: '结果', dataIndex: 'status', key: 'status', width: 80 },
  { title: '事件负载', dataIndex: 'payload', key: 'payload', width: 320, ellipsis: true },
  { title: '错误信息', dataIndex: 'error', key: 'error', width: 200, ellipsis: true },
  { title: '发生时间', dataIndex: 'occurredAt', key: 'occurredAt', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
];

async function loadData() {
  loading.value = true;
  try {
    const data = await getDomainEvents({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      eventName: query.eventName || undefined,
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
  query.eventName = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

onMounted(loadData);
</script>

<style scoped>
.event-error {
  color: #ff4d4f;
}
</style>
