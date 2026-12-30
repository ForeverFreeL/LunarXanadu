<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/ecosystem/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div data-testid="ecosystem-page">
    <a-row :gutter="16">
      <a-col :xs="24" :lg="12">
        <a-card title="MQTT 消息适配" class="page-card" :bordered="false">
          <a-alert
            show-icon
            :type="mqttStatus.mode === 'Real' ? 'info' : 'warning'"
            :message="`状态：${mqttStatus.enabled ? '已启用' : '未启用'} / 模式：${mqttStatus.mode}`"
            :description="`Broker：${mqttStatus.host}:${mqttStatus.port}；发布主题：${mqttStatus.publishTopic}；订阅主题：${mqttStatus.subscribeTopic}`"
          />
          <a-form layout="vertical" style="margin-top: 16px">
            <a-form-item label="发布主题（留空使用默认主题）">
              <a-input v-model:value="mqttForm.topic" placeholder="lunarxanadu/events" />
            </a-form-item>
            <a-form-item label="消息内容" required>
              <a-textarea v-model:value="mqttForm.payload" :rows="3" data-testid="mqtt-payload" />
            </a-form-item>
            <a-button type="primary" :loading="mqttLoading" data-testid="mqtt-publish" @click="handleMqttPublish">
              发布消息
            </a-button>
          </a-form>
          <a-alert
            v-if="mqttResult"
            style="margin-top: 12px"
            type="success"
            show-icon
            :message="`${mqttResult.mode} 模式发布成功：主题 ${mqttResult.topic}，事件 ${mqttResult.eventName}`"
            :description="mqttResult.message"
            data-testid="mqtt-result"
          />
        </a-card>
      </a-col>

      <a-col :xs="24" :lg="12">
        <a-card title="金蝶 K3Cloud 集成" class="page-card" :bordered="false">
          <a-alert
            show-icon
            :type="k3Status.mode === 'Real' ? 'info' : 'warning'"
            :message="`状态：${k3Status.enabled ? '已启用' : '未启用'} / 模式：${k3Status.mode}`"
            :description="`BaseUrl：${k3Status.baseUrl || '未配置'}；配置：${k3Status.configured ? '已配置' : '未配置（Mock 模式免配置）'}`"
          />
          <div class="toolbar" style="margin-top: 16px">
            <a-button type="primary" :loading="k3Loading" data-testid="k3-test" @click="handleK3Test">连接测试</a-button>
          </div>
          <a-form layout="vertical">
            <a-form-item label="业务服务名">
              <a-input
                v-model:value="k3Form.serviceName"
                placeholder="Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.ExecuteBillQuery"
                data-testid="k3-service"
              />
            </a-form-item>
            <a-form-item label="参数 JSON">
              <a-textarea v-model:value="k3Form.parametersJson" :rows="3" data-testid="k3-params" />
            </a-form-item>
            <a-button :loading="k3Loading" data-testid="k3-execute" @click="handleK3Execute">执行调用</a-button>
          </a-form>
          <pre v-if="k3Result" class="result-pre" data-testid="k3-result">{{ k3Result }}</pre>
        </a-card>
      </a-col>

      <a-col :xs="24" :lg="24">
        <a-card title="ReZero 报表中心" class="page-card" :bordered="false">
          <a-alert
            show-icon
            style="margin-bottom: 16px"
            :type="reportStatus.mode === 'Real' ? 'info' : 'warning'"
            :message="`状态：${reportStatus.enabled ? '已启用' : '未启用'} / 模式：${reportStatus.mode}`"
            :description="`BaseUrl：${reportStatus.baseUrl || '未配置（Mock 模式使用内置报表）'}`"
          />
          <div class="toolbar">
            <div class="toolbar-left">
              <a-button type="primary" :loading="reportLoading" data-testid="report-load" @click="loadReports">加载报表列表</a-button>
              <a-select
                v-model:value="reportCode"
                placeholder="选择报表"
                style="width: 280px"
                :options="reportOptions"
                data-testid="report-select"
              />
              <a-button :loading="reportLoading" data-testid="report-render" @click="handleRenderReport">渲染报表</a-button>
            </div>
          </div>
          <a-table
            v-if="reportResult && reportResult.columns?.length"
            row-key="__rowKey"
            size="small"
            :columns="reportColumns"
            :data-source="reportRows"
            :pagination="false"
            :scroll="{ x: 720 }"
            data-testid="report-table"
          />
          <pre v-if="reportResult?.raw" class="result-pre" data-testid="report-raw">{{ reportResult.raw }}</pre>
        </a-card>
      </a-col>
    </a-row>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import {
  executeK3,
  getK3Status,
  getMqttStatus,
  getReportStatus,
  getReports,
  publishMqtt,
  renderReport,
  testK3Connection,
} from '../../../api/ecosystem';

