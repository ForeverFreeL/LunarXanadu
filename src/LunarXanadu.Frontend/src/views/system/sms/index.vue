<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/sms/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false" title="发送短信">
      <a-alert show-icon style="margin-bottom: 16px" :type="config.mode === 'Http' ? 'info' : 'warning'"
        :message="`当前模式：${config.mode === 'Http' ? 'HTTP 短信网关' : 'Log 模拟发送'}，签名：${config.signature}`" />
      <a-form layout="vertical">
        <a-row :gutter="16">
          <a-col :span="8"><a-form-item label="手机号" required><a-input v-model:value="form.phone" data-testid="sms-phone" /></a-form-item></a-col>
          <a-col :span="8"><a-form-item label="模板编码"><a-input v-model:value="form.templateCode" /></a-form-item></a-col>
        </a-row>
        <a-form-item label="短信内容" required><a-textarea v-model:value="form.content" :rows="3" data-testid="sms-content" /></a-form-item>
        <a-button type="primary" :loading="sending" data-testid="sms-send" @click="handleSend">发送短信</a-button>
      </a-form>
    </a-card>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar"><div class="toolbar-left">
        <a-input v-model:value="query.keyword" placeholder="手机号 / 内容" allow-clear style="width: 220px" @press-enter="loadData" />
        <a-button type="primary" @click="loadData">查询</a-button>
      </div></div>
      <a-table row-key="id" :columns="columns" :data-source="rows" :loading="loading" :pagination="pagination" size="small" @change="handleTableChange">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'"><a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '成功' : '失败' }}</a-tag></template>
          <template v-else-if="column.key === 'sentTime'">{{ formatTime(record.sentTime) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { getSmsConfig, getSmsLogs, sendSms } from '../../../api/operations';
import { formatTime } from '../../../utils/format';

// 响应式状态/监听：config（配置）
const config = reactive({ mode: 'Log', signature: 'LunarXanadu' });
// 响应式状态/监听：form（表单数据）
const form = reactive({ phone: '', templateCode: 'register', content: '' });
// 响应式状态/监听：sending
const sending = ref(false);
// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '' });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({ current: 1, pageSize: 10, total: 0, showTotal: (t) => `共 ${t} 条` });
const columns = [
  { title: '手机号', dataIndex: 'phone', key: 'phone', width: 150 },
  { title: '模板', dataIndex: 'templateCode', key: 'templateCode', width: 120 },
  { title: '内容', dataIndex: 'content', key: 'content', ellipsis: true },
  { title: '模式', dataIndex: 'provider', key: 'provider', width: 80 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '发送时间', dataIndex: 'sentTime', key: 'sentTime', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
];
// 方法说明：loadConfig —— 加载配置
async function loadConfig() { try { Object.assign(config, (await getSmsConfig()) || {}); } catch {} }
// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getSmsLogs({ pageIndex: pagination.current, pageSize: pagination.pageSize, keyword: query.keyword || undefined });
    rows.value = data.items || []; pagination.total = data.total || 0;
  } catch {} finally { loading.value = false; }
}
// 方法说明：handleTableChange —— 处理表修改
function handleTableChange(p) { pagination.current = p.current; pagination.pageSize = p.pageSize; loadData(); }
// 方法说明：handleSend —— 处理发送
async function handleSend() {
  if (!form.phone.trim() || !form.content.trim()) { message.warning('请填写手机号和短信内容'); return; }
  sending.value = true;
  try { await sendSms({ phone: form.phone.trim(), templateCode: form.templateCode.trim() || undefined, content: form.content.trim() }); message.success('发送成功'); form.content = ''; loadData(); } catch {} finally { sending.value = false; }
}
onMounted(async () => { await loadConfig(); await loadData(); });
</script>
