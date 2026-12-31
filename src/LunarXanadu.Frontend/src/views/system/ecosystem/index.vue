<!--
  页面说明：生态集成调试页（system/ecosystem）。
  对应后端：EcosystemController（含 MQTT、金蝶 K3Cloud、ReZero 报表等相关端点，封装在 src/api/ecosystem）。
  核心流程：① MQTT 区展示连接状态并可向指定主题发布测试消息（事件名称 + 消息内容 + 可折叠附加数据键值对，
  发送时自动组装后端所需 payload 字符串）；② 金蝶 K3Cloud 区展示启用模式与配置状态，支持连接测试和按业务服务名
  与参数键值对执行接口调用；③ ReZero 报表区加载可用报表列表、选择报表并渲染结果表格与原始报文。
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
              <a-input v-model:value="mqttForm.topic" placeholder="lunarxanadu/events" data-testid="mqtt-topic" />
            </a-form-item>
            <a-form-item label="事件名称">
              <a-input
                v-model:value="mqttForm.eventName"
                :maxlength="64"
                placeholder="留空使用默认事件名 MqttPublished"
                data-testid="mqtt-event-name"
              />
            </a-form-item>
            <a-form-item label="消息内容" required>
              <a-textarea
                v-model:value="mqttForm.message"
                :rows="3"
                :maxlength="4000"
                placeholder="请输入要发布的消息内容"
                data-testid="mqtt-message"
              />
            </a-form-item>
            <!-- 附加数据折叠区：按需展开填写额外键值对，默认收起保持表单简洁 -->
            <div class="mqtt-extra-block">
              <a-button
                type="link"
                size="small"
                class="mqtt-extra-toggle"
                data-testid="mqtt-extra-toggle"
                @click="mqttExtraOpen = !mqttExtraOpen"
              >
                {{ mqttExtraOpen ? '收起附加数据' : '展开附加数据（可选）' }}
              </a-button>
              <div v-if="mqttExtraOpen" class="mqtt-extra-panel" data-testid="mqtt-extra-panel">
                <key-value-editor
                  ref="mqttExtraRef"
                  v-model="mqttForm.extraData"
                  typed
                  testid="mqtt-extra"
                  key-placeholder="附加字段名，如 source"
                  value-placeholder-typed="附加字段值（多值用逗号分隔）"
                  add-label="添加附加数据"
                  empty-text="暂无附加数据，消息体默认包含事件名称与消息内容"
                  hint="附加数据会作为消息体的额外字段一并发布，请勿重复填写事件名称或消息内容"
                />
              </div>
            </div>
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
            <a-form-item label="调用参数">
              <!-- K3 参数编辑器：逐行填写参数名、参数类型与参数值，提交时自动组装为后端需要的参数 JSON -->
              <div class="k3-param-tip">按参数名和参数值填写需要传给金蝶服务的业务参数，无需编写 JSON</div>
              <key-value-editor
                ref="k3ParametersRef"
                v-model="k3Form.parameters"
                typed
                testid="k3-params"
                key-placeholder="参数名，如 FormId"
                value-placeholder-typed="参数值（多值用逗号分隔）"
                add-label="添加调用参数"
                empty-text="暂无调用参数，直接调用时不传参数"
                hint="参数类型支持文本、数字、布尔与多值，提交时会自动转换为后端需要的参数 JSON"
              />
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
// 键值对编辑器：用于 MQTT 附加数据与 K3 调用参数的可视化填写，替代原始 JSON 文本域。
import KeyValueEditor from '../../../components/KeyValueEditor.vue';