// 响应式状态/监听：mqttStatus（MQTT 状态）
const mqttStatus = reactive({ enabled: false, mode: 'Log', host: '', port: 0, publishTopic: '', subscribeTopic: '' });
// 响应式状态/监听：mqttForm（MQTT 表单数据）
const mqttForm = reactive({ topic: '', payload: '{"eventName":"MqttTest","message":"hello mqtt"}' });
// 响应式状态/监听：mqttLoading（MQTT 加载状态）
const mqttLoading = ref(false);
// 响应式状态/监听：mqttResult（MQTT 结果）
const mqttResult = ref(null);

// 响应式状态/监听：k3Status（k3 状态）
const k3Status = reactive({ enabled: false, mode: 'Mock', configured: false, baseUrl: '' });
// 响应式状态/监听：k3Form（k3 表单数据）
const k3Form = reactive({
  serviceName: 'Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.ExecuteBillQuery',
  parametersJson: '{}',
});
// 响应式状态/监听：k3Loading（k3 加载状态）
const k3Loading = ref(false);
// 响应式状态/监听：k3Result（k3 结果）
const k3Result = ref('');

// 响应式状态/监听：reportStatus（report 状态）
const reportStatus = reactive({ enabled: false, mode: 'Mock', configured: false, baseUrl: '' });
// 响应式状态/监听：reportLoading（report 加载状态）
const reportLoading = ref(false);
// 响应式状态/监听：reports
const reports = ref([]);
// 响应式状态/监听：reportCode（report 编码）
const reportCode = ref();
// 响应式状态/监听：reportResult（report 结果）
const reportResult = ref(null);
// 响应式状态/监听：reportOptions（report 选项列表）
const reportOptions = computed(() => reports.value.map((item) => ({ value: item.code, label: `${item.name}（${item.code}）` })));
// 响应式状态/监听：reportColumns（report 表格列）
const reportColumns = computed(() => (reportResult.value?.columns || []).map((name) => ({ title: name, dataIndex: name, key: name })));
// 响应式状态/监听：reportRows（report 表格数据）
const reportRows = computed(() => (reportResult.value?.rows || []).map((row, index) => ({ ...row, __rowKey: index })));

// 方法说明：loadMqttStatus —— 加载 MQTT 状态
async function loadMqttStatus() {
  try { Object.assign(mqttStatus, (await getMqttStatus()) || {}); } catch {}
}
// 方法说明：handleMqttPublish —— 处理 MQTT 发布
async function handleMqttPublish() {
  if (!mqttForm.payload.trim()) {
    message.warning('请输入消息内容');
    return;
  }
  mqttLoading.value = true;
  try {
    mqttResult.value = await publishMqtt({ topic: mqttForm.topic.trim() || undefined, payload: mqttForm.payload.trim() });
    message.success('发布成功');
  } catch {} finally {
    mqttLoading.value = false;
  }
}

// 方法说明：loadK3Status —— 加载 K3 状态
async function loadK3Status() {
  try { Object.assign(k3Status, (await getK3Status()) || {}); } catch {}
}
// 方法说明：handleK3Test —— 处理 K3 测试
async function handleK3Test() {
  k3Loading.value = true;
  try {
    const data = await testK3Connection();
    k3Result.value = `${data.mode}：${data.message}`;
    message.success('连接测试完成');
  } catch {} finally {
    k3Loading.value = false;
  }
}
// 方法说明：handleK3Execute —— 处理 K3 执行
async function handleK3Execute() {
  if (!k3Form.serviceName.trim()) {
    message.warning('请输入业务服务名');
    return;
  }
  k3Loading.value = true;
  try {
    const data = await executeK3({
      serviceName: k3Form.serviceName.trim(),
      parametersJson: k3Form.parametersJson.trim() || undefined,
    });
    k3Result.value = `${data.mode}：${data.message}\n${data.raw || ''}`;
    message.success('调用完成');
  } catch {} finally {
    k3Loading.value = false;
  }
}

// 方法说明：loadReportStatus —— 加载 Report 状态
async function loadReportStatus() {
  try { Object.assign(reportStatus, (await getReportStatus()) || {}); } catch {}
}
// 方法说明：loadReports —— 加载 Reports
async function loadReports() {
  reportLoading.value = true;
  try {
    const data = await getReports();
    reports.value = data.reports || [];
    if (!reportCode.value && reports.value.length) reportCode.value = reports.value[0].code;
    reportResult.value = null;
    message.success(`加载 ${reports.value.length} 个报表`);
  } catch {} finally {
    reportLoading.value = false;
  }
}
// 方法说明：handleRenderReport —— 处理渲染 Report
async function handleRenderReport() {
  if (!reportCode.value) {
    message.warning('请先加载并选择报表');
    return;
  }
  reportLoading.value = true;
  try {
    reportResult.value = await renderReport({ code: reportCode.value });
  } catch {} finally {
    reportLoading.value = false;
  }
}

onMounted(() => {
  loadMqttStatus();
  loadK3Status();
  loadReportStatus();
});
</script>

<style scoped>
.result-pre {
  margin-top: 12px;
  padding: 10px;
  background: var(--lx-canvas-bg, #fafafa);
  border-radius: 6px;
  max-height: 220px;
  overflow: auto;
  white-space: pre-wrap;
  word-break: break-all;
}
</style>
