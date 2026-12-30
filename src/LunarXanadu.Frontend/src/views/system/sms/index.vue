<!--
  页面说明：系统管理 - 短信发送与发送日志页（src/LunarXanadu.Frontend/src/views/system/sms/index.vue）
  对应后端：Operations API 的短信接口（获取短信配置、发送短信、分页查询短信日志）
  核心流程：加载短信运行配置（Http 短信网关或 Log 模拟发送）与签名并提示；
           表单填写手机号、模板编码与内容发送短信，成功后清空内容并刷新下方发送日志；日志区支持按手机号/内容关键字分页查看。
-->
<template>
  <div>
    <!-- 短信发送卡片：展示运行模式与签名提示，提供手机号、模板编码与内容发送表单 -->
    <a-card class="page-card" :bordered="false" title="发送短信">
      <!-- 短信配置提示：展示当前是 HTTP 短信网关还是 Log 模拟发送以及短信签名 -->
      <a-alert show-icon style="margin-bottom: 16px" :type="config.mode === 'Http' ? 'info' : 'warning'"
        :message="`当前模式：${config.mode === 'Http' ? 'HTTP 短信网关' : 'Log 模拟发送'}，签名：${config.signature}`" />
      <!-- 发送表单：手机号与短信内容必填，模板编码默认 register -->
      <a-form layout="vertical">
        <a-row :gutter="16">
          <a-col :span="8"><a-form-item label="手机号" required><a-input v-model:value="form.phone" data-testid="sms-phone" /></a-form-item></a-col>
          <a-col :span="8"><a-form-item label="模板编码"><a-input v-model:value="form.templateCode" /></a-form-item></a-col>
        </a-row>
        <a-form-item label="短信内容" required><a-textarea v-model:value="form.content" :rows="3" data-testid="sms-content" /></a-form-item>
        <a-button type="primary" :loading="sending" data-testid="sms-send" @click="handleSend">发送短信</a-button>
      </a-form>
    </a-card>
    <!-- 短信发送日志区：按关键字筛选并分页查看历史短信发送记录 -->
    <a-card class="page-card" :bordered="false">
      <!-- 日志筛选工具栏：按手机号或内容关键字查询发送记录 -->
      <div class="toolbar"><div class="toolbar-left">
        <a-input v-model:value="query.keyword" placeholder="手机号 / 内容" allow-clear style="width: 220px" @press-enter="loadData" />
        <a-button type="primary" @click="loadData">查询</a-button>
      </div></div>
      <!-- 短信日志表格：展示手机号、模板、内容、发送模式、状态、发送时间与创建时间 -->
      <app-data-table @refresh="loadData" row-key="id" :columns="columns" :data-source="rows" :loading="loading" :pagination="pagination" size="small" @change="handleTableChange">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'"><a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '成功' : '失败' }}</a-tag></template>
          <template v-else-if="column.key === 'sentTime'">{{ formatTime(record.sentTime) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
        </template>
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：短信配置提示、短信发送与发送日志分页查询 =====
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { getSmsConfig, getSmsLogs, sendSms } from '../../../api/operations';
import { formatTime } from '../../../utils/format';

// 短信运行配置：mode 为 Http（HTTP 网关）或 Log（模拟发送），signature 为短信签名
const config = reactive({ mode: 'Log', signature: 'LunarXanadu' });
// 短信发送表单：手机号、模板编码（默认 register）与短信内容
const form = reactive({ phone: '', templateCode: 'register', content: '' });
// 短信发送中标记：控制发送按钮 loading，防止重复提交
const sending = ref(false);
// 短信日志列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页短信发送日志列表，由 loadData 按分页与关键字筛选获取
const rows = ref([]);
// 日志筛选条件：keyword 模糊匹配手机号或短信内容
const query = reactive({ keyword: '' });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回
const pagination = reactive({ current: 1, pageSize: 10, total: 0, showTotal: (t) => `共 ${t} 条` });
// 短信日志列定义：手机号、模板、内容、发送模式、状态、发送时间与创建时间
const columns = [
  { title: '手机号', dataIndex: 'phone', key: 'phone', width: 150 },
  { title: '模板', dataIndex: 'templateCode', key: 'templateCode', width: 120 },
  { title: '内容', dataIndex: 'content', key: 'content', ellipsis: true },
  { title: '模式', dataIndex: 'provider', key: 'provider', width: 80 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '发送时间', dataIndex: 'sentTime', key: 'sentTime', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
];
// 加载短信运行配置并合并到 config；失败时保留默认 Log 配置与签名，不阻塞页面
async function loadConfig() { try { Object.assign(config, (await getSmsConfig()) || {}); } catch {} }
// 分页加载短信日志：携带页码、每页条数与关键字筛选，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getSmsLogs({ pageIndex: pagination.current, pageSize: pagination.pageSize, keyword: query.keyword || undefined });
    rows.value = data.items || []; pagination.total = data.total || 0;
  } catch {} finally { loading.value = false; }
}
// 表格分页变化时同步页码与每页条数并重新加载短信日志
function handleTableChange(p) { pagination.current = p.current; pagination.pageSize = p.pageSize; loadData(); }
// 发送短信：校验手机号与内容非空后提交手机号、模板编码与内容，成功后清空内容并刷新发送日志
async function handleSend() {
  // 手机号与短信内容均为必填，缺失时提示并拦截发送
  if (!form.phone.trim() || !form.content.trim()) { message.warning('请填写手机号和短信内容'); return; }
  sending.value = true;
  // 提交发送请求：成功后清空内容框并刷新发送日志，便于连续发送下一条
  try { await sendSms({ phone: form.phone.trim(), templateCode: form.templateCode.trim() || undefined, content: form.content.trim() }); message.success('发送成功'); form.content = ''; loadData(); } catch {} finally { sending.value = false; }
}
// 页面挂载后先加载短信配置提示，再加载发送日志
onMounted(async () => { await loadConfig(); await loadData(); });
</script>