// MQTT 服务运行状态：enabled 是否启用、mode 运行模式（Real/Log）、host/port 为 Broker 地址及收发主题
const mqttStatus = reactive({ enabled: false, mode: 'Log', host: '', port: 0, publishTopic: '', subscribeTopic: '' });
// MQTT 发布测试表单：topic 可留空使用默认主题，eventName 为事件名称，message 为消息内容，
// extraData 为附加数据键值对象（提交时与事件名称、消息内容一起组装为后端所需的 payload JSON 字符串）
const mqttForm = reactive({ topic: '', eventName: 'MqttTest', message: 'hello mqtt', extraData: {} });
// 附加数据折叠区展开状态：默认收起，点击“展开附加数据”后显示键值对编辑器
const mqttExtraOpen = ref(false);
// MQTT 附加数据键值编辑器引用：提交前校验行级错误并取得附加数据对象
const mqttExtraRef = ref(null);
// MQTT 发布请求处理中标志
const mqttLoading = ref(false);
// 最近一次 MQTT 发布结果：含 mode、topic、eventName、message
const mqttResult = ref(null);

// 金蝶 K3Cloud 集成状态：enabled 是否启用、mode 为 Real/Mock、configured 是否已配置连接参数、baseUrl 服务地址
const k3Status = reactive({ enabled: false, mode: 'Mock', configured: false, baseUrl: '' });
// K3 调用表单：serviceName 为业务服务全名，parameters 为结构化的调用参数对象（提交时序列化为 parametersJson 字符串）
const k3Form = reactive({
  serviceName: 'Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.ExecuteBillQuery',
  parameters: { FormId: 'BD_MATERIAL' },
});
// K3 调用参数键值编辑器引用：提交前校验行级错误并取得参数对象
const k3ParametersRef = ref(null);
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
// 发布 MQTT 测试消息：先校验消息内容非空与附加数据键值行合法性，再按“事件名称 + 消息内容 + 附加数据”
// 组装为 JSON 消息体 payload 字符串（保持后端 payload 字段格式不变），主题留空时由后端使用默认发布主题。
async function handleMqttPublish() {
  const eventName = mqttForm.eventName.trim();
  const content = mqttForm.message.trim();
  if (!content) {
    message.warning('请输入消息内容');
    return;
  }
  const extraError = mqttExtraRef.value?.validate?.();
  if (extraError) {
    message.warning(`附加数据：${extraError}`);
    return;
  }
  const extraData = mqttExtraRef.value?.getValue?.() || {};
  if (Object.prototype.hasOwnProperty.call(extraData, 'message') || Object.prototype.hasOwnProperty.call(extraData, 'eventName')) {
    message.warning('附加数据中请勿重复填写事件名称或消息内容');
    return;
  }
  const body = {};
  if (eventName) body.eventName = eventName;
  body.message = content;
  Object.assign(body, extraData);
  mqttLoading.value = true;
  try {
    mqttResult.value = await publishMqtt({
      topic: mqttForm.topic.trim() || undefined,
      eventName: eventName || undefined,
      payload: JSON.stringify(body),
    });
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
// K3 业务服务调用：校验服务名与参数键值行合法性后，把参数对象序列化为 parametersJson 字符串提交，
// 结果区同时展示提示信息与后端原始报文（后端接口字段格式保持不变）。
async function handleK3Execute() {
  if (!k3Form.serviceName.trim()) {
    message.warning('请输入业务服务名');
    return;
  }
  const parameterError = k3ParametersRef.value?.validate?.();
  if (parameterError) {
    message.warning(`调用参数：${parameterError}`);
    return;
  }
  const parameters = k3ParametersRef.value?.getValue?.() || {};
  k3Loading.value = true;
  try {
    const data = await executeK3({
      serviceName: k3Form.serviceName.trim(),
      parametersJson: JSON.stringify(parameters),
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
/* MQTT 附加数据折叠区：按钮左对齐，展开后的面板保留内边距与浅色边框 */
.mqtt-extra-block {
  margin-bottom: 12px;
}
.mqtt-extra-toggle {
  padding-left: 0;
}
.mqtt-extra-panel {
  margin-top: 4px;
  padding: 10px 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
}
/* K3 调用参数说明文字：浅色小字提示填写方式 */
.k3-param-tip {
  margin-bottom: 8px;
  font-size: 12px;
  line-height: 1.5;
  color: var(--lx-text-secondary, #8c8c8c);
}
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
