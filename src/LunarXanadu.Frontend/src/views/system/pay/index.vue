<!--
  页面说明：系统管理 - 支付渠道与订单管理页（src/LunarXanadu.Frontend/src/views/system/pay/index.vue）
  对应后端：Ecosystem API 的支付接口（/pay/config 渠道配置、/pay/orders 下单/列表/模拟支付/退款）
  核心流程：顶部展示微信支付与支付宝的启用状态、运行模式及配置情况；下方按关键字/渠道/状态分页查询支付订单；
           支持创建支付订单（校验标题与金额）、Mock 渠道待支付订单模拟支付、已支付订单退款，并可查看格式化后的支付参数。
-->
<template>
  <div>
    <!-- 支付渠道状态区：展示微信支付/支付宝是否启用、当前模式（Mock/真实）以及是否已完成配置 -->
    <a-card class="page-card" :bordered="false" title="支付渠道">
      <a-space wrap>
        <a-tag v-for="item in channels" :key="item.channel" :color="item.enabled ? 'green' : 'default'">
          {{ item.channel === 'wechat' ? '微信支付' : '支付宝' }}：{{ item.enabled ? item.mode : '未启用' }}
          {{ item.enabled ? (item.configured ? '（已配置）' : '（Mock 模式免配置）') : '' }}
        </a-tag>
      </a-space>
    </a-card>

    <!-- 支付订单列表区：筛选、分页查看订单并执行创建/模拟支付/退款等操作 -->
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按订单号/商品/交易号关键字、渠道与状态筛选；创建订单按钮位于表格工具栏左侧并受 pay:order:manage 权限控制 -->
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
      </div>

      <!-- 支付订单分页表格：展示订单号、渠道、商品标题、金额、状态、交易号与创建时间；操作列含支付参数、模拟支付与退款 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('pay:order:manage')" type="primary" data-testid="pay-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            创建订单
          </a-button>
        </template>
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
              <!-- 查看支付订单的业务关联详情（关联审批、附件、消息与打印记录） -->
              <a-button
                type="link"
                size="small"
                data-testid="pay-association"
                @click="openAssociation(record)"
              >
                关联
              </a-button>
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
      </app-data-table>
    </a-card>

    <!-- 创建支付订单弹窗：宽度加宽至 1160px 并使用响应式栅格，选择渠道、填写商品标题、支付金额与备注 -->
    <a-modal
      v-model:open="modal.open"
      title="创建支付订单"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleCreate"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="支付渠道" required>
              <a-select v-model:value="form.channel" :options="channelOptions" data-testid="pay-channel" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="12">
            <a-form-item label="商品标题" required>
              <a-input v-model:value="form.subject" :maxlength="200" data-testid="pay-subject" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="支付金额（元）" required>
              <a-input-number v-model:value="form.amount" :min="0.01" :max="1000000" :precision="2" style="width: 100%" data-testid="pay-amount" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注">
              <a-textarea v-model:value="form.remark" :rows="2" :maxlength="500" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 支付参数弹窗：加宽至 760px 以格式化文本只读展示订单的渠道支付参数 -->
    <a-modal v-model:open="paramsModal.open" title="支付参数" :footer="null" width="760px">
      <pre class="params-pre">{{ paramsModal.content }}</pre>
    </a-modal>

    <!-- 业务关联详情弹窗：按支付订单 ID 聚合展示关联审批、附件、消息与打印记录 -->
    <biz-association-modal
      v-model:open="assoc.open"
      :biz-type="assoc.bizType"
      :biz-id="assoc.bizId"
    />
  </div>
</template>

<script setup>
// ===== 脚本逻辑：支付渠道配置展示、订单分页管理、模拟支付与退款 =====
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
import BizAssociationModal from '../../../components/BizAssociationModal.vue';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制订单操作按钮显隐
const can = (code) => userStore.hasPermission(code);

