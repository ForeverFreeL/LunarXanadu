<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/tools/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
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
            <div class="field-label">二维码内容</div>
            <a-textarea v-model:value="qrTool.input" :rows="4" placeholder="输入二维码内容，如 https://example.com" data-testid="tool-qr-input" />
            <div class="tool-actions">
              <a-button type="primary" data-testid="tool-qr-btn" @click="doQrCode">生成二维码</a-button>
            </div>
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
              <div class="tool-panel-title">APIJSON 查询</div>
              <div class="tool-panel-desc">按 APIJSON 语法查询白名单表，支持 @column、@order、分页与条件过滤</div>
            </div>
            <a-row :gutter="[16, 16]">
              <a-col :xs="24" :lg="10">
                <div class="field-label">请求 JSON</div>
                <a-textarea
                  v-model:value="apiJsonTool.input"
                  :rows="12"
                  placeholder='{"[]":{"count":5,"sys_notice":{"@column":"id,title,status","@order":"id-"}}}'
                  data-testid="tool-apijson-input"
                />
                <div class="tool-actions">
                  <a-button type="primary" data-testid="tool-apijson-btn" @click="doApiJson">查询</a-button>
                </div>
              </a-col>
              <a-col :xs="24" :lg="14">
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
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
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

// 当前激活的工具标签页：默认打开 Base64 编解码
const activeToolTab = ref('base64');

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
