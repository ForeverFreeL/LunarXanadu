<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/log/login.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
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
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { DeleteOutlined, DownloadOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { clearLoginLogs, exportLoginLogs, getLoginLogs } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', success: undefined });
// 响应式状态/监听：pagination（分页参数）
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

// 方法说明：loadData —— 加载数据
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

// 方法说明：handleTableChange —— 处理表修改
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 方法说明：handleSearch —— 处理搜索
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 方法说明：handleReset —— 处理重置
function handleReset() {
  query.keyword = '';
  query.success = undefined;
  pagination.current = 1;
  loadData();
}

// 方法说明：handleExport —— 处理导出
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

// 方法说明：handleClear —— 处理清空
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
