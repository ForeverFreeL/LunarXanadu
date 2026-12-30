<!--
  站内消息中心（message/index.vue）
  业务定位：管理当前登录用户的站内通知与公告消息，支持关键字/阅读状态/类型筛选分页、标记单条已读、
  一键全部已读、删除，以及具备发送权限时定向发送新消息和对历史消息重新发送（重发前二次确认）。
  交互流程：进入页面加载“我的消息”并同步顶栏未读计数；发送弹窗支持远程搜索接收用户（最多 200 人）、
  填写标题/类型/内容并校验提交；已读、删除、重发操作完成后都会刷新列表与未读角标。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按关键字、阅读状态与消息类型筛选；全部已读与发送消息按钮位于表格工具栏左侧 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="消息标题 / 内容"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.isRead"
            placeholder="阅读状态"
            allow-clear
            style="width: 130px"
            :options="readOptions"
          />
          <a-select
            v-model:value="query.type"
            placeholder="消息类型"
            allow-clear
            style="width: 130px"
            :options="typeOptions"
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

      <!-- 消息列表表格：未读消息标题带红点，按权限显示重发按钮，支持分页条数切换 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1250 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button :disabled="notificationStore.unreadCount === 0" data-testid="message-read-all" @click="handleReadAll">
            全部已读
          </a-button>
          <a-button
            v-if="can('system:message:send')"
            type="primary"
            data-testid="message-send"
            @click="openSend"
          >
            <template #icon><SendOutlined /></template>
            发送消息
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'title'">
            <a-badge :dot="!record.isRead">
              <span>{{ record.title }}</span>
            </a-badge>
          </template>
          <template v-else-if="column.key === 'type'">
            <a-tag :color="record.type === 2 ? 'purple' : 'blue'">
              {{ record.type === 2 ? '公告' : '通知' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'content'">
            <span class="message-content">{{ record.content }}</span>
          </template>
          <template v-else-if="column.key === 'isRead'">
            <a-tag :color="record.isRead ? 'green' : 'orange'">{{ record.isRead ? '已读' : '未读' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'readTime'">
            {{ formatTime(record.readTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="!record.isRead" type="link" size="small" @click="handleRead(record)">
                标记已读
              </a-button>
              <a-button
                v-if="can('system:message:send')"
                type="link"
                size="small"
                data-testid="message-resend"
                @click="handleResend(record)"
              >
                重新发送
              </a-button>
              <a-button type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 发送站内消息弹窗：宽度加宽至 1160px 并使用响应式栅格，选择接收用户（远程搜索多选）并填写标题、类型与内容 -->
    <a-modal
      v-model:open="sendModal.open"
      title="发送站内消息"
      :confirm-loading="sendModal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSend"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="sendFormRef" :model="sendForm" :rules="sendRules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :span="24">
            <a-form-item label="接收用户" name="receiverIds">
              <a-select
                v-model:value="sendForm.receiverIds"
                mode="multiple"
                show-search
                :filter-option="false"
                :options="receiverOptions"
                :loading="receiverLoading"
                placeholder="搜索并选择接收用户（最多 200 人）"
                data-testid="message-receiver"
                @search="handleReceiverSearch"
              />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="16" :md="12" :lg="12">
            <a-form-item label="消息标题" name="title">
              <a-input v-model:value="sendForm.title" :maxlength="128" placeholder="请输入消息标题" data-testid="message-title" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="8" :md="6" :lg="6">
            <a-form-item label="类型" name="type">
              <a-select v-model:value="sendForm.type" :options="typeOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="消息内容" name="content">
              <a-textarea
                v-model:value="sendForm.content"
                :rows="5"
                :maxlength="2000"
                show-count
                placeholder="请输入消息内容"
                data-testid="message-content"
              />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined, SendOutlined } from '@ant-design/icons-vue';
import {
  deleteMyMessage,
  getMessageReceivers,
  getMyMessages,
  markAllMessagesRead,
  markMessageRead,
  resendMessage,
  sendMessage,
} from '../../api/realtime';
import { useNotificationStore } from '../../stores/notification';
import { useUserStore } from '../../stores/user';
import { formatTime } from '../../utils/format';
import { useDictOptions } from '../../composables/useDictOptions.js';

// 用户 store 提供权限码校验，控制发送与重发按钮是否可见。
const userStore = useUserStore();
// 通知 store 维护顶栏未读消息计数，消息列表加载/已读后需要同步刷新。
const notificationStore = useNotificationStore();
// 权限判断辅助函数：检查当前用户是否拥有指定权限码。
const can = (code) => userStore.hasPermission(code);

// 消息列表接口请求中的加载标记，驱动表格 loading 遮罩。
const loading = ref(false);
// 当前页“我的消息”列表数据，来自 getMyMessages 返回的 items。
const rows = ref([]);
// 列表筛选条件：keyword 匹配标题/内容，isRead 为阅读状态，type 为消息类型（1 通知 / 2 公告）。
const query = reactive({ keyword: '', isRead: undefined, type: undefined });
// 列表分页配置：current/pageSize 参与接口查询，total 由接口返回同步，开启每页条数切换与快速跳页。
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 阅读状态下拉选项：true 已读、false 未读。
// 选项由公共字典 message_read_status 动态加载，数组内容为接口失败时的兜底选项
const readOptions = useDictOptions('message_read_status', [
  { value: false, label: '未读' },
  { value: true, label: '已读' },
], { valueType: 'boolean' });
// 消息类型下拉选项：1 通知、2 公告，同时复用于筛选与发送表单。
// 选项由公共字典 notice_type 动态加载，数组内容为接口失败时的兜底选项
const typeOptions = useDictOptions('notice_type', [
  { value: 1, label: '通知' },
  { value: 2, label: '公告' },
], { valueType: 'number' });

// 消息表格列定义：标题、类型、内容、发送人、阅读状态、发送/阅读时间与右侧固定操作列。
const columns = [
  { title: '消息标题', dataIndex: 'title', key: 'title', width: 240, ellipsis: true },
  { title: '类型', dataIndex: 'type', key: 'type', width: 80 },
  { title: '内容', dataIndex: 'content', key: 'content', ellipsis: true },
  { title: '发送人', dataIndex: 'senderName', key: 'senderName', width: 110 },
  { title: '状态', dataIndex: 'isRead', key: 'isRead', width: 80 },
  { title: '发送时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '阅读时间', dataIndex: 'readTime', key: 'readTime', width: 165 },
  { title: '操作', key: 'actions', width: 220, fixed: 'right' },
];

// 加载当前用户消息列表：携带筛选条件与分页参数，成功后更新表格与总条数，并同步顶栏未读数。
async function loadData() {
  loading.value = true;
  try {
    const data = await getMyMessages({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      isRead: query.isRead ?? undefined,
      type: query.type ?? undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
    // 列表操作可能改变未读数量（如他人发来新消息、已读操作后），统一重新拉取未读计数保持角标一致。
    await notificationStore.loadUnreadCount();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 表格分页/排序变化时同步分页参数并重新查询当前页数据。
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询按钮或输入框回车：重置到第一页后按当前筛选条件加载。
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置筛选条件：清空关键字、阅读状态与消息类型，回到第一页重新加载。
function handleReset() {
  query.keyword = '';
  query.isRead = undefined;
  query.type = undefined;
  pagination.current = 1;
  loadData();
}

// 将单条消息标记为已读：调用接口成功后本地同步 isRead/readTime 避免整表刷新，并刷新顶栏未读数量。
async function handleRead(record) {
  try {
    await markMessageRead(record.id);
    record.isRead = true;
    record.readTime = new Date().toISOString();
    message.success('已标记为已读');
    await notificationStore.loadUnreadCount();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 一键全部已读：调用批量接口，提示后端实际标记的条数，然后重载列表与未读计数。
async function handleReadAll() {
  try {
    const count = await markAllMessagesRead();
    message.success(`已将 ${count} 条消息标记为已读`);
    await loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 重新发送历史消息：先弹二次确认说明会向原接收人再发一条未读消息，确认后调用重发接口并刷新列表。
function handleResend(record) {
  Modal.confirm({
    title: `确认重新发送消息「${record.title}」？`,
    content: '确认后将向原接收用户重新发送一条未读消息。',
    okText: '重新发送',
    cancelText: '取消',
    onOk: async () => {
      try {
        await resendMessage(record.id);
        message.success('重新发送成功');
        await loadData();
      } catch {
        // 返回 rejected Promise 让确认弹窗保持打开，便于用户重试。
        return Promise.reject(new Error('重新发送失败'));
      }
    },
  });
}

// 删除消息：危险操作二次确认，确认后调用删除接口并刷新当前列表。
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除消息「${record.title}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteMyMessage(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 发送消息弹窗状态：open 控制显隐，saving 控制确定按钮加载并防止重复提交。
const sendModal = reactive({ open: false, saving: false });
// 发送表单实例引用，用于点击确定时触发 Ant Design Vue 表单校验。
const sendFormRef = ref();
// 发送表单数据：receiverIds 为接收用户 ID 数组，type 默认通知，title/content 为消息正文。
const sendForm = reactive({ receiverIds: [], type: 1, title: '', content: '' });
// 发送表单校验规则：至少选择一名接收用户，标题与内容必填。
const sendRules = {
  receiverIds: [{ required: true, type: 'array', min: 1, message: '请选择接收用户' }],
  title: [{ required: true, message: '请输入消息标题', trigger: 'blur' }],
  content: [{ required: true, message: '请输入消息内容', trigger: 'blur' }],
};
// 接收用户下拉选项列表，由远程搜索接口动态返回“姓名（账号）”形式选项。
const receiverOptions = ref([]);
// 接收用户远程搜索中的加载标记，驱动下拉框 loading 状态。
const receiverLoading = ref(false);

// 按关键字远程加载可选接收用户：将用户列表映射为 value=用户 ID、label=姓名（账号）的下拉选项；失败时清空选项。
async function loadReceivers(keyword = '') {
  receiverLoading.value = true;
  try {
    const data = await getMessageReceivers(keyword);
    receiverOptions.value = (data || []).map((item) => ({
      value: item.id,
      label: `${item.name}（${item.account}）`,
    }));
  } catch {
    receiverOptions.value = [];
  } finally {
    receiverLoading.value = false;
  }
}

// 接收用户下拉框输入关键字时触发远程搜索，重新加载候选用户。
function handleReceiverSearch(keyword) {
  loadReceivers(keyword || '');
}

// 打开发送消息弹窗：重置表单与候选用户，默认加载首批可选用户。
function openSend() {
  Object.assign(sendForm, { receiverIds: [], type: 1, title: '', content: '' });
  receiverOptions.value = [];
  sendModal.open = true;
  loadReceivers('');
}

// 提交发送消息：先执行表单校验，通过后裁剪标题/内容空白并调用发送接口，成功后关闭弹窗并刷新列表。
async function handleSend() {
  try {
    await sendFormRef.value.validate();
  } catch {
    // 表单校验未通过时直接返回，错误提示由表单自身展示。
    return;
  }
  sendModal.saving = true;
  try {
    await sendMessage({
      receiverIds: sendForm.receiverIds,
      type: sendForm.type,
      title: sendForm.title.trim(),
      content: sendForm.content.trim(),
    });
    message.success('发送成功');
    sendModal.open = false;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    sendModal.saving = false;
  }
}

onMounted(loadData);
</script>

<style scoped>
.toolbar-actions {
  display: flex;
  gap: 8px;
}
.message-content {
  color: var(--lx-text-secondary);
}
</style>
