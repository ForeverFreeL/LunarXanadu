<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/tools/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div data-testid="tools-page">
    <a-row :gutter="16">
      <a-col :xs="24" :lg="12">
        <a-card title="Base64 编解码" class="page-card" :bordered="false">
          <a-textarea
            v-model:value="base64.input"
            :rows="4"
            placeholder="输入原文或 Base64 字符串"
            data-testid="tool-base64-input"
          />
          <div class="tool-actions">
            <a-button type="primary" data-testid="tool-base64-encode" @click="doBase64Encode">编码</a-button>
            <a-button data-testid="tool-base64-decode" @click="doBase64Decode">解码</a-button>
          </div>
          <a-textarea
            :value="base64.output"
            :rows="4"
            readonly
            placeholder="结果"
            data-testid="tool-base64-output"
          />
        </a-card>
      </a-col>
      <a-col :xs="24" :lg="12">
        <a-card title="URL 编解码" class="page-card" :bordered="false">
          <a-textarea
            v-model:value="urlTool.input"
            :rows="4"
            placeholder="输入文本或 URL 编码字符串"
          />
          <div class="tool-actions">
            <a-button type="primary" @click="doUrlEncode">编码</a-button>
            <a-button @click="doUrlDecode">解码</a-button>
          </div>
          <a-textarea :value="urlTool.output" :rows="4" readonly placeholder="结果" />
        </a-card>
      </a-col>
      <a-col :xs="24" :lg="12">
        <a-card title="哈希计算" class="page-card" :bordered="false">
          <a-textarea v-model:value="hash.input" :rows="3" placeholder="输入待计算文本" />
          <div class="tool-actions">
            <a-select v-model:value="hash.algorithm" style="width: 140px" :options="hashOptions" />
            <a-button type="primary" @click="doHash">计算</a-button>
          </div>
          <a-textarea :value="hash.output" :rows="3" readonly placeholder="哈希结果（十六进制）" />
        </a-card>
      </a-col>
      <a-col :xs="24" :lg="12">
        <a-card title="UUID / 雪花 ID" class="page-card" :bordered="false">
          <div class="tool-actions">
            <a-input-number v-model:value="idTool.count" :min="1" :max="100" style="width: 140px" />
            <a-button type="primary" data-testid="tool-uuid-btn" @click="doUuid">生成 UUID</a-button>
            <a-button @click="doSnowflake">生成雪花 ID</a-button>
          </div>
          <a-textarea :value="idTool.output" :rows="5" readonly placeholder="生成结果" />
        </a-card>
      </a-col>
      <a-col :xs="24" :lg="12">
        <a-card title="国密 SM3 摘要" class="page-card" :bordered="false">
          <a-textarea v-model:value="sm3Tool.input" :rows="3" placeholder="输入待计算文本" data-testid="tool-sm3-input" />
          <div class="tool-actions">
            <a-button type="primary" data-testid="tool-sm3-btn" @click="doSm3">计算 SM3</a-button>
          </div>
          <a-textarea :value="sm3Tool.output" :rows="3" readonly placeholder="SM3 摘要（十六进制）" data-testid="tool-sm3-output" />
        </a-card>
      </a-col>
      <a-col :xs="24" :lg="12">
        <a-card title="国密 SM4 加解密" class="page-card" :bordered="false">
          <a-textarea v-model:value="sm4Tool.input" :rows="3" placeholder="输入明文或十六进制密文" data-testid="tool-sm4-input" />
          <div class="tool-actions">
            <a-select v-model:value="sm4Tool.mode" style="width: 100px">
              <a-select-option value="CBC">CBC</a-select-option>
              <a-select-option value="ECB">ECB</a-select-option>
            </a-select>
            <a-input v-model:value="sm4Tool.key" placeholder="密钥（32 位十六进制或 16 字符）" style="flex: 1" data-testid="tool-sm4-key" />
          </div>
          <div v-if="sm4Tool.mode === 'CBC'" class="tool-actions">
            <a-input v-model:value="sm4Tool.iv" placeholder="初始向量 Iv（32 位十六进制或 16 字符）" data-testid="tool-sm4-iv" />
          </div>
          <div class="tool-actions">
            <a-button type="primary" data-testid="tool-sm4-encrypt" @click="doSm4Encrypt">加密</a-button>
            <a-button data-testid="tool-sm4-decrypt" @click="doSm4Decrypt">解密</a-button>
          </div>
          <a-textarea :value="sm4Tool.output" :rows="3" readonly placeholder="结果" data-testid="tool-sm4-output" />
        </a-card>
      </a-col>
      <a-col :xs="24" :lg="12">
        <a-card title="国密 SM2 签名与加解密" class="page-card" :bordered="false">
          <a-textarea v-model:value="sm2Tool.text" :rows="2" placeholder="输入待签名或加密文本" data-testid="tool-sm2-input" />
          <div class="tool-actions">
            <a-button type="primary" data-testid="tool-sm2-keypair" @click="doSm2KeyPair">生成密钥对</a-button>
            <a-button data-testid="tool-sm2-sign" @click="doSm2Sign">签名</a-button>
            <a-button data-testid="tool-sm2-verify" @click="doSm2Verify">验签</a-button>
            <a-button data-testid="tool-sm2-encrypt" @click="doSm2Encrypt">加密</a-button>
            <a-button data-testid="tool-sm2-decrypt" @click="doSm2Decrypt">解密</a-button>
          </div>
          <a-textarea
            v-model:value="sm2Tool.privateKey"
            :rows="1"
            placeholder="私钥（64 位十六进制）"
            data-testid="tool-sm2-private"
          />
          <a-textarea
            v-model:value="sm2Tool.publicKey"
            :rows="1"
            placeholder="公钥（128 位十六进制）"
            style="margin-top: 8px"
            data-testid="tool-sm2-public"
          />
          <a-textarea
            v-model:value="sm2Tool.signature"
            :rows="1"
            placeholder="签名结果（128 位十六进制）"
            style="margin-top: 8px"
            data-testid="tool-sm2-signature"
          />
          <a-textarea
            v-model:value="sm2Tool.cipher"
            :rows="1"
            placeholder="密文（十六进制，C1C3C2）"
            style="margin-top: 8px"
            data-testid="tool-sm2-cipher"
          />
          <a-textarea
            :value="sm2Tool.output"
            :rows="2"
            readonly
            placeholder="验签或解密结果"
            style="margin-top: 8px"
            data-testid="tool-sm2-output"
          />
        </a-card>
      </a-col>
      <a-col :xs="24" :lg="12">
        <a-card title="二维码生成" class="page-card" :bordered="false">
          <a-textarea v-model:value="qrTool.input" :rows="2" placeholder="输入二维码内容，如 https://example.com" data-testid="tool-qr-input" />
          <div class="tool-actions">
            <a-button type="primary" data-testid="tool-qr-btn" @click="doQrCode">生成二维码</a-button>
          </div>
          <div v-if="qrTool.svg" class="qr-preview" data-testid="tool-qr-output" v-html="qrTool.svg" />
        </a-card>
      </a-col>
      <a-col :xs="24" :lg="12">
        <a-card title="APIJSON 查询" class="page-card" :bordered="false">
          <a-textarea
            v-model:value="apiJsonTool.input"
            :rows="5"
            placeholder='{"[]":{"count":5,"sys_notice":{"@column":"id,title,status","@order":"id-"}}}'
            data-testid="tool-apijson-input"
          />
          <div class="tool-actions">
            <a-button type="primary" data-testid="tool-apijson-btn" @click="doApiJson">查询</a-button>
          </div>
          <pre class="json-preview" data-testid="tool-apijson-output">{{ apiJsonTool.output }}</pre>
        </a-card>
      </a-col>
    </a-row>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { reactive } from 'vue';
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

