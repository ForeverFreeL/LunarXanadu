<!--
  在线用户监控页（monitor/online/index.vue）
  业务定位：查看当前生效的登录会话列表，包括账号、姓名、登录 IP 与归属地、User-Agent、登录/最近活跃/过期时间。
  交互流程：支持关键字（账号/姓名/IP/UA）分页查询、在线状态字典筛选与手动刷新；
            具备 monitor:online:force-logout 权限时可对指定会话强制下线；
            具备 monitor:online:blacklist 权限时可拉黑指定会话 IP、取消已拉黑 IP，并打开“IP 黑名单”弹窗查看与解除拉黑。
  表格行通过 online-session-会话ID 样式类输出会话标识，便于前端 E2E 定位具体会话。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按关键字与在线状态筛选；刷新与黑名单入口位于表格工具栏左侧 -->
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

      <!-- 在线会话表格：以 sessionId 为行键，按权限展示强制下线、拉黑 IP/取消拉黑操作 -->
      <app-data-table @refresh="loadData"
        row-key="sessionId"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :row-class-name="onlineSessionRowClass"
        :scroll="{ x: 1520 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button :loading="loading" @click="loadData">
            <template #icon><ReloadOutlined /></template>
            刷新
          </a-button>
          <!-- IP 黑名单入口：展示当前黑名单数量，点击打开黑名单管理弹窗可取消任意已拉黑 IP -->
          <a-button data-testid="online-blacklist-list-btn" @click="openBlacklistList">
            IP 黑名单（{{ blacklistRows.length }}）
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ statusLabel(record.status) }}</a-tag>
          </template>
          <template v-else-if="column.key === 'ip'">
            <span>{{ record.ip || '-' }}</span>
            <a-tag v-if="record.isBlacklisted" color="red" style="margin-left: 6px">已拉黑</a-tag>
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
            <div class="table-actions">
              <a-button
                v-if="can('monitor:online:force-logout')"
                type="link"
                size="small"
                danger
                @click="handleForceLogout(record)"
              >
                强制下线
              </a-button>
              <template v-if="can('monitor:online:blacklist') && record.ip">
                <a-button
                  v-if="record.isBlacklisted"
                  type="link"
                  size="small"
                  data-testid="online-unblacklist-btn"
                  @click="handleRemoveBlacklist(record.ip)"
                >
                  取消拉黑
                </a-button>
                <a-button
                  v-else
                  type="link"
                  size="small"
                  danger
                  data-testid="online-blacklist-btn"
                  @click="openBlacklistModal(record.ip)"
                >
                  拉黑IP
                </a-button>
              </template>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 拉黑 IP 确认弹窗：填写可选拉黑原因，提示将禁止登录并踢出现有在线会话 -->
    <a-modal
      v-model:open="blacklistModal.open"
      :title="`拉黑 IP：${blacklistModal.ip}`"
      :confirm-loading="blacklistModal.saving"
      ok-text="确认拉黑"
      :ok-button-props="{ danger: true }"
      destroy-on-close
      @ok="confirmBlacklist"
    >
      <a-alert
        type="warning"
        show-icon
        message="拉黑后该 IP 将无法登录系统，且该 IP 下的现有在线会话会立即被强制下线。"
        style="margin-bottom: 12px"
      />
      <a-form layout="vertical">
        <a-form-item label="拉黑原因（可选）">
          <a-textarea
            v-model:value="blacklistModal.reason"
            :rows="3"
            :maxlength="256"
            show-count
            placeholder="例如：异常登录尝试、恶意请求来源"
            data-testid="online-blacklist-reason"
          />
        </a-form-item>
      </a-form>
    </a-modal>

    <!-- IP 黑名单管理弹窗：展示全部已拉黑 IP，可按关键字筛选并逐条取消拉黑 -->
    <a-modal
      v-model:open="blacklistListModal.open"
      title="IP 黑名单"
      width="880px"
      :footer="null"
      destroy-on-close
    >
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="blacklistListModal.keyword"
            placeholder="按 IP / 原因 / 操作人筛选"
            allow-clear
            style="width: 260px"
          />
        </div>
        <div>
          <a-button :loading="blacklistLoading" @click="loadBlacklist">
            <template #icon><ReloadOutlined /></template>
            刷新
          </a-button>
        </div>
      </div>
      <app-data-table
        row-key="id"
        :columns="blacklistColumns"
        :data-source="filteredBlacklistRows"
        :loading="blacklistLoading"
        :pagination="{ pageSize: 8, showSizeChanger: false }"
        data-testid="online-blacklist-table"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <a-button
              v-if="can('monitor:online:blacklist')"
              type="link"
              size="small"
              danger
              data-testid="online-blacklist-remove"
              @click="handleRemoveBlacklist(record.ip)"
            >
              取消拉黑
            </a-button>
          </template>
        </template>
      </app-data-table>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：在线会话分页/筛选/强制下线、IP 拉黑/取消拉黑与黑名单管理弹窗 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  addIpBlacklist,
  forceLogoutSession,
  getIpBlacklist,
  getOnlineSessions,
  removeIpBlacklist,
} from '../../../api/realtime';
import { getDictDataList } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

