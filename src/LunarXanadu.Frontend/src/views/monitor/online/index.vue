<!--
  在线用户监控页（monitor/online/index.vue）
  业务定位：查看当前生效的登录会话列表，包括账号、姓名、登录 IP 与归属地、User-Agent、登录/最近活跃/过期时间。
  交互流程：支持关键字（账号/姓名/IP/UA）分页查询与手动刷新；具备 monitor:online:force-logout 权限时，
  可对指定会话执行强制下线，二次确认后后端撤销该会话的访问令牌与刷新令牌并立即刷新列表。
  表格行通过 data-session-id 输出会话标识，便于前端 E2E 定位具体会话。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询工具栏：左侧关键字搜索，右侧手动刷新在线会话列表 -->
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

      <!-- 在线会话表格：以 sessionId 为行键，按权限在操作列展示强制下线按钮 -->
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

// 用户 store：用于校验强制下线按钮所需的 monitor:online:force-logout 权限。
const userStore = useUserStore();
// 权限判断辅助函数：传入权限码返回布尔值。
const can = (code) => userStore.hasPermission(code);

// 在线会话列表请求中的加载标记，同时驱动刷新按钮与表格 loading。
const loading = ref(false);
// 当前页在线会话数据，每条记录唯一键为 sessionId。
const rows = ref([]);
// 会话筛选条件：keyword 可模糊匹配账号、姓名、IP 或 User-Agent。
const query = reactive({ keyword: '' });
// 在线会话分页配置：维护当前页、每页条数、总数，支持切换每页条数与快速跳页。
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 在线会话表格列：账号、姓名、登录 IP、IP 归属地、User-Agent、登录/活跃/过期时间与操作列。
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

// 为每行附加 data-session-id 自定义属性，供自动化测试与调试按会话标识定位表格行。
function customRow(record) {
  return { 'data-session-id': record.sessionId };
}

// 按当前关键字与分页参数查询在线会话，并同步列表数据与分页总数。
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

// 会话表格页码或每页条数变化时同步分页参数并重新加载。
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 执行关键字搜索：回到第一页后重新查询。
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置搜索条件：清空关键字并回到第一页重新加载。
function handleReset() {
  query.keyword = '';
  pagination.current = 1;
  loadData();
}

// 强制指定会话下线：危险操作二次确认，说明令牌将立即失效，确认后调用接口撤销会话并刷新列表。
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
        // 返回 rejected Promise 保持确认框打开，便于用户重试。
        return Promise.reject(new Error('强制下线失败'));
      }
    },
  });
}

onMounted(loadData);
</script>