// 响应式状态/监听：base64
const base64 = reactive({ input: 'LunarXanadu', output: '' });
// 响应式状态/监听：urlTool（链接工具）
const urlTool = reactive({ input: '', output: '' });
// 响应式状态/监听：hash（哈希）
const hash = reactive({ input: '', algorithm: 'SHA256', output: '' });
// 响应式状态/监听：idTool（编号工具）
const idTool = reactive({ count: 3, output: '' });
// 响应式状态/监听：sm3Tool（SM 3 工具）
const sm3Tool = reactive({ input: '', output: '' });
// 响应式状态/监听：sm4Tool（SM 4 工具）
const sm4Tool = reactive({
  input: '',
  mode: 'CBC',
  key: '0123456789abcdeffedcba9876543210',
  iv: '00000000000000000000000000000000',
  output: '',
});
// 响应式状态/监听：qrTool（二维码工具）
const qrTool = reactive({ input: 'https://example.com', svg: '' });
// 响应式状态/监听：apiJsonTool（接口 json 工具）
const apiJsonTool = reactive({
  input: '{"[]":{"count":5,"sys_notice":{"@column":"id,title,status","@order":"id-"}}}',
  output: '',
});
// 响应式状态/监听：sm2Tool（SM 2 工具）
const sm2Tool = reactive({
  text: 'LunarXanadu SM2',
  privateKey: '',
  publicKey: '',
  signature: '',
  cipher: '',
  output: '',
});
const hashOptions = [
  { value: 'MD5', label: 'MD5' },
  { value: 'SHA1', label: 'SHA1' },
  { value: 'SHA256', label: 'SHA256' },
  { value: 'SHA512', label: 'SHA512' },
];

