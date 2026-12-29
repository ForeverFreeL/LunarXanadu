<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="账号 / 姓名 / IP / User-Agent"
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
          <a-button :loading="loading" @click="loadData">
            <template #icon><ReloadOutlined /></template>
            刷新
          </a-button>
        </div>
      </div>

      <a-table
        row-key="sessionId"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :custom-row="customRow"
        :scroll="{ x: 1250 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'userAgent'">
            <a-tooltip :title="record.userAgent">
              <span>{{ record.userAgent || '-' }}</span>
            </a-tooltip>
          </template>
          <template v-else-if="column.key === 'loginTime'">
            {{ formatTime(record.loginTime) }}
          </template>
          <template v-else-if="column.key === 'lastActiveTime'">
            {{ formatTime(record.lastActiveTime) }}
          </template>
          <template v-else-if="column.key === 'expiresAt'">
            {{ formatTime(record.expiresAt) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <a-button
              v-if="can('monitor:online:force-logout')"
              type="link"
              size="small"
              danger
              @click="handleForceLogout(record)"
            >
              强制下线
            </a-button>
          </template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { forceLogoutSession, getOnlineSessions } from '../../../api/realtime';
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
  { title: '账号', dataIndex: 'account', key: 'account', width: 130 },
  { title: '姓名', dataIndex: 'userName', key: 'userName', width: 120 },
  { title: '登录 IP', dataIndex: 'ip', key: 'ip', width: 130 },
  { title: '归属地', dataIndex: 'ipLocation', key: 'ipLocation', width: 130 },
  { title: 'User-Agent', dataIndex: 'userAgent', key: 'userAgent', width: 240, ellipsis: true },
  { title: '登录时间', dataIndex: 'loginTime', key: 'loginTime', width: 165 },
  { title: '最近活跃', dataIndex: 'lastActiveTime', key: 'lastActiveTime', width: 165 },
  { title: '会话过期', dataIndex: 'expiresAt', key: 'expiresAt', width: 165 },
  { title: '操作', key: 'actions', width: 110, fixed: 'right' },
];

function customRow(record) {
  return { 'data-session-id': record.sessionId };
}

async function loadData() {
  loading.value = true;
  try {
    const data = await getOnlineSessions({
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

function handleForceLogout(record) {
  Modal.confirm({
    title: `确认强制下线用户「${record.userName}（${record.account}）」？`,
    content: '强制下线后该会话的访问令牌与刷新令牌会立即失效。',
    okText: '强制下线',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await forceLogoutSession(record.sessionId);
        message.success('强制下线成功');
        loadData();
      } catch {
        return Promise.reject(new Error('强制下线失败'));
      }
    },
  });
}

onMounted(loadData);
</script>
