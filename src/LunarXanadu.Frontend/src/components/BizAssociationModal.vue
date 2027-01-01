<!--
  文件说明：src/LunarXanadu.Frontend/src/components/BizAssociationModal.vue
  模块职责：通用“业务关联详情”弹窗组件，通过 /api/system/biz-associations/{bizType}/{bizId} 聚合展示
            任意业务对象（在线表单数据、支付订单、审批实例、系统公告）的摘要信息与关联审批记录、附件、
            支付订单、站内消息、打印记录。
  使用方式：业务列表/详情页传入 open、bizType、bizId 三个属性并监听 update:open；组件打开时自动拉取关联数据，
            支持加载中、加载失败提示、空态表格与按标签页切换查看各类关联记录。
-->
<template>
  <!-- 业务关联详情弹窗：宽屏展示摘要与五类关联标签页，无底部确认按钮 -->
  <a-modal
    v-model:open="visible"
    title="业务关联详情"
    width="1080px"
    :footer="null"
    destroy-on-close
    wrap-class-name="lx-form-modal"
  >
    <div class="biz-association" data-testid="biz-association-modal">
      <a-spin :spinning="loading">
        <!-- 加载失败提示：保留最近一次加载错误文案，提示用户关闭后重试 -->
        <a-alert
          v-if="loadError"
          :message="loadError"
          type="warning"
          show-icon
          style="margin-bottom: 12px"
        />
        <template v-if="data">
          <!-- 业务对象摘要：展示业务类型、标题、状态、创建人、创建时间与来源快照 -->
          <a-descriptions bordered size="small" :column="isMobile ? 1 : 3" :label-style="{ width: '96px' }">
            <a-descriptions-item label="业务类型">
              <a-tag color="blue">{{ bizTypeLabel }}</a-tag>
            </a-descriptions-item>
            <a-descriptions-item label="业务标题" :span="isMobile ? 1 : 2">{{ data.title || '-' }}</a-descriptions-item>
            <a-descriptions-item label="当前状态">
              <a-tag :color="statusColor">{{ data.statusText || '-' }}</a-tag>
            </a-descriptions-item>
            <a-descriptions-item label="创建人">{{ data.createBy || '-' }}</a-descriptions-item>
            <a-descriptions-item label="创建时间">{{ formatTime(data.createTime) }}</a-descriptions-item>
          </a-descriptions>

          <!-- 原始业务数据：仅表单数据等携带 dataJson 的业务对象展示，格式化 JSON 便于核对 -->
          <div v-if="prettyDataJson" class="biz-data-block">
            <div class="biz-block-title">业务数据</div>
            <pre class="biz-json" data-testid="biz-association-data">{{ prettyDataJson }}</pre>
          </div>

          <!-- 关联记录标签页：审批、附件、支付、消息、打印各有独立表格与数量标记 -->
          <a-tabs v-model:activeKey="activeTab" class="biz-tabs">
            <a-tab-pane key="approvals" :tab="`审批记录 (${data.approvals?.length || 0})`">
              <app-data-table
                :show-toolbar="false"
                :pagination="false"
                size="small"
                row-key="id"
                :columns="approvalColumns"
                :data-source="data.approvals || []"
                :scroll="{ x: 820 }"
                data-testid="biz-association-approvals-table"
              >
                <template #bodyCell="{ column, record }">
                  <template v-if="column.key === 'status'">
                    <a-tag :color="approvalStatusColor(record.status)">{{ approvalStatusText(record.status) }}</a-tag>
                  </template>
                  <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
                </template>
              </app-data-table>
            </a-tab-pane>

            <a-tab-pane key="files" :tab="`附件 (${data.files?.length || 0})`">
              <app-data-table
                :show-toolbar="false"
                :pagination="false"
                size="small"
                row-key="id"
                :columns="fileColumns"
                :data-source="data.files || []"
                :scroll="{ x: 820 }"
                data-testid="biz-association-files-table"
              >
                <template #bodyCell="{ column, record }">
                  <template v-if="column.key === 'size'">{{ formatFileSize(record.size) }}</template>
                  <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
                </template>
              </app-data-table>
            </a-tab-pane>

            <a-tab-pane key="payOrders" :tab="`支付订单 (${data.payOrders?.length || 0})`">
              <app-data-table
                :show-toolbar="false"
                :pagination="false"
                size="small"
                row-key="id"
                :columns="payOrderColumns"
                :data-source="data.payOrders || []"
                :scroll="{ x: 820 }"
                data-testid="biz-association-pay-table"
              >
                <template #bodyCell="{ column, record }">
                  <template v-if="column.key === 'amount'">￥{{ Number(record.amount).toFixed(2) }}</template>
                  <template v-else-if="column.key === 'status'">
                    <a-tag :color="payStatusColor(record.status)">{{ payStatusText(record.status) }}</a-tag>
                  </template>
                  <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
                </template>
              </app-data-table>
            </a-tab-pane>

            <a-tab-pane key="messages" :tab="`消息 (${data.messages?.length || 0})`">
              <app-data-table
                :show-toolbar="false"
                :pagination="false"
                size="small"
                row-key="id"
                :columns="messageColumns"
                :data-source="data.messages || []"
                :scroll="{ x: 820 }"
                data-testid="biz-association-messages-table"
              >
                <template #bodyCell="{ column, record }">
                  <template v-if="column.key === 'isRead'">
                    <a-tag :color="record.isRead ? 'green' : 'orange'">{{ record.isRead ? '已读' : '未读' }}</a-tag>
                  </template>
                  <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
                </template>
              </app-data-table>
            </a-tab-pane>

            <a-tab-pane key="prints" :tab="`打印记录 (${data.prints?.length || 0})`">
              <app-data-table
                :show-toolbar="false"
                :pagination="false"
                size="small"
                row-key="id"
                :columns="printColumns"
                :data-source="data.prints || []"
                :scroll="{ x: 820 }"
                data-testid="biz-association-prints-table"
              >
                <template #bodyCell="{ column, record }">
                  <template v-if="column.key === 'format'">
                    <a-tag :color="record.format === 'pdf' ? 'purple' : 'blue'">{{ (record.format || 'html').toUpperCase() }}</a-tag>
                  </template>
                  <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
                </template>
              </app-data-table>
            </a-tab-pane>
          </a-tabs>
        </template>
        <a-empty v-else-if="!loading && !loadError" description="暂无业务关联数据" />
      </a-spin>
    </div>
  </a-modal>
