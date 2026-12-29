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
    </a-row>
  </div>
</template>

<script setup>
import { reactive } from 'vue';
import {
  decodeBase64,
  decodeUrl,
  encodeBase64,
  encodeUrl,
  getSnowflakeIds,
  getUuids,
  hashText,
  sm3Hash,
  sm4Decrypt,
  sm4Encrypt,
} from '../../api/operations';

const base64 = reactive({ input: 'LunarXanadu', output: '' });
const urlTool = reactive({ input: '', output: '' });
const hash = reactive({ input: '', algorithm: 'SHA256', output: '' });
const idTool = reactive({ count: 3, output: '' });
const sm3Tool = reactive({ input: '', output: '' });
const sm4Tool = reactive({
  input: '',
  mode: 'CBC',
  key: '0123456789abcdeffedcba9876543210',
  iv: '00000000000000000000000000000000',
  output: '',
});
const hashOptions = [
  { value: 'MD5', label: 'MD5' },
  { value: 'SHA1', label: 'SHA1' },
  { value: 'SHA256', label: 'SHA256' },
  { value: 'SHA512', label: 'SHA512' },
];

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

async function doUuid() {
  try {
    const data = await getUuids(idTool.count);
    idTool.output = (data || []).join('\n');
  } catch {
    idTool.output = '';
  }
}

async function doSnowflake() {
  try {
    const data = await getSnowflakeIds(idTool.count);
    idTool.output = (data || []).join('\n');
  } catch {
    idTool.output = '';
  }
}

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
</script>

<style scoped>
.tool-actions {
  display: flex;
  gap: 8px;
  margin: 12px 0;
  align-items: center;
}
</style>
