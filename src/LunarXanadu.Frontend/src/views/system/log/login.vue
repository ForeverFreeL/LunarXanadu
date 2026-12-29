<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="账号 / 姓名 / IP"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.success"
            placeholder="登录结果"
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
          <a-button v-if="can('system:log:login')" data-testid="login-log-export" @click="handleExport">
            <template #icon><DownloadOutlined /></template>
            导出
          </a-button>
          <a-button v-if="can('system:log:clear')" danger @click="handleClear">
            <template #icon><DeleteOutlined /></template>
            清空登录日志
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1250 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'success'">
            <a-tag :color="record.success ? 'green' : 'red'">{{ record.success ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'loginTime'">
            {{ formatTime(record.loginTime) }}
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
import { clearLoginLogs, exportLoginLogs, getLoginLogs } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', success: undefined });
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
  { title: '账号', dataIndex: 'account', key: 'account', width: 130 },
  { title: '姓名', dataIndex: 'userName', key: 'userName', width: 110 },
  { title: 'IP', dataIndex: 'ip', key: 'ip', width: 140 },
  { title: '归属地', dataIndex: 'ipLocation', key: 'ipLocation', width: 120 },
  { title: '结果', dataIndex: 'success', key: 'success', width: 85 },
  { title: '说明', dataIndex: 'message', key: 'message', width: 180 },
  { title: 'User-Agent', dataIndex: 'userAgent', key: 'userAgent', ellipsis: true },
  { title: '登录时间', dataIndex: 'loginTime', key: 'loginTime', width: 165 },
  { title: 'TraceId', dataIndex: 'traceId', key: 'traceId', width: 200, ellipsis: true },
];

async function loadData() {
  loading.value = true;
  try {
    const data = await getLoginLogs({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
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
  query.success = undefined;
  pagination.current = 1;
  loadData();
}

async function handleExport() {
  try {
    const blob = await exportLoginLogs({ keyword: query.keyword || undefined, success: query.success ?? undefined });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `login_logs_${Date.now()}.csv`;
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
    title: '确认清空全部登录日志？',
    content: '清空后无法恢复。',
    okText: '清空',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await clearLoginLogs();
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