</template>

<script setup>
// ===== 脚本逻辑：业务关联详情加载、摘要格式化与各关联表格展示 =====
import { computed, ref, watch } from 'vue';
import { getBizAssociation } from '../api/system';
import { formatTime } from '../utils/format';
import { useIsMobile } from '../composables/useResponsive';

// 是否手机视口（≤768px）：业务关联弹窗的描述列表在手机端改为单列显示。
const isMobile = useIsMobile();

// 组件属性：open 控制弹窗显隐，bizType/bizId 指定要查询的业务对象
const props = defineProps({
  open: { type: Boolean, default: false },
  bizType: { type: String, default: '' },
  bizId: { type: [Number, String], default: null },
});
// 组件事件：关闭弹窗时通知父组件同步 open 状态
const emit = defineEmits(['update:open']);

// 弹窗显隐代理：读取 open 属性并在关闭时通过 update:open 回写父组件
const visible = computed({
  get: () => props.open,
  set: (value) => emit('update:open', value),
});

// 请求加载中标记：控制弹窗内容区 Spin 遮罩
const loading = ref(false);
// 关联聚合响应数据：包含来源对象摘要与 approvals/files/payOrders/messages/prints 列表
const data = ref(null);
// 当前激活的关联标签页：默认展示审批记录
const activeTab = ref('approvals');
// 加载失败提示文案：请求异常时在内容区顶部展示告警
const loadError = ref('');
// 请求序号：快速切换不同业务对象时丢弃过期响应，避免旧数据覆盖新弹窗
let loadSeq = 0;

// 业务类型编码到中文名称的映射，用于摘要区业务类型标签
const bizTypeLabelMap = {
  form_data: '在线表单数据',
  pay_order: '支付订单',
  approval_instance: '审批实例',
  notice: '系统公告',
};
// 当前业务类型中文名称，未知类型回退显示原始编码
const bizTypeLabel = computed(() => bizTypeLabelMap[props.bizType] || props.bizType || '-');

// 各业务类型状态码对应的标签颜色集合，统一状态语义色
const statusColorMaps = {
  form_data: ['orange', 'green', 'red', 'default'],
  pay_order: ['orange', 'green', 'blue', 'default'],
  approval_instance: ['orange', 'green', 'red', 'default'],
  notice: ['default', 'green', 'red'],
};
// 摘要区当前状态标签颜色：优先按业务类型与状态码匹配，未命中回退默认灰色
const statusColor = computed(() => {
  const colors = statusColorMaps[data.value?.bizType] || [];
  return colors[data.value?.status] || 'default';
});
// 业务原始 JSON 格式化文本：解析失败时回退原始字符串，无数据时不展示
const prettyDataJson = computed(() => {
  const raw = data.value?.dataJson;
  if (!raw) return '';
  try {
    return JSON.stringify(JSON.parse(raw), null, 2);
  } catch {
    return raw;
  }
});