// 方法说明：doBase64Encode —— doBase64Encode 的业务/交互处理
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

// 方法说明：doBase64Decode —— doBase64Decode 的业务/交互处理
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

// 方法说明：doUrlEncode —— do 链接 Encode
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

// 方法说明：doUrlDecode —— do 链接 Decode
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

// 方法说明：doHash —— do 哈希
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

// 方法说明：doUuid —— doUuid 的业务/交互处理
async function doUuid() {
  try {
    const data = await getUuids(idTool.count);
    idTool.output = (data || []).join('\n');
  } catch {
    idTool.output = '';
  }
}

// 方法说明：doSnowflake —— doSnowflake 的业务/交互处理
async function doSnowflake() {
  try {
    const data = await getSnowflakeIds(idTool.count);
    idTool.output = (data || []).join('\n');
  } catch {
    idTool.output = '';
  }
}

// 方法说明：doSm3 —— do SM 3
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

// 方法说明：doSm4Encrypt —— do SM 4 加密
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

// 方法说明：doSm4Decrypt —— do SM 4 解密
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

// 方法说明：doQrCode —— do 二维码编码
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

// 方法说明：doApiJson —— do 接口 json
async function doApiJson() {
  let payload;
  try {
    payload = JSON.parse(apiJsonTool.input);
  } catch {
    message.warning('APIJSON 请求必须是合法 JSON');
    return;
  }
  try {
    const data = await apiJsonQuery(payload);
    apiJsonTool.output = JSON.stringify(data, null, 2);
  } catch {
    apiJsonTool.output = '';
  }
}

// 方法说明：doSm2KeyPair —— do SM 2 密钥 Pair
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

// 方法说明：doSm2Sign —— do SM 2 签名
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

// 方法说明：doSm2Verify —— do SM 2 验证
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

// 方法说明：doSm2Encrypt —— do SM 2 加密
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

// 方法说明：doSm2Decrypt —— do SM 2 解密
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
.tool-actions {
  display: flex;
  gap: 8px;
  margin: 12px 0;
  align-items: center;
}
.qr-preview {
  display: flex;
  justify-content: center;
  padding: 12px;
  background: #fff;
  border-radius: 8px;
}
.qr-preview :deep(svg) {
  width: 200px;
  height: 200px;
}
.json-preview {
  margin: 0;
  max-height: 220px;
  overflow: auto;
  padding: 10px;
  border-radius: 6px;
  background: var(--lx-canvas-bg, #fafafa);
  white-space: pre-wrap;
  word-break: break-all;
  font-size: 12px;
}
</style>
