<!--
  页面说明：邮件发送与发送记录页（system/email）。
  对应后端：EmailsController（接口封装在 src/api/operations 的 getEmailConfig/sendEmail/getEmailLogs）。
  核心流程：顶部读取邮件发送配置（SMTP 真实发送或 Log 模拟发送）并展示当前模式、发件人与 SMTP 地址；
  上半部分填写收件人、主题、正文并选择是否 HTML 格式，校验通过后调用发送接口；
  下半部分按收件人/主题/内容关键字与发送结果分页查询历史发送记录。
-->
<template>
  <div>
    <!-- 邮件发送表单卡片：顶部提示当前发送模式与发件配置，下方为收件人/主题/正文/HTML 格式 -->
    <a-card class="page-card" :bordered="false" title="发送邮件">
      <a-alert
        :type="config.mode === 'Smtp' ? 'info' : 'warning'"
        show-icon
        style="margin-bottom: 16px"
        :message="`当前发送模式：${config.mode === 'Smtp' ? 'SMTP 真实发送' : 'Log 模拟发送（记录日志，不连接 SMTP）'}`"
        :description="`发件人：${config.fromName || '-'} <${config.fromAddress || '-'}>${config.mode === 'Smtp' ? `，SMTP：${config.host || '-'}:${config.port}` : ''}`"
      />
      <!-- 发送表单：收件人邮箱格式与主题/正文必填由 rules 校验 -->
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

    <!-- 邮件发送记录卡片：支持按收件人/主题/内容关键字与发送结果筛选 -->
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
      <!-- 发送记录表格：结果列用绿/红标签区分成功失败，错误信息列高亮异常详情 -->
      <app-data-table @refresh="loadData"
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
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined, SendOutlined } from '@ant-design/icons-vue';
import { getEmailConfig, getEmailLogs, sendEmail } from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断工具：发送邮件按钮需 system:email:send 权限
const can = (code) => userStore.hasPermission(code);

// 邮件发送配置：mode 为 Smtp（真实连接）或 Log（仅记日志），host/port/fromAddress/fromName 用于顶部展示
const config = reactive({ mode: 'Log', host: '', port: 25, fromAddress: '', fromName: '' });
// 邮件发送表单实例引用，handleSend 提交前调用 validate()
const formRef = ref();
// 邮件发送请求进行中标志，控制发送按钮 loading 防止重复发送
const sending = ref(false);
// 邮件发送表单：to 收件人、subject 主题、body 正文、isHtml 是否按 HTML 发送
const form = reactive({ to: '', subject: '', body: '', isHtml: false });
// 发送表单校验规则：收件人必填且为邮箱格式，主题与正文必填
const rules = {
  to: [
    { required: true, message: '请输入收件人邮箱', trigger: 'blur' },
    { type: 'email', message: '收件人邮箱格式不正确', trigger: 'blur' },
  ],
  subject: [{ required: true, message: '请输入邮件主题', trigger: 'blur' }],
  body: [{ required: true, message: '请输入邮件内容', trigger: 'blur' }],
};

// 发送记录列表加载中标志
const loading = ref(false);
// 当前页邮件发送记录列表
const rows = ref([]);
// 发送记录筛选条件：keyword 匹配收件人/主题/内容，status 为 1 成功 / 0 失败
const query = reactive({ keyword: '', status: undefined });
// 发送记录分页参数：当前页、每页条数、总条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 发送结果筛选项：1 成功、0 失败
// 选项由公共字典 success_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('success_status', [
  { value: 1, label: '成功' },
  { value: 0, label: '失败' },
], { valueType: 'number' });
// 发送记录表头定义：包含收件人、主题、发送模式、结果、错误信息、发送时间、创建时间
const columns = [
  { title: '收件人', dataIndex: 'toAddress', key: 'toAddress', width: 200, ellipsis: true },
  { title: '主题', dataIndex: 'subject', key: 'subject', width: 220, ellipsis: true },
  { title: '模式', dataIndex: 'mode', key: 'mode', width: 80 },
  { title: '结果', dataIndex: 'status', key: 'status', width: 80 },
  { title: '错误信息', dataIndex: 'error', key: 'error', ellipsis: true },
  { title: '发送时间', dataIndex: 'sentTime', key: 'sentTime', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
];

// 加载邮件发送配置，用于顶部报警提示条展示当前模式与发件人信息
async function loadConfig() {
  try {
    const data = await getEmailConfig();
    Object.assign(config, data || {});
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 分页加载邮件发送记录，按当前筛选条件请求并更新总数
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

// 发送记录表格分页变化：更新分页参数后重新拉取记录
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：重置到第一页按筛选条件查询记录
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置发送记录筛选条件并刷新列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 发送邮件：校验表单后提交，成功后清空主题与正文（保留收件人便于连续发送）并回到第一页刷新记录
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

// 页面挂载时先读取发送配置，再加载第一页发送记录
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
