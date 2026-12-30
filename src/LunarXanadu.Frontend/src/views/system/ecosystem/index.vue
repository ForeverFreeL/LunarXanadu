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

const mqttStatus = reactive({ enabled: false, mode: 'Log', host: '', port: 0, publishTopic: '', subscribeTopic: '' });
const mqttForm = reactive({ topic: '', payload: '{"eventName":"MqttTest","message":"hello mqtt"}' });
const mqttLoading = ref(false);
const mqttResult = ref(null);

const k3Status = reactive({ enabled: false, mode: 'Mock', configured: false, baseUrl: '' });
const k3Form = reactive({
  serviceName: 'Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.ExecuteBillQuery',
  parametersJson: '{}',
});
const k3Loading = ref(false);
const k3Result = ref('');

const reportStatus = reactive({ enabled: false, mode: 'Mock', configured: false, baseUrl: '' });
const reportLoading = ref(false);
const reports = ref([]);
const reportCode = ref();
const reportResult = ref(null);
const reportOptions = computed(() => reports.value.map((item) => ({ value: item.code, label: `${item.name}（${item.code}）` })));
const reportColumns = computed(() => (reportResult.value?.columns || []).map((name) => ({ title: name, dataIndex: name, key: name })));
const reportRows = computed(() => (reportResult.value?.rows || []).map((row, index) => ({ ...row, __rowKey: index })));

async function loadMqttStatus() {
  try { Object.assign(mqttStatus, (await getMqttStatus()) || {}); } catch {}
}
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

async function loadK3Status() {
  try { Object.assign(k3Status, (await getK3Status()) || {}); } catch {}
}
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

async function loadReportStatus() {
  try { Object.assign(reportStatus, (await getReportStatus()) || {}); } catch {}
}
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
