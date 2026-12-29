<template>
  <div>
    <a-card class="page-card" :bordered="false" title="发送邮件">
      <a-alert
        :type="config.mode === 'Smtp' ? 'info' : 'warning'"
        show-icon
        style="margin-bottom: 16px"
        :message="`当前发送模式：${config.mode === 'Smtp' ? 'SMTP 真实发送' : 'Log 模拟发送（记录日志，不连接 SMTP）'}`"
        :description="`发件人：${config.fromName || '-'} <${config.fromAddress || '-'}>${config.mode === 'Smtp' ? `，SMTP：${config.host || '-'}:${config.port}` : ''}`"
      />
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :xs="24" :md="12">
            <a-form-item label="收件人邮箱" name="to">
              <a-input v-model:value="form.to" placeholder="例如 user@example.com" data-testid="email-to" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :md="12">
            <a-form-item label="邮件主题" name="subject">
              <a-input v-model:value="form.subject" :maxlength="256" placeholder="请输入邮件主题" data-testid="email-subject" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="邮件内容" name="body">
              <a-textarea v-model:value="form.body" :rows="4" :maxlength="4000" show-count placeholder="请输入邮件内容" data-testid="email-body" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="HTML 格式" name="isHtml">
              <a-switch v-model:checked="form.isHtml" />
            </a-form-item>
          </a-col>
        </a-row>
        <a-button v-if="can('system:email:send')" type="primary" :loading="sending" data-testid="email-send" @click="handleSend">
          <template #icon><SendOutlined /></template>
          发送邮件
        </a-button>
      </a-form>
    </a-card>

    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="收件人 / 主题 / 内容"
            allow-clear
            style="width: 240px"
            @press-enter="handleSearch"
          />
          <a-select v-model:value="query.status" placeholder="发送结果" allow-clear style="width: 130px" :options="statusOptions" />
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
          <template v-else-if="column.key === 'mode'">
            <a-tag>{{ record.mode || '-' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'sentTime'">{{ formatTime(record.sentTime) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'error'">
            <span :class="{ 'email-error': record.error }">{{ record.error || '-' }}</span>
          </template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined, SendOutlined } from '@ant-design/icons-vue';
import { getEmailConfig, getEmailLogs, sendEmail } from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const config = reactive({ mode: 'Log', host: '', port: 25, fromAddress: '', fromName: '' });
const formRef = ref();
const sending = ref(false);
const form = reactive({ to: '', subject: '', body: '', isHtml: false });
const rules = {
  to: [
    { required: true, message: '请输入收件人邮箱', trigger: 'blur' },
    { type: 'email', message: '收件人邮箱格式不正确', trigger: 'blur' },
  ],
  subject: [{ required: true, message: '请输入邮件主题', trigger: 'blur' }],
  body: [{ required: true, message: '请输入邮件内容', trigger: 'blur' }],
};

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', status: undefined });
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
  { title: '收件人', dataIndex: 'toAddress', key: 'toAddress', width: 200, ellipsis: true },
  { title: '主题', dataIndex: 'subject', key: 'subject', width: 220, ellipsis: true },
  { title: '模式', dataIndex: 'mode', key: 'mode', width: 80 },
  { title: '结果', dataIndex: 'status', key: 'status', width: 80 },
  { title: '错误信息', dataIndex: 'error', key: 'error', ellipsis: true },
  { title: '发送时间', dataIndex: 'sentTime', key: 'sentTime', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
];

async function loadConfig() {
  try {
    const data = await getEmailConfig();
    Object.assign(config, data || {});
  } catch {
    // 错误提示由拦截器处理。
  }
}

async function loadData() {
  loading.value = true;
  try {
    const data = await getEmailLogs({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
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
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

async function handleSend() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  sending.value = true;
  try {
    await sendEmail({
      to: form.to.trim(),
      subject: form.subject.trim(),
      body: form.body,
      isHtml: form.isHtml,
    });
    message.success('发送成功');
    form.subject = '';
    form.body = '';
    pagination.current = 1;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    sending.value = false;
  }
}

onMounted(async () => {
  await loadConfig();
  await loadData();
});
</script>

<style scoped>
.email-error {
  color: #ff4d4f;
}
</style>
