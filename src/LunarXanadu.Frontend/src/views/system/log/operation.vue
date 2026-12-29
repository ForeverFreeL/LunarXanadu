<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="账号 / 模块 / 动作 / 路径"
            allow-clear
            style="width: 230px"
            @press-enter="handleSearch"
          />
          <a-input
            v-model:value="query.module"
            placeholder="模块"
            allow-clear
            style="width: 140px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.success"
            placeholder="执行结果"
            allow-clear
            style="width: 130px"
            :options="successOptions"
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
        <div class="log-actions">
          <a-button v-if="can('system:log:operation')" data-testid="operation-log-export" @click="handleExport">
            <template #icon><DownloadOutlined /></template>
            导出
          </a-button>
          <a-button v-if="can('system:log:clear')" danger @click="handleClear">
            <template #icon><DeleteOutlined /></template>
            清空操作日志
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1450 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'success'">
            <a-tag :color="record.success ? 'green' : 'red'">{{ record.success ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { DeleteOutlined, DownloadOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { clearOperationLogs, exportOperationLogs, getOperationLogs } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', module: '', success: undefined });
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

const successOptions = [
  { value: true, label: '成功' },
  { value: false, label: '失败' },
];
const columns = [
  { title: '账号', dataIndex: 'account', key: 'account', width: 110 },
  { title: '模块', dataIndex: 'module', key: 'module', width: 110 },
  { title: '动作', dataIndex: 'action', key: 'action', width: 140 },
  { title: '方法', dataIndex: 'httpMethod', key: 'httpMethod', width: 80 },
  { title: '路径', dataIndex: 'path', key: 'path', width: 220, ellipsis: true },
  { title: '结果', dataIndex: 'success', key: 'success', width: 80 },
  { title: '状态码', dataIndex: 'statusCode', key: 'statusCode', width: 80 },
  { title: '耗时(ms)', dataIndex: 'durationMs', key: 'durationMs', width: 90 },
  { title: 'IP', dataIndex: 'ip', key: 'ip', width: 130 },
  { title: '错误信息', dataIndex: 'errorMessage', key: 'errorMessage', width: 180, ellipsis: true },
  { title: '操作时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: 'TraceId', dataIndex: 'traceId', key: 'traceId', width: 200, ellipsis: true },
];

async function loadData() {
  loading.value = true;
  try {
    const data = await getOperationLogs({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      module: query.module || undefined,
      success: query.success ?? undefined,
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
  query.module = '';
  query.success = undefined;
  pagination.current = 1;
  loadData();
}

async function handleExport() {
  try {
    const blob = await exportOperationLogs({ keyword: query.keyword || undefined, module: query.module || undefined, success: query.success ?? undefined });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `operation_logs_${Date.now()}.csv`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  }
}

function handleClear() {
  Modal.confirm({
    title: '确认清空全部操作日志？',
    content: '清空后无法恢复。',
    okText: '清空',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await clearOperationLogs();
        message.success('清空成功');
        pagination.current = 1;
        loadData();
      } catch {
        return Promise.reject(new Error('清空失败'));
      }
    },
  });
}

onMounted(loadData);
</script>

<style scoped>
.log-actions {
  display: flex;
  gap: 8px;
}
</style>
