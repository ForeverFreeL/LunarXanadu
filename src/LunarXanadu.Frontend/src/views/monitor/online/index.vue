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
      <!-- 查询条件栏：按关键字与在线状态筛选；手动刷新按钮位于表格工具栏左侧 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="账号 / 姓名 / IP / User-Agent"
            allow-clear
            style="width: 240px"
            @press-enter="handleSearch"
          />
          <!-- 在线状态筛选：选项来自字典 online_status，默认只看当前在线，可切换离线或全部 -->
          <a-select
            v-model:value="query.status"
            :options="statusOptions"
            style="width: 130px"
            data-testid="online-status-filter"
            @change="handleStatusChange"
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

      <!-- 在线会话表格：以 sessionId 为行键，按权限在操作列展示强制下线按钮 -->
      <app-data-table @refresh="loadData"
        row-key="sessionId"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :row-class-name="onlineSessionRowClass"
        :scroll="{ x: 1350 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button :loading="loading" @click="loadData">
            <template #icon><ReloadOutlined /></template>
            刷新
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ statusLabel(record.status) }}</a-tag>
          </template>
          <template v-else-if="column.key === 'userAgent'">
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
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { forceLogoutSession, getOnlineSessions } from '../../../api/realtime';
import { getDictDataList } from '../../../api/system';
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
// 会话筛选条件：keyword 可模糊匹配账号、姓名、IP 或 User-Agent；status=1 当前在线（默认）、0 离线、-1 全部。
const query = reactive({ keyword: '', status: 1 });
// 在线状态筛选下拉选项：默认作为字典加载失败时的兜底，加载成功后被字典 online_status 的启用项覆盖。
const statusOptions = ref([
  { value: 1, label: '当前在线' },
  { value: 0, label: '离线' },
  { value: -1, label: '全部' },
]);
// 在线会话分页配置：维护当前页、每页条数、总数，支持切换每页条数与快速跳页。
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 在线会话表格列：账号、姓名、实时状态、登录 IP、IP 归属地、User-Agent、登录/活跃/过期时间与操作列。
const columns = [
  { title: '账号', dataIndex: 'account', key: 'account', width: 130 },
  { title: '姓名', dataIndex: 'userName', key: 'userName', width: 120 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 100 },
  { title: '登录 IP', dataIndex: 'ip', key: 'ip', width: 130 },
  { title: '归属地', dataIndex: 'ipLocation', key: 'ipLocation', width: 130 },
  { title: 'User-Agent', dataIndex: 'userAgent', key: 'userAgent', width: 240, ellipsis: true },
  { title: '登录时间', dataIndex: 'loginTime', key: 'loginTime', width: 165 },
  { title: '最近活跃', dataIndex: 'lastActiveTime', key: 'lastActiveTime', width: 165 },
  { title: '会话过期', dataIndex: 'expiresAt', key: 'expiresAt', width: 165 },
  { title: '操作', key: 'actions', width: 110, fixed: 'right' },
];

// 加载在线状态字典选项：字典编码 online_status 对应 1=当前在线、0=离线、-1=全部，加载失败时保留默认兜底选项。
async function loadStatusOptions() {
  try {
    const list = await getDictDataList({ typeCode: 'online_status', onlyEnabled: true });
    const options = (list || []).map((item) => ({
      value: Number(item.value),
      label: item.label,
    }));
    if (options.length) {
      statusOptions.value = options;
    }
  } catch {
    // 字典接口异常时保留内置兜底选项，不影响在线用户列表查询。
  }
}

// 根据字典标签映射在线状态文本，未匹配到字典项时按 1/0 回退显示当前在线/离线。
function statusLabel(value) {
  const option = statusOptions.value.find((item) => item.value === Number(value));
  if (option) {
    return option.label;
  }
  return Number(value) === 1 ? '当前在线' : '离线';
}

// 为每行生成带会话标识的样式类，供自动化测试与调试按 sessionId 精确定位 vxe 表格行。
function onlineSessionRowClass(record) {
  return `online-session-${record.sessionId}`;
}

// 按当前关键字与分页参数查询在线会话，并同步列表数据与分页总数。
async function loadData() {
  loading.value = true;
  try {
    const data = await getOnlineSessions({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      status: query.status,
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

// 在线状态筛选变更：回到第一页并按新状态重新加载在线会话列表。
function handleStatusChange() {
  pagination.current = 1;
  loadData();
}

// 重置搜索条件：清空关键字、恢复默认当前在线筛选并回到第一页重新加载。
function handleReset() {
  query.keyword = '';
  query.status = 1;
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

onMounted(async () => {
  // 先加载在线状态字典选项，再按默认“当前在线”条件查询会话列表。
  await loadStatusOptions();
  await loadData();
});
</script>