// 用户 store：用于校验强制下线、拉黑/取消拉黑按钮所需权限。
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
  { title: '姓名', dataIndex: 'userName', key: 'userName', width: 110 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 96 },
  { title: '登录 IP', dataIndex: 'ip', key: 'ip', width: 190 },
  { title: '归属地', dataIndex: 'ipLocation', key: 'ipLocation', width: 120 },
  { title: 'User-Agent', dataIndex: 'userAgent', key: 'userAgent', width: 230, ellipsis: true },
  { title: '登录时间', dataIndex: 'loginTime', key: 'loginTime', width: 165 },
  { title: '最近活跃', dataIndex: 'lastActiveTime', key: 'lastActiveTime', width: 165 },
  { title: '会话过期', dataIndex: 'expiresAt', key: 'expiresAt', width: 165 },
  { title: '操作', key: 'actions', width: 210, fixed: 'right' },
];

// IP 黑名单数据与加载状态：页面加载时同步获取用于工具栏数量与“已拉黑”标记展示。
const blacklistRows = ref([]);
const blacklistLoading = ref(false);
// 拉黑 IP 弹窗状态：ip 为待拉黑目标，reason 为可选原因，saving 控制确认按钮 loading。
const blacklistModal = reactive({ open: false, ip: '', reason: '', saving: false });
// 黑名单管理弹窗状态：open 控制显隐，keyword 用于前端按 IP/原因/操作人过滤列表。
const blacklistListModal = reactive({ open: false, keyword: '' });
// 黑名单表格列：IP、拉黑原因、操作人、拉黑时间与取消拉黑操作。
const blacklistColumns = [
  { title: 'IP 地址', dataIndex: 'ip', key: 'ip', width: 170, ellipsis: true },
  { title: '拉黑原因', dataIndex: 'reason', key: 'reason', ellipsis: true },
  { title: '操作人', dataIndex: 'createBy', key: 'createBy', width: 110 },
  { title: '拉黑时间', key: 'createTime', width: 170 },
  { title: '操作', key: 'actions', width: 100, fixed: 'right' },
];
// 按关键字过滤后的黑名单列表，供管理弹窗表格展示。
const filteredBlacklistRows = computed(() => {
  const keyword = blacklistListModal.keyword.trim().toLowerCase();
  if (!keyword) return blacklistRows.value;
  return blacklistRows.value.filter((item) =>
    [item.ip, item.reason, item.createBy].some((value) => String(value || '').toLowerCase().includes(keyword)),
  );
});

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

// 加载登录 IP 黑名单列表，用于工具栏数量展示、行内“已拉黑”标记与黑名单管理弹窗。
async function loadBlacklist() {
  if (!can('monitor:online:list')) return;
  blacklistLoading.value = true;
  try {
    blacklistRows.value = (await getIpBlacklist()) || [];
  } catch {
    // 错误提示由拦截器处理，保留已有列表。
  } finally {
    blacklistLoading.value = false;
  }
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

// 同时刷新会话列表与黑名单列表，供拉黑/取消拉黑/强制下线后保持一致状态。
async function refreshAll() {
  await Promise.all([loadData(), loadBlacklist()]);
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
        refreshAll();
      } catch {
        // 返回 rejected Promise 保持确认框打开，便于用户重试。
        return Promise.reject(new Error('强制下线失败'));
      }
    },
  });
}

// 打开拉黑 IP 弹窗：记录目标 IP、清空上次填写的原因。
function openBlacklistModal(ip) {
  blacklistModal.ip = ip;
  blacklistModal.reason = '';
  blacklistModal.saving = false;
  blacklistModal.open = true;
}

// 提交拉黑 IP：调用后端创建黑名单并强制下线该 IP 会话，成功后提示并刷新会话与黑名单列表。
async function confirmBlacklist() {
  if (!blacklistModal.ip) return;
  blacklistModal.saving = true;
  try {
    await addIpBlacklist({ ip: blacklistModal.ip, reason: blacklistModal.reason.trim() || undefined });
    message.success('拉黑成功');
    blacklistModal.open = false;
    await refreshAll();
  } catch {
    // 返回 rejected Promise 保持弹窗打开，错误提示由拦截器处理。
    return Promise.reject(new Error('拉黑失败'));
  } finally {
    blacklistModal.saving = false;
  }
}

// 取消拉黑指定 IP：二次确认后调用后端删除黑名单记录，成功后提示并刷新列表与会话标记。
function handleRemoveBlacklist(ip) {
  if (!ip) return;
  Modal.confirm({
    title: `确认取消拉黑 IP「${ip}」？`,
    content: '取消拉黑后该 IP 可重新登录系统。',
    okText: '取消拉黑',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await removeIpBlacklist(ip);
        message.success('已取消拉黑');
        await refreshAll();
      } catch {
        // 返回 rejected Promise 保持确认框打开，便于用户重试。
        return Promise.reject(new Error('取消拉黑失败'));
      }
    },
  });
}

// 打开 IP 黑名单管理弹窗并刷新黑名单列表。
function openBlacklistList() {
  blacklistListModal.keyword = '';
  blacklistListModal.open = true;
  loadBlacklist();
}

onMounted(async () => {
  // 先加载在线状态字典选项，再并行加载会话列表与黑名单列表。
  await loadStatusOptions();
  await refreshAll();
});
</script>
