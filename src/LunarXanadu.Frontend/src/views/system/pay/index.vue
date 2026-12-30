<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/pay/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false" title="支付渠道">
      <a-space wrap>
        <a-tag v-for="item in channels" :key="item.channel" :color="item.enabled ? 'green' : 'default'">
          {{ item.channel === 'wechat' ? '微信支付' : '支付宝' }}：{{ item.enabled ? item.mode : '未启用' }}
          {{ item.enabled ? (item.configured ? '（已配置）' : '（Mock 模式免配置）') : '' }}
        </a-tag>
      </a-space>
    </a-card>

    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="订单号 / 商品 / 交易号"
            allow-clear
            style="width: 240px"
            @press-enter="handleSearch"
          />
          <a-select v-model:value="query.channel" placeholder="渠道" allow-clear style="width: 130px" :options="channelOptions" />
          <a-select v-model:value="query.status" placeholder="状态" allow-clear style="width: 130px" :options="statusOptions" />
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
          <a-button v-if="can('pay:order:manage')" type="primary" data-testid="pay-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            创建订单
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'channel'">
            <a-tag :color="record.channel === 'wechat' ? 'green' : 'blue'">
              {{ record.channel === 'wechat' ? '微信支付' : '支付宝' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'amount'">￥{{ Number(record.amount).toFixed(2) }}</template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="statusMap[record.status]?.color || 'default'">
              {{ statusMap[record.status]?.label || '未知' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button type="link" size="small" @click="showParams(record)">支付参数</a-button>
              <template v-if="can('pay:order:manage')">
                <a-button
                  v-if="record.status === 0 && channelMode(record.channel) === 'Mock'"
                  type="link"
                  size="small"
                  data-testid="pay-mock"
                  @click="handleMockPay(record)"
                >
                  模拟支付
                </a-button>
                <a-button
                  v-if="record.status === 1"
                  type="link"
                  size="small"
                  danger
                  data-testid="pay-refund"
                  @click="handleRefund(record)"
                >
                  退款
                </a-button>
              </template>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      title="创建支付订单"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleCreate"
    >
      <a-form layout="vertical">
        <a-form-item label="支付渠道" required>
          <a-select v-model:value="form.channel" :options="channelOptions" data-testid="pay-channel" />
        </a-form-item>
        <a-form-item label="商品标题" required>
          <a-input v-model:value="form.subject" :maxlength="200" data-testid="pay-subject" />
        </a-form-item>
        <a-form-item label="支付金额（元）" required>
          <a-input-number v-model:value="form.amount" :min="0.01" :max="1000000" :precision="2" style="width: 100%" data-testid="pay-amount" />
        </a-form-item>
        <a-form-item label="备注">
          <a-textarea v-model:value="form.remark" :rows="2" :maxlength="500" />
        </a-form-item>
      </a-form>
    </a-modal>

    <a-modal v-model:open="paramsModal.open" title="支付参数" :footer="null" width="640px">
      <pre class="params-pre">{{ paramsModal.content }}</pre>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createPayOrder,
  getPayConfig,
  getPayOrders,
  mockPayOrder,
  refundPayOrder,
} from '../../../api/ecosystem';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：channels（渠道）
const channels = ref([]);
const channelOptions = [
  { value: 'wechat', label: '微信支付' },
  { value: 'alipay', label: '支付宝' },
];
const statusOptions = [
  { value: 0, label: '待支付' },
  { value: 1, label: '已支付' },
  { value: 2, label: '已退款' },
  { value: 3, label: '已关闭' },
];
const statusMap = {
  0: { label: '待支付', color: 'orange' },
  1: { label: '已支付', color: 'green' },
  2: { label: '已退款', color: 'purple' },
  3: { label: '已关闭', color: 'default' },
};
// 方法说明：channelMode —— 渠道模式
function channelMode(channel) {
  return channels.value.find((item) => item.channel === channel)?.mode || 'Mock';
}

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', channel: undefined, status: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
const columns = [
  { title: '订单号', dataIndex: 'outTradeNo', key: 'outTradeNo', width: 190 },
  { title: '渠道', key: 'channel', width: 100 },
  { title: '商品标题', dataIndex: 'subject', key: 'subject', ellipsis: true },
  { title: '金额', key: 'amount', width: 100 },
  { title: '状态', key: 'status', width: 90 },
  { title: '交易号', dataIndex: 'transactionId', key: 'transactionId', width: 170, ellipsis: true },
  { title: '创建时间', key: 'createTime', width: 160 },
  { title: '操作', key: 'actions', width: 210, fixed: 'right' },
];

// 方法说明：loadConfig —— 加载配置
async function loadConfig() {
  try {
    const data = await getPayConfig();
    channels.value = data?.channels || [];
  } catch {
    channels.value = [];
  }
}
// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getPayOrders({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      channel: query.channel || undefined,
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
  query.channel = undefined;
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false });
// 响应式状态/监听：form（表单数据）
const form = reactive({ channel: 'wechat', subject: '', amount: 9.9, remark: '' });
// 方法说明：openCreate —— 打开创建
function openCreate() {
  Object.assign(form, { channel: 'wechat', subject: '', amount: 9.9, remark: '' });
  modal.open = true;
}
// 方法说明：handleCreate —— 处理创建
async function handleCreate() {
  if (!form.subject.trim()) {
    message.warning('请输入商品标题');
    return;
  }
  if (!form.amount || form.amount <= 0) {
    message.warning('请输入正确的金额');
    return;
  }
  modal.saving = true;
  try {
    await createPayOrder({
      channel: form.channel,
      subject: form.subject.trim(),
      amount: Number(form.amount),
      remark: form.remark.trim() || undefined,
    });
    message.success('下单成功');
    modal.open = false;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    modal.saving = false;
  }
}
// 方法说明：handleMockPay —— 处理模拟支付
async function handleMockPay(record) {
  try {
    await mockPayOrder(record.id);
    message.success('支付成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 方法说明：handleRefund —— 处理退款
function handleRefund(record) {
  Modal.confirm({
    title: `确认对订单 ${record.outTradeNo} 退款 ￥${Number(record.amount).toFixed(2)}？`,
    okText: '退款',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await refundPayOrder(record.id);
        message.success('退款成功');
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}
// 响应式状态/监听：paramsModal（参数弹窗状态）
const paramsModal = reactive({ open: false, content: '' });
// 方法说明：showParams —— show 参数
function showParams(record) {
  let content = record.payParams || '';
  try {
    content = JSON.stringify(JSON.parse(content), null, 2);
  } catch {
    // 保持原始文本。
  }
  paramsModal.content = content || '无支付参数';
  paramsModal.open = true;
}

onMounted(async () => {
  await loadConfig();
  await loadData();
});
</script>

<style scoped>
.params-pre {
  white-space: pre-wrap;
  word-break: break-all;
  max-height: 360px;
  overflow: auto;
  margin: 0;
}
</style>
