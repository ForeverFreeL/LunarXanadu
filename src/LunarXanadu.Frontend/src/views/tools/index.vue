<!--
  小工具集页面（tools/index.vue）
  业务定位：集中提供 9 个常用开发/安全工具标签页：Base64 编解码、URL 编解码、MD5/SHA 系列哈希、
  国密 SM3 摘要、SM4 CBC/ECB 加解密、SM2 密钥对/签名验签/加解密、UUID 与雪花 ID 生成、
  二维码 SVG 生成以及 APIJSON 白名单查询。
  交互流程：每个工具拥有独立输入/输出响应式状态，点击操作按钮调用对应后端接口并将结果写入只读输出框；
  APIJSON 查询通过可视化构造器选择数据表、返回字段、排序与过滤条件自动组装请求，无需用户手写 JSON；
  前端负责空输入拦截、构造器参数校验、二维码内容非空提示与错误时清空输出，错误提示统一由拦截器展示。
-->
<template>
  <div data-testid="tools-page" class="tools-page">
    <!-- 页面标题区：统一小工具入口的视觉层级 -->
    <div class="tools-header">
      <div>
        <div class="tools-title">小工具</div>
        <div class="tools-desc">常用编码、摘要、国密算法、标识生成与数据查询工具，每个标签页聚焦一个工具</div>
      </div>
    </div>

    <!-- 标签页区域：每个标签页仅展示一个工具，避免页面纵向过长和卡片错位 -->
    <a-card class="tool-tabs-card" :bordered="false">
      <a-tabs v-model:activeKey="activeToolTab" class="tool-tabs">
        <!-- 标签页 1：Base64 编解码 -->
        <a-tab-pane key="base64">
          <template #tab>
            <span data-testid="tool-tab-base64">Base64</span>
          </template>
          <div class="tool-panel">
            <div class="tool-panel-head">
              <div class="tool-panel-title">Base64 编解码</div>
              <div class="tool-panel-desc">将文本编码为 Base64 或将 Base64 字符串解码回原文</div>
            </div>
            <div class="field-label">输入内容</div>
            <a-textarea
              v-model:value="base64.input"
              :rows="6"
              placeholder="输入原文或 Base64 字符串"
              data-testid="tool-base64-input"
            />
            <div class="tool-actions">
              <a-button type="primary" data-testid="tool-base64-encode" @click="doBase64Encode">编码</a-button>
              <a-button data-testid="tool-base64-decode" @click="doBase64Decode">解码</a-button>
            </div>
            <div class="field-label">输出结果</div>
            <a-textarea
              :value="base64.output"
              :rows="6"
              readonly
              placeholder="结果"
              data-testid="tool-base64-output"
            />
          </div>
        </a-tab-pane>

        <!-- 标签页 2：URL 编解码 -->
        <a-tab-pane key="url">
          <template #tab>
            <span data-testid="tool-tab-url">URL</span>
          </template>
          <div class="tool-panel">
            <div class="tool-panel-head">
              <div class="tool-panel-title">URL 编解码</div>
              <div class="tool-panel-desc">对 URL 或文本执行 encodeURIComponent / decodeURIComponent 编解码</div>
            </div>
            <div class="field-label">输入内容</div>
            <a-textarea
              v-model:value="urlTool.input"
              :rows="6"
              placeholder="输入文本或 URL 编码字符串"
            />
            <div class="tool-actions">
              <a-button type="primary" @click="doUrlEncode">编码</a-button>
              <a-button @click="doUrlDecode">解码</a-button>
            </div>
            <div class="field-label">输出结果</div>
            <a-textarea :value="urlTool.output" :rows="6" readonly placeholder="结果" />
          </div>
        </a-tab-pane>

        <!-- 标签页 3：哈希计算 -->
        <a-tab-pane key="hash">
          <template #tab>
            <span data-testid="tool-tab-hash">哈希</span>
          </template>
          <div class="tool-panel">
            <div class="tool-panel-head">
              <div class="tool-panel-title">哈希计算</div>
              <div class="tool-panel-desc">支持 MD5、SHA1、SHA256、SHA512 摘要计算，输出十六进制结果</div>
            </div>
            <div class="field-label">输入内容</div>
            <a-textarea v-model:value="hash.input" :rows="6" placeholder="输入待计算文本" />
            <div class="tool-actions">
              <a-select v-model:value="hash.algorithm" style="width: 140px" :options="hashOptions" />
              <a-button type="primary" @click="doHash">计算</a-button>
            </div>
            <div class="field-label">输出结果</div>
            <a-textarea :value="hash.output" :rows="6" readonly placeholder="哈希结果（十六进制）" />
          </div>
        </a-tab-pane>

        <!-- 标签页 4：国密 SM3 摘要 -->
        <a-tab-pane key="sm3">
          <template #tab>
            <span data-testid="tool-tab-sm3">SM3 摘要</span>
          </template>
          <div class="tool-panel">
            <div class="tool-panel-head">
              <div class="tool-panel-title">国密 SM3 摘要</div>
              <div class="tool-panel-desc">使用 SM3 密码杂凑算法计算文本摘要，输出十六进制字符串</div>
            </div>
            <div class="field-label">输入内容</div>
            <a-textarea v-model:value="sm3Tool.input" :rows="6" placeholder="输入待计算文本" data-testid="tool-sm3-input" />
            <div class="tool-actions">
              <a-button type="primary" data-testid="tool-sm3-btn" @click="doSm3">计算 SM3</a-button>
            </div>
            <div class="field-label">输出结果</div>
            <a-textarea :value="sm3Tool.output" :rows="6" readonly placeholder="SM3 摘要（十六进制）" data-testid="tool-sm3-output" />
          </div>
        </a-tab-pane>

        <!-- 标签页 5：国密 SM4 加解密 -->
        <a-tab-pane key="sm4">
          <template #tab>
            <span data-testid="tool-tab-sm4">SM4 加解密</span>
          </template>
          <div class="tool-panel">
            <div class="tool-panel-head">
              <div class="tool-panel-title">国密 SM4 加解密</div>
              <div class="tool-panel-desc">支持 CBC / ECB 模式的对称加解密，密钥与初始向量支持十六进制或字符格式</div>
            </div>
            <div class="field-label">输入内容</div>
            <a-textarea v-model:value="sm4Tool.input" :rows="4" placeholder="输入明文或十六进制密文" data-testid="tool-sm4-input" />
            <div class="tool-actions">
              <a-select v-model:value="sm4Tool.mode" style="width: 100px">
                <a-select-option value="CBC">CBC</a-select-option>
                <a-select-option value="ECB">ECB</a-select-option>
              </a-select>
              <a-input v-model:value="sm4Tool.key" placeholder="密钥（32 位十六进制或 16 字符）" style="flex: 1; min-width: 180px" data-testid="tool-sm4-key" />
            </div>
            <div v-if="sm4Tool.mode === 'CBC'" class="tool-actions">
              <a-input v-model:value="sm4Tool.iv" placeholder="初始向量 Iv（32 位十六进制或 16 字符）" data-testid="tool-sm4-iv" />
            </div>
            <div class="tool-actions">
              <a-button type="primary" data-testid="tool-sm4-encrypt" @click="doSm4Encrypt">加密</a-button>
              <a-button data-testid="tool-sm4-decrypt" @click="doSm4Decrypt">解密</a-button>
            </div>
            <div class="field-label">输出结果</div>
            <a-textarea :value="sm4Tool.output" :rows="4" readonly placeholder="结果" data-testid="tool-sm4-output" />
          </div>
        </a-tab-pane>

        <!-- 标签页 6：国密 SM2 签名与加解密 -->
        <a-tab-pane key="sm2">
          <template #tab>
            <span data-testid="tool-tab-sm2">SM2</span>
          </template>
          <div class="tool-panel tool-panel-wide">
            <div class="tool-panel-head">
              <div class="tool-panel-title">国密 SM2 签名与加解密</div>
              <div class="tool-panel-desc">生成密钥对后，可对待处理文本执行签名、验签、加密与解密操作</div>
            </div>
            <a-row :gutter="[16, 16]">
              <!-- SM2 左侧：待处理文本与操作按钮 -->
              <a-col :xs="24" :lg="10">
                <div class="field-label">输入内容</div>
                <a-textarea v-model:value="sm2Tool.text" :rows="6" placeholder="输入待签名或加密文本" data-testid="tool-sm2-input" />
                <div class="tool-actions">
                  <a-button type="primary" data-testid="tool-sm2-keypair" @click="doSm2KeyPair">生成密钥对</a-button>
                  <a-button data-testid="tool-sm2-sign" @click="doSm2Sign">签名</a-button>
                  <a-button data-testid="tool-sm2-verify" @click="doSm2Verify">验签</a-button>
                  <a-button data-testid="tool-sm2-encrypt" @click="doSm2Encrypt">加密</a-button>
                  <a-button data-testid="tool-sm2-decrypt" @click="doSm2Decrypt">解密</a-button>
                </div>
              </a-col>
              <!-- SM2 右侧：密钥、签名、密文与结果 -->
              <a-col :xs="24" :lg="14">
                <a-row :gutter="[12, 12]">
                  <a-col :xs="24" :lg="12">
                    <div class="field-label">私钥</div>
                    <a-textarea
                      v-model:value="sm2Tool.privateKey"
                      :rows="2"
                      placeholder="私钥（64 位十六进制）"
                      data-testid="tool-sm2-private"
                    />
                  </a-col>
                  <a-col :xs="24" :lg="12">
                    <div class="field-label">公钥</div>
                    <a-textarea
                      v-model:value="sm2Tool.publicKey"
                      :rows="2"
                      placeholder="公钥（128 位十六进制）"
                      data-testid="tool-sm2-public"
                    />
                  </a-col>
                  <a-col :xs="24" :lg="12">
                    <div class="field-label">签名结果</div>
                    <a-textarea
                      v-model:value="sm2Tool.signature"
                      :rows="2"
                      placeholder="签名结果（128 位十六进制）"
                      data-testid="tool-sm2-signature"
                    />
                  </a-col>
                  <a-col :xs="24" :lg="12">
                    <div class="field-label">密文</div>
                    <a-textarea
                      v-model:value="sm2Tool.cipher"
                      :rows="2"
                      placeholder="密文（十六进制，C1C3C2）"
                      data-testid="tool-sm2-cipher"
                    />
                  </a-col>
                  <a-col :xs="24">
                    <div class="field-label">验签或解密结果</div>
                    <a-textarea
                      :value="sm2Tool.output"
                      :rows="2"
                      readonly
                      placeholder="验签或解密结果"
                      data-testid="tool-sm2-output"
                    />
                  </a-col>
                </a-row>
              </a-col>
            </a-row>
          </div>
        </a-tab-pane>

        <!-- 标签页 7：UUID / 雪花 ID -->
        <a-tab-pane key="id">
          <template #tab>
            <span data-testid="tool-tab-id">ID 生成</span>
          </template>
          <div class="tool-panel">
            <div class="tool-panel-head">
              <div class="tool-panel-title">UUID / 雪花 ID</div>
              <div class="tool-panel-desc">批量生成标准 UUID 或后端分布式雪花 ID</div>
            </div>
            <div class="field-label">生成数量与类型</div>
            <div class="tool-actions">
              <a-input-number v-model:value="idTool.count" :min="1" :max="100" style="width: 140px" />
              <a-button type="primary" data-testid="tool-uuid-btn" @click="doUuid">生成 UUID</a-button>
              <a-button @click="doSnowflake">生成雪花 ID</a-button>
            </div>
            <!-- ID 生成结果区：按行展示批量生成的 UUID 或雪花 ID -->
            <div class="field-label">生成结果</div>
            <a-textarea :value="idTool.output" :rows="10" readonly placeholder="生成结果" />
          </div>
        </a-tab-pane>

        <!-- 标签页 8：二维码生成 -->
        <a-tab-pane key="qr">
          <template #tab>
            <span data-testid="tool-tab-qr">二维码</span>
          </template>
          <div class="tool-panel">
            <div class="tool-panel-head">
              <div class="tool-panel-title">二维码生成</div>
              <div class="tool-panel-desc">将文本或链接生成 SVG 二维码，可用于扫码登录、分享链接等场景</div>
            </div>
            <!-- 二维码内容输入与生成操作区 -->
            <div class="field-label">二维码内容</div>
            <a-textarea v-model:value="qrTool.input" :rows="4" placeholder="输入二维码内容，如 https://example.com" data-testid="tool-qr-input" />
            <div class="tool-actions">
              <a-button type="primary" data-testid="tool-qr-btn" @click="doQrCode">生成二维码</a-button>
            </div>
            <!-- 二维码预览区：接口返回 SVG 后直接渲染，未生成时展示占位提示 -->
            <div v-if="qrTool.svg" class="qr-preview" data-testid="tool-qr-output" v-html="qrTool.svg" />
            <div v-else class="qr-empty">生成后在此预览二维码</div>
          </div>
        </a-tab-pane>

        <!-- 标签页 9：APIJSON 查询 -->
        <a-tab-pane key="apijson">
          <template #tab>
            <span data-testid="tool-tab-apijson">APIJSON</span>
          </template>
          <div class="tool-panel tool-panel-wide">
            <div class="tool-panel-head">
              <div class="tool-panel-title">数据表查询</div>
              <div class="tool-panel-desc">选择数据表、返回字段、排序方式与过滤条件即可查询白名单数据，无需编写任何 JSON 或查询语句</div>
            </div>
            <!-- 查询区分栏：左侧通过可视化查询构造器配置条件，右侧查看格式化查询结果 -->
            <a-row :gutter="[16, 16]">
              <a-col :xs="24" :lg="12">
                <api-json-query-builder ref="apiJsonBuilderRef" />
                <div class="tool-actions">
                  <a-button type="primary" data-testid="tool-apijson-btn" @click="doApiJson">查询</a-button>
                </div>
              </a-col>
              <a-col :xs="24" :lg="12">
                <div class="field-label">查询结果</div>
                <pre class="json-preview" data-testid="tool-apijson-output">{{ apiJsonTool.output }}</pre>
              </a-col>
            </a-row>
          </div>
        </a-tab-pane>
      </a-tabs>
    </a-card>
  </div>
