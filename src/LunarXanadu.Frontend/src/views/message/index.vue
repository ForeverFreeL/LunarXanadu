<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/message/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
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
        <div class="toolbar-actions">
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
      </a-table>
    </a-card>

    <a-modal
      v-model:open="sendModal.open"
      title="发送站内消息"
      :confirm-loading="sendModal.saving"
      :width="640"
      destroy-on-close
      @ok="handleSend"
    >
      <a-form ref="sendFormRef" :model="sendForm" :rules="sendRules" layout="vertical">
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
        <a-row :gutter="16">
          <a-col :span="16">
            <a-form-item label="消息标题" name="title">
              <a-input v-model:value="sendForm.title" :maxlength="128" placeholder="请输入消息标题" data-testid="message-title" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="类型" name="type">
              <a-select v-model:value="sendForm.type" :options="typeOptions" />
            </a-form-item>
          </a-col>
        </a-row>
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
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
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

const userStore = useUserStore();
const notificationStore = useNotificationStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', isRead: undefined, type: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

const readOptions = [
  { value: false, label: '未读' },
  { value: true, label: '已读' },
];
const typeOptions = [
  { value: 1, label: '通知' },
  { value: 2, label: '公告' },
];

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

// 方法说明：loadData —— 加载数据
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
    await notificationStore.loadUnreadCount();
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
  query.isRead = undefined;
  query.type = undefined;
  pagination.current = 1;
  loadData();
}

// 方法说明：handleRead —— 处理读取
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

// 方法说明：handleReadAll —— 处理读取全部
async function handleReadAll() {
  try {
    const count = await markAllMessagesRead();
    message.success(`已将 ${count} 条消息标记为已读`);
    await loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 方法说明：handleResend —— 重新发送历史消息（二次确认后调用重发接口）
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
        return Promise.reject(new Error('重新发送失败'));
      }
    },
  });
}

// 方法说明：handleDelete —— 处理删除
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

// 响应式状态/监听：sendModal（发送弹窗状态）
const sendModal = reactive({ open: false, saving: false });
// 响应式状态/监听：sendFormRef（发送表单数据 Ref）
const sendFormRef = ref();
// 响应式状态/监听：sendForm（发送表单数据）
const sendForm = reactive({ receiverIds: [], type: 1, title: '', content: '' });
const sendRules = {
  receiverIds: [{ required: true, type: 'array', min: 1, message: '请选择接收用户' }],
  title: [{ required: true, message: '请输入消息标题', trigger: 'blur' }],
  content: [{ required: true, message: '请输入消息内容', trigger: 'blur' }],
};
// 响应式状态/监听：receiverOptions（receiver 选项列表）
const receiverOptions = ref([]);
// 响应式状态/监听：receiverLoading（receiver 加载状态）
const receiverLoading = ref(false);

// 方法说明：loadReceivers —— 加载 Receivers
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

// 方法说明：handleReceiverSearch —— 处理 Receiver 搜索
function handleReceiverSearch(keyword) {
  loadReceivers(keyword || '');
}

// 方法说明：openSend —— 打开发送
function openSend() {
  Object.assign(sendForm, { receiverIds: [], type: 1, title: '', content: '' });
  receiverOptions.value = [];
  sendModal.open = true;
  loadReceivers('');
}

// 方法说明：handleSend —— 处理发送
async function handleSend() {
  try {
    await sendFormRef.value.validate();
  } catch {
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