// 审批记录表格列定义：实例主键、流程名称、标题、申请人、状态与创建时间
const approvalColumns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 160, ellipsis: true },
  { title: '申请标题', dataIndex: 'title', key: 'title', ellipsis: true },
  { title: '申请人', dataIndex: 'applicantName', key: 'applicantName', width: 110 },
  { title: '状态', key: 'status', width: 100 },
  { title: '创建时间', key: 'createTime', width: 160 },
];
// 附件表格列定义：文件名称、扩展名、大小、存储提供方、上传人与上传时间
const fileColumns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '文件名', dataIndex: 'originalName', key: 'originalName', ellipsis: true },
  { title: '扩展名', dataIndex: 'extension', key: 'extension', width: 90 },
  { title: '大小', key: 'size', width: 100 },
  { title: '存储', dataIndex: 'provider', key: 'provider', width: 100 },
  { title: '上传人', dataIndex: 'createBy', key: 'createBy', width: 110 },
  { title: '上传时间', key: 'createTime', width: 160 },
];
// 支付订单表格列定义：订单 ID、商户订单号、商品标题、金额、渠道、状态与创建时间
const payOrderColumns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '商户订单号', dataIndex: 'outTradeNo', key: 'outTradeNo', width: 190 },
  { title: '商品标题', dataIndex: 'subject', key: 'subject', ellipsis: true },
  { title: '金额', key: 'amount', width: 110 },
  { title: '渠道', dataIndex: 'channel', key: 'channel', width: 90 },
  { title: '状态', key: 'status', width: 90 },
  { title: '创建时间', key: 'createTime', width: 160 },
];
// 站内消息表格列定义：ID、标题、内容、接收人、已读状态与创建时间
const messageColumns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '标题', dataIndex: 'title', key: 'title', width: 190, ellipsis: true },
  { title: '内容', dataIndex: 'content', key: 'content', ellipsis: true },
  { title: '接收人', dataIndex: 'receiverName', key: 'receiverName', width: 110 },
  { title: '状态', key: 'isRead', width: 90 },
  { title: '创建时间', key: 'createTime', width: 160 },
];
// 打印记录表格列定义：ID、模板名称、模板编码、输出格式、操作人与打印时间
const printColumns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '模板名称', dataIndex: 'templateName', key: 'templateName', ellipsis: true },
  { title: '模板编码', dataIndex: 'templateCode', key: 'templateCode', width: 170, ellipsis: true },
  { title: '格式', key: 'format', width: 90 },
  { title: '操作人', dataIndex: 'createBy', key: 'createBy', width: 110 },
  { title: '打印时间', key: 'createTime', width: 160 },
];

// 审批状态码转中文文本：0 审批中、1 已通过、2 已驳回、3 已撤回，未知回退“未知”
function approvalStatusText(status) {
  return { 0: '审批中', 1: '已通过', 2: '已驳回', 3: '已撤回' }[status] || '未知';
}
// 审批状态码转标签颜色：进行中橙色、通过绿色、驳回红色、撤回默认灰色
function approvalStatusColor(status) {
  return { 0: 'orange', 1: 'green', 2: 'red', 3: 'default' }[status] || 'default';
}
// 支付订单状态码转中文文本：0 待支付、1 已支付、2 已退款、3 已关闭
function payStatusText(status) {
  return { 0: '待支付', 1: '已支付', 2: '已退款', 3: '已关闭' }[status] || '未知';
}
// 支付订单状态码转标签颜色：待支付橙色、已支付绿色、已退款蓝色、已关闭灰色
function payStatusColor(status) {
  return { 0: 'orange', 1: 'green', 2: 'blue', 3: 'default' }[status] || 'default';
}
// 字节大小格式化：按 B/KB/MB 换算并保留合适精度，用于附件列表文件名尺寸展示
function formatFileSize(size) {
  const bytes = Number(size) || 0;
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(2)} MB`;
}

// 拉取业务关联聚合数据：重置加载状态与错误提示，按请求序号写入最近一次响应
async function loadData() {
  if (!props.bizType || !props.bizId) return;
  const seq = ++loadSeq;
  loading.value = true;
  loadError.value = '';
  try {
    const result = await getBizAssociation(props.bizType, props.bizId);
    if (seq === loadSeq) {
      data.value = result || null;
    }
  } catch {
    if (seq === loadSeq) {
      data.value = null;
      loadError.value = '业务关联详情加载失败，请稍后重试';
    }
  } finally {
    if (seq === loadSeq) {
      loading.value = false;
    }
  }
}

// 监听弹窗打开或业务对象切换：打开时复位标签页并加载关联详情；关闭时递增序号丢弃在途响应
watch(
  () => [props.open, props.bizType, props.bizId],
  ([open]) => {
    if (open) {
      activeTab.value = 'approvals';
      data.value = null;
      loadData();
    } else {
      loadSeq += 1;
      loading.value = false;
    }
  },
  { immediate: true },
);
</script>

<style scoped>
/* 业务关联容器：给弹窗内容区保留合理纵向空间并避免内容贴边 */
.biz-association {
  min-height: 360px;
  padding: 4px 0;
}
/* 原始业务数据区：与摘要区保持统一间距 */
.biz-data-block {
  margin-top: 12px;
}
/* 区块标题：使用主题次级文字色与 13px 字号区分层次 */
.biz-block-title {
  font-size: 13px;
  font-weight: 600;
  margin-bottom: 8px;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
}
/* 业务数据 JSON 预览：限制高度并允许滚动，使用等宽字体与主题边框 */
.biz-json {
  margin: 0;
  max-height: 180px;
  overflow: auto;
  padding: 10px 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 6px;
  background: var(--lx-canvas-bg, #fafafa);
  font-size: 12px;
  line-height: 1.6;
  white-space: pre-wrap;
  word-break: break-all;
}
/* 标签页与摘要区间距：保留 16px 呼吸空间 */
.biz-tabs {
  margin-top: 16px;
}
</style>
