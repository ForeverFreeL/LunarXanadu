<!--
  页面说明：生态集成调试页（system/ecosystem）。
  对应后端：EcosystemController（含 MQTT、金蝶 K3Cloud、ReZero 报表等相关端点，封装在 src/api/ecosystem）。
  核心流程：① MQTT 区展示连接状态并可向指定主题发布测试消息；② 金蝶 K3Cloud 区展示启用模式与配置状态，
  支持连接测试和按业务服务名/参数 JSON 执行接口调用；③ ReZero 报表区加载可用报表列表、选择报表并渲染结果表格与原始报文。
  各区域顶部提示当前处于 Real 真实模式还是 Mock/Log 模拟模式。
-->
<template>
  <div data-testid="ecosystem-page">
    <a-row :gutter="16">
      <a-col :xs="24" :lg="12">
        <!-- MQTT 消息适配卡片：展示 Broker/主题状态并提供主题与 payload 的发布测试表单 -->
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
        <!-- 金蝶 K3Cloud 集成卡片：连接测试按钮、业务服务名与参数 JSON 调用表单，下方展示调用原始结果 -->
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
        <!-- ReZero 报表中心卡片：加载报表清单、选择报表编码渲染，结果以动态列表格与原始文本展示 -->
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
          <app-data-table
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

// MQTT 服务运行状态：enabled 是否启用、mode 运行模式（Real/Log）、host/port 为 Broker 地址及收发主题
const mqttStatus = reactive({ enabled: false, mode: 'Log', host: '', port: 0, publishTopic: '', subscribeTopic: '' });
// MQTT 发布测试表单：topic 可留空使用默认主题，payload 为消息体（默认带 eventName/MqttTest 的 JSON）
const mqttForm = reactive({ topic: '', payload: '{"eventName":"MqttTest","message":"hello mqtt"}' });
// MQTT 发布请求处理中标志
const mqttLoading = ref(false);
// 最近一次 MQTT 发布结果：含 mode、topic、eventName、message
const mqttResult = ref(null);

// 金蝶 K3Cloud 集成状态：enabled 是否启用、mode 为 Real/Mock、configured 是否已配置连接参数、baseUrl 服务地址
const k3Status = reactive({ enabled: false, mode: 'Mock', configured: false, baseUrl: '' });
// K3 调用表单：serviceName 为业务服务全名，parametersJson 为传给该服务的参数 JSON 字符串
const k3Form = reactive({
  serviceName: 'Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.ExecuteBillQuery',
  parametersJson: '{}',
});
// K3 连接测试与执行调用共用的处理中标志
const k3Loading = ref(false);
// K3 调用/测试结果文本，展示模式、提示信息及原始响应
const k3Result = ref('');

// ReZero 报表集成状态：enabled 是否启用、mode 为 Real/Mock、configured 是否配置、baseUrl 报表服务地址
const reportStatus = reactive({ enabled: false, mode: 'Mock', configured: false, baseUrl: '' });
// 报表列表加载与报表渲染共用的处理中标志
const reportLoading = ref(false);
// 后端返回的可选报表清单（含 code、name 等字段）
const reports = ref([]);
// 当前下拉选中的报表编码，渲染报表时作为 code 参数提交
const reportCode = ref();
// 最近一次报表渲染结果：含 columns 列名数组、rows 数据行、raw 原始响应
const reportResult = ref(null);
// 报表下拉选项：把报表清单映射为“名称（编码）”格式的 value/label
const reportOptions = computed(() => reports.value.map((item) => ({ value: item.code, label: `${item.name}（${item.code}）` })));
// 报表结果表格列：根据渲染返回的 columns 动态生成同名字段列
const reportColumns = computed(() => (reportResult.value?.columns || []).map((name) => ({ title: name, dataIndex: name, key: name })));
// 报表结果表格行：为每行补充前端唯一 key __rowKey，避免无 id 字段时表格 key 冲突
const reportRows = computed(() => (reportResult.value?.rows || []).map((row, index) => ({ ...row, __rowKey: index })));

// 加载 MQTT 状态，回填顶部状态提示（模拟模式下用警告色提示）
async function loadMqttStatus() {
  try { Object.assign(mqttStatus, (await getMqttStatus()) || {}); } catch {}
}
// 发布 MQTT 测试消息：校验消息体非空，主题留空时传 undefined 由后端使用默认发布主题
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

// 加载金蝶 K3Cloud 集成状态，用于顶部启用/模式/配置提示
async function loadK3Status() {
  try { Object.assign(k3Status, (await getK3Status()) || {}); } catch {}
}
// K3 连接测试：调用测试端点并把模式与提示信息写入结果区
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
// K3 业务服务调用：校验服务名后提交参数 JSON，结果区同时展示提示信息与后端原始报文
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

// 加载 ReZero 报表集成状态，用于顶部启用/模式/地址提示
async function loadReportStatus() {
  try { Object.assign(reportStatus, (await getReportStatus()) || {}); } catch {}
}
// 加载可用报表清单：保存列表，默认选中第一个未选择过的报表，并清空上次渲染结果
async function loadReports() {
  reportLoading.value = true;
  try {
    const data = await getReports();
    reports.value = data.reports || [];
    // 已选报表时不覆盖用户选择；首次加载则默认选中第一张报表
    if (!reportCode.value && reports.value.length) reportCode.value = reports.value[0].code;
    reportResult.value = null;
    message.success(`加载 ${reports.value.length} 个报表`);
  } catch {} finally {
    reportLoading.value = false;
  }
}
// 渲染所选报表：未选择报表时提示先加载，成功后结果驱动动态表格与原始文本展示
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

// 页面挂载时并行查询三个集成模块的运行状态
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