</template>

<script setup>
import { reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import {
  apiJsonQuery,
  decodeBase64,
  decodeUrl,
  encodeBase64,
  encodeUrl,
  getSnowflakeIds,
  generateQrCode,
  getUuids,
  hashText,
  sm2Decrypt,
  sm2Encrypt,
  sm2KeyPair,
  sm2Sign,
  sm2Verify,
  sm3Hash,
  sm4Decrypt,
  sm4Encrypt,
} from '../../api/operations';
// APIJSON 可视化查询构造器：以数据表、返回字段、排序与过滤条件表单替代原始 JSON 文本域。
import ApiJsonQueryBuilder from '../../components/ApiJsonQueryBuilder.vue';

// 当前激活的工具标签页 key：默认打开 Base64 编解码，切换时仅渲染对应当前工具面板。
const activeToolTab = ref('base64');

// Base64 工具状态：input 为待编码文本或待解码 Base64，output 为接口计算结果。
const base64 = reactive({ input: 'LunarXanadu', output: '' });
// URL 编解码工具状态：input 为原文或 URL 编码串，output 为编解码结果。
const urlTool = reactive({ input: '', output: '' });
// 哈希工具状态：algorithm 为所选摘要算法（默认 SHA256），output 为十六进制摘要。
const hash = reactive({ input: '', algorithm: 'SHA256', output: '' });
// ID 生成工具状态：count 为批量数量（1-100），output 为换行拼接的 UUID 或雪花 ID。
const idTool = reactive({ count: 3, output: '' });
// SM3 摘要工具状态：input 为待摘要文本，output 为十六进制 SM3 摘要。
const sm3Tool = reactive({ input: '', output: '' });
// SM4 加解密工具状态：mode 选择 CBC/ECB，key/iv 支持 32 位十六进制或 16 字符，
// 示例默认值用于演示，output 为十六进制密文或解密明文。
const sm4Tool = reactive({
  input: '',
  mode: 'CBC',
  key: '0123456789abcdeffedcba9876543210',
  iv: '00000000000000000000000000000000',
  output: '',
});
// 二维码工具状态：input 为二维码文本/链接，svg 为后端生成的 SVG 字符串用于预览渲染。
const qrTool = reactive({ input: 'https://example.com', svg: '' });
// APIJSON 查询工具状态：output 为查询结果格式化 JSON 文本，请求结构由可视化构造器组件内部生成。
const apiJsonTool = reactive({ output: '' });
// APIJSON 查询构造器组件引用：查询前调用 validate() 与 getValue() 获取自动组装好的请求对象。
const apiJsonBuilderRef = ref(null);
// SM2 工具状态：包含待处理文本、十六进制私钥/公钥、签名结果、C1C3C2 密文及验签/解密输出。
const sm2Tool = reactive({
  text: 'LunarXanadu SM2',
  privateKey: '',
  publicKey: '',
  signature: '',
  cipher: '',
  output: '',
});
// 哈希算法下拉选项：MD5、SHA1、SHA256、SHA512。
const hashOptions = [
  { value: 'MD5', label: 'MD5' },
  { value: 'SHA1', label: 'SHA1' },
  { value: 'SHA256', label: 'SHA256' },
  { value: 'SHA512', label: 'SHA512' },
];

// Base64 编码：输入非空时调用后端编码接口，结果写入输出框；异常时清空输出（错误由拦截器提示）。
async function doBase64Encode() {
  if (!base64.input) {
    return;
  }
  try {
    const data = await encodeBase64({ text: base64.input });
    base64.output = data.result;
  } catch {
    base64.output = '';
  }
}

// Base64 解码：将输入当作 Base64 字符串调用后端解码为原文；异常时清空输出避免展示旧结果。
async function doBase64Decode() {
  if (!base64.input) {
    return;
  }
  try {
    const data = await decodeBase64({ text: base64.input });
    base64.output = data.result;
  } catch {
    base64.output = '';
  }
}

// URL 编码：使用 encodeURIComponent 语义对输入文本编码并写入输出框。
async function doUrlEncode() {
  if (!urlTool.input) {
    return;
  }
  try {
    const data = await encodeUrl({ text: urlTool.input });
    urlTool.output = data.result;
  } catch {
    urlTool.output = '';
  }
}

// URL 解码：对 URL 编码字符串执行 decodeURIComponent 解码并写入输出框。
async function doUrlDecode() {
  if (!urlTool.input) {
    return;
  }
  try {
    const data = await decodeUrl({ text: urlTool.input });
    urlTool.output = data.result;
  } catch {
    urlTool.output = '';
  }
}

// 哈希计算：按当前选择的算法（MD5/SHA1/SHA256/SHA512）计算输入文本的十六进制摘要。
async function doHash() {
  if (!hash.input) {
    return;
  }
  try {
    const data = await hashText({ text: hash.input, algorithm: hash.algorithm });
    hash.output = data.result;
  } catch {
    hash.output = '';
  }
}

// 批量生成标准 UUID：按 idTool.count 请求后端生成，返回数组逐行展示。
async function doUuid() {
  try {
    const data = await getUuids(idTool.count);
    idTool.output = (data || []).join('\n');
  } catch {
    idTool.output = '';
  }
}

// 批量生成后端分布式雪花 ID：按 idTool.count 请求并逐行展示结果。
async function doSnowflake() {
  try {
    const data = await getSnowflakeIds(idTool.count);
    idTool.output = (data || []).join('\n');
  } catch {
    idTool.output = '';
  }
}

// 计算国密 SM3 摘要：输入非空时调用后端 sm3Hash 并输出十六进制摘要。
async function doSm3() {
  if (!sm3Tool.input) {
    return;
  }
  try {
    const data = await sm3Hash({ text: sm3Tool.input });
    sm3Tool.output = data.result;
  } catch {
    sm3Tool.output = '';
  }
}

// SM4 加密：按所选 CBC/ECB 模式与密钥加密输入；仅 CBC 模式需要传初始向量 iv，ECB 时显式置空不传。
async function doSm4Encrypt() {
  if (!sm4Tool.input) {
    return;
  }
  try {
    const data = await sm4Encrypt({
      text: sm4Tool.input,
      key: sm4Tool.key,
      mode: sm4Tool.mode,
      iv: sm4Tool.mode === 'CBC' ? sm4Tool.iv : undefined,
    });
    sm4Tool.output = data.result;
  } catch {
    sm4Tool.output = '';
  }
}

// SM4 解密：按所选模式与密钥解密输入（明文或十六进制密文），仅 CBC 模式携带 iv 参数。
async function doSm4Decrypt() {
  if (!sm4Tool.input) {
    return;
  }
  try {
    const data = await sm4Decrypt({
      text: sm4Tool.input,
      key: sm4Tool.key,
      mode: sm4Tool.mode,
      iv: sm4Tool.mode === 'CBC' ? sm4Tool.iv : undefined,
    });
    sm4Tool.output = data.result;
  } catch {
    sm4Tool.output = '';
  }
}

// 生成二维码：先拦截空白内容并提示，再以 240px 尺寸调用后端生成 SVG，写入预览区；失败清空旧二维码。
async function doQrCode() {
  if (!qrTool.input.trim()) {
    message.warning('请输入二维码内容');
    return;
  }
  try {
    const data = await generateQrCode(qrTool.input.trim(), 240);
    qrTool.svg = data.svg || '';
  } catch {
    qrTool.svg = '';
  }
}

// 执行数据表查询：先用可视化构造器校验表单并生成请求对象（表单未完善时提示并终止），
// 调用 apiJsonQuery 后将返回对象以两空格缩进格式化展示；失败清空结果。
async function doApiJson() {
  const builder = apiJsonBuilderRef.value;
  if (!builder) return;
  const error = builder.validate();
  if (error) {
    message.warning(error);
    return;
  }
  const payload = builder.getValue();
  if (!payload) {
    message.warning('请先完善查询条件');
    return;
  }
  try {
    const data = await apiJsonQuery(payload);
    apiJsonTool.output = JSON.stringify(data, null, 2);
  } catch {
    apiJsonTool.output = '';
  }
}

// 生成 SM2 密钥对：保存后端返回的十六进制私钥/公钥，同时清空旧的签名与密文避免与新密钥不匹配，
// 输出“密钥对已生成”作为状态反馈。
async function doSm2KeyPair() {
  try {
    const data = await sm2KeyPair();
    sm2Tool.privateKey = data.privateKey;
    sm2Tool.publicKey = data.publicKey;
    sm2Tool.signature = '';
    sm2Tool.cipher = '';
    sm2Tool.output = '密钥对已生成';
  } catch {
    sm2Tool.output = '';
  }
}

// SM2 签名：需要待签名文本与私钥，调用后端用私钥签名，将签名结果写入 signature 并提示签名成功。
async function doSm2Sign() {
  if (!sm2Tool.text || !sm2Tool.privateKey) {
    return;
  }
  try {
    const data = await sm2Sign({ text: sm2Tool.text, privateKey: sm2Tool.privateKey });
    sm2Tool.signature = data.result;
    sm2Tool.output = '签名成功';
  } catch {
    sm2Tool.output = '';
  }
}

// SM2 验签：需要文本、公钥与已有签名，调用后端校验签名有效性，在输出框显示“验签通过/验签失败”。
async function doSm2Verify() {
  if (!sm2Tool.text || !sm2Tool.publicKey || !sm2Tool.signature) {
    return;
  }
  try {
    const valid = await sm2Verify({
      text: sm2Tool.text,
      publicKey: sm2Tool.publicKey,
      signature: sm2Tool.signature,
    });
    sm2Tool.output = valid ? '验签通过' : '验签失败';
  } catch {
    sm2Tool.output = '';
  }
}

// SM2 加密：需要待加密文本与公钥，调用后端加密后将 C1C3C2 密文写入 cipher 输入框并提示加密成功。
async function doSm2Encrypt() {
  if (!sm2Tool.text || !sm2Tool.publicKey) {
    return;
  }
  try {
    const data = await sm2Encrypt({ text: sm2Tool.text, publicKey: sm2Tool.publicKey });
    sm2Tool.cipher = data.result;
    sm2Tool.output = '加密成功';
  } catch {
    sm2Tool.output = '';
  }
}

// SM2 解密：需要密文与私钥，调用后端解密后在输出框展示明文结果。
async function doSm2Decrypt() {
  if (!sm2Tool.cipher || !sm2Tool.privateKey) {
    return;
  }
  try {
    const data = await sm2Decrypt({ cipher: sm2Tool.cipher, privateKey: sm2Tool.privateKey });
    sm2Tool.output = data.result;
  } catch {
    sm2Tool.output = '';
  }
}
</script>

<style scoped>
/* 页面整体容器：统一标题区与标签卡片之间的垂直间距 */
.tools-page {
  display: flex;
  flex-direction: column;
  gap: 16px;
}

/* 页面标题区 */
.tools-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 16px 20px;
  border-radius: 10px;
  background: var(--lx-bg-container, #fff);
  border: 1px solid var(--lx-border, #f0f0f0);
}
.tools-title {
  font-size: 18px;
  font-weight: 600;
  line-height: 26px;
}
.tools-desc {
  margin-top: 4px;
  font-size: 13px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}

/* 标签页外层卡片：保留统一内边距并让标签栏可横向滚动 */
.tool-tabs-card {
  border-radius: 10px;
}
.tool-tabs-card :deep(.ant-card-body) {
  padding: 8px 20px 20px;
}
.tool-tabs :deep(.ant-tabs-nav) {
  margin-bottom: 16px;
}

/* 单个工具面板：限制最大宽度，保持内容区阅读舒适 */
.tool-panel {
  width: 100%;
  max-width: 960px;
  padding: 4px 0;
}
.tool-panel-wide {
  max-width: 1180px;
}

/* 面板标题与说明：每个标签页只对应一个工具 */
.tool-panel-head {
  margin-bottom: 16px;
  padding-bottom: 12px;
  border-bottom: 1px solid var(--lx-border, #f0f0f0);
}
.tool-panel-title {
  font-size: 16px;
  font-weight: 600;
  line-height: 24px;
}
.tool-panel-desc {
  margin-top: 4px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}

/* 输入/输出字段标签 */
.field-label {
  margin-bottom: 6px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}

/* 工具操作按钮区：自动换行避免窄屏溢出 */
.tool-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin: 12px 0;
  align-items: center;
}

/* 二维码预览区：保持白底以保证扫码可识别 */
.qr-preview {
  display: flex;
  justify-content: center;
  align-items: center;
  padding: 16px;
  background: #fff;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
}
.qr-preview :deep(svg) {
  width: 220px;
  height: 220px;
}
.qr-empty {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 220px;
  border: 1px dashed var(--lx-border, #d9d9d9);
  border-radius: 8px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}

/* APIJSON 结果预览区：等宽字体、可滚动 */
.json-preview {
  margin: 0;
  min-height: 276px;
  max-height: 420px;
  overflow: auto;
  padding: 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
  white-space: pre-wrap;
  word-break: break-all;
  font-size: 12px;
  line-height: 1.6;
}

/* 小屏幕下调整标题区与标签页内边距 */
@media (max-width: 768px) {
  .tools-header {
    padding: 12px 14px;
  }
  .tool-tabs-card :deep(.ant-card-body) {
    padding: 4px 12px 16px;
  }
}
</style>