// 支付渠道配置列表（来自 /pay/config）：包含 channel、enabled、mode（Mock/真实）与 configured 标记
const channels = ref([]);
// 支付渠道选项：wechat=微信支付、alipay=支付宝，筛选与下单表单共用
// 选项由公共字典 pay_channel 动态加载，数组内容为接口失败时的兜底选项
const channelOptions = useDictOptions('pay_channel', [
  { value: 'wechat', label: '微信支付' },
  { value: 'alipay', label: '支付宝' },
], { valueType: 'string' });
// 订单状态选项：0=待支付、1=已支付、2=已退款、3=已关闭
// 选项由公共字典 pay_order_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('pay_order_status', [
  { value: 0, label: '待支付' },
  { value: 1, label: '已支付' },
  { value: 2, label: '已退款' },
  { value: 3, label: '已关闭' },
], { valueType: 'number' });
// 订单状态展示映射：状态码到中文标签与标签颜色，用于表格状态列
const statusMap = {
  0: { label: '待支付', color: 'orange' },
  1: { label: '已支付', color: 'green' },
  2: { label: '已退款', color: 'purple' },
  3: { label: '已关闭', color: 'default' },
};
// 查询指定渠道当前运行模式（Mock 或真实），未找到配置时默认按 Mock 处理，用于判断是否允许模拟支付
function channelMode(channel) {
  return channels.value.find((item) => item.channel === channel)?.mode || 'Mock';
}

// 订单列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页支付订单列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 列表筛选条件：keyword 模糊匹配订单号/商品标题/交易号，channel 为支付渠道，status 为订单状态
const query = reactive({ keyword: '', channel: undefined, status: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 订单表格列定义：订单号、渠道、商品标题、金额、状态、交易号、创建时间与固定右侧操作列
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

// 加载支付渠道配置：填充顶部渠道状态展示并供 channelMode 判断渠道模式，失败时清空列表
async function loadConfig() {
  try {
    const data = await getPayConfig();
    channels.value = data?.channels || [];
  } catch {
    channels.value = [];
  }
}
// 分页加载支付订单：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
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
// 表格分页变化时同步页码与每页条数并重新加载订单
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 点击查询或回车：回到第一页按当前条件重新加载订单列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 清空关键字、渠道与状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.channel = undefined;
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 创建订单弹窗状态：open 控制显隐、saving 控制确定按钮 loading
const modal = reactive({ open: false, saving: false });
// 下单表单：默认渠道微信、金额 9.9 元，提交前校验商品标题与金额
const form = reactive({ channel: 'wechat', subject: '', amount: 9.9, remark: '' });
// 重置下单表单为默认值并打开创建订单弹窗
function openCreate() {
  Object.assign(form, { channel: 'wechat', subject: '', amount: 9.9, remark: '' });
  modal.open = true;
}
// 创建支付订单：校验商品标题与金额后提交下单接口，成功后关闭弹窗并刷新订单列表
async function handleCreate() {
  // 校验商品标题非空与金额大于 0，不满足时提示并中止提交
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
    // 提交通道、商品标题、数值化金额与备注创建订单，成功后关闭弹窗并刷新列表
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
// 模拟支付：仅 Mock 模式的待支付订单可用，调用模拟支付接口把订单推进为已支付并刷新列表
async function handleMockPay(record) {
  try {
    await mockPayOrder(record.id);
    message.success('支付成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 退款：二次确认订单号与退款金额后调用退款接口，成功后刷新订单列表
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
// 支付参数弹窗状态：open 控制显隐、content 为格式化后的参数文本
const paramsModal = reactive({ open: false, content: '' });
// 展示支付参数：尝试将参数 JSON 字符串美化缩进后展示，解析失败则保留原始文本，空值显示“无支付参数”
function showParams(record) {
  let content = record.payParams || '';
  try {
    // 尝试格式化为两空格缩进 JSON 便于阅读，解析失败时保持原始文本
    content = JSON.stringify(JSON.parse(content), null, 2);
  } catch {
    // 保持原始文本。
  }
  paramsModal.content = content || '无支付参数';
  paramsModal.open = true;
}

// 业务关联详情弹窗状态：open 控制显隐，bizType 固定为 pay_order，bizId 为当前支付订单主键
const assoc = reactive({ open: false, bizType: 'pay_order', bizId: null });
// 打开支付订单的业务关联详情弹窗，展示关联审批、附件、消息与打印记录
function openAssociation(record) {
  assoc.bizType = 'pay_order';
  assoc.bizId = record.id;
  assoc.open = true;
}

// 页面挂载后先加载渠道配置，再加载订单列表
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
