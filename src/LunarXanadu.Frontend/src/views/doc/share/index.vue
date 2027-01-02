<!-- 文件说明：文档公开分享访问页（doc/share/index.vue），支持免登录访问分享链接、密码校验、在线预览与下载。
  主要职责：无需登录访问分享链接，展示文档标题与权限，支持访问密码校验、在线预览与可下载权限下载。
-->
<template>
  <div class="share-page">
    <a-card class="share-card" :bordered="false">
      <div class="share-brand">LunarXanadu 文档分享</div>
      <a-spin :spinning="loading">
        <template v-if="info">
          <h2 class="share-title">{{ info.docTitle }}</h2>
          <div class="share-meta">
            {{ info.fileName }} · {{ info.permission === 'download' ? '可在线查看与下载' : '仅可在线查看' }}
            <template v-if="info.expireTime"> · 有效期至 {{ String(info.expireTime).replace('T', ' ').slice(0, 19) }}</template>
          </div>
          <div v-if="info.needPassword" class="share-password">
            <a-input-password v-model:value="password" placeholder="请输入访问密码" data-testid="doc-share-password" @press-enter="loadPreview" />
          </div>
          <div class="share-actions">
            <a-button type="primary" :loading="loadingPreview" data-testid="doc-share-preview" @click="loadPreview">查看文档</a-button>
            <a-button v-if="info.permission === 'download'" :loading="loadingDownload" data-testid="doc-share-download" @click="downloadContent">下载文件</a-button>
          </div>
          <div v-if="preview.kind === 'image'" class="share-preview"><img :src="preview.url" alt="文档预览" style="max-width: 100%" /></div>
          <div v-else-if="preview.kind === 'pdf'" class="share-preview"><iframe :src="preview.url" title="文档预览" style="width: 100%; height: 65vh; border: none" /></div>
          <pre v-else-if="preview.kind === 'text'" class="share-preview share-text">{{ preview.text }}</pre>
          <a-empty v-else-if="preview.attempted" description="该文件类型暂不支持在线预览，请下载查看" />
        </template>
        <a-result v-else-if="!loading" status="warning" title="分享链接不可用" sub-title="链接可能不存在、已取消或已过期" />
      </a-spin>
    </a-card>
  </div>
</template>

<script setup>
import { onBeforeUnmount, onMounted, reactive, ref } from 'vue';
import { useRoute } from 'vue-router';
import { message } from 'ant-design-vue';
import { getPublicDocShare, getPublicDocShareBlob } from '../../../api/doc';

const route = useRoute();
const code = String(route.params.code || '');
const loading = ref(true);
const loadingPreview = ref(false);
const loadingDownload = ref(false);
const password = ref('');
const info = ref(null);
const preview = reactive({ attempted: false, kind: 'unsupported', url: '', text: '' });

async function loadInfo() {
  loading.value = true;
  try {
    info.value = await getPublicDocShare(code);
  } catch {
    info.value = null;
  } finally {
    loading.value = false;
  }
}
async function loadPreview() {
  if (!info.value) return;
  loadingPreview.value = true;
  preview.attempted = true;
  try {
    const blob = await getPublicDocShareBlob(code, 'preview', password.value);
    const ext = String(info.value.extension || '').toLowerCase();
    if (preview.url) URL.revokeObjectURL(preview.url);
    preview.url = '';
    preview.text = '';
    if (['.png', '.jpg', '.jpeg', '.gif', '.bmp', '.webp'].includes(ext)) {
      preview.kind = 'image';
      preview.url = URL.createObjectURL(blob);
    } else if (ext === '.pdf') {
      preview.kind = 'pdf';
      preview.url = URL.createObjectURL(blob);
    } else if (['.txt', '.md', '.csv', '.json', '.xml', '.log'].includes(ext)) {
      preview.kind = 'text';
      preview.text = await blob.text();
    } else {
      preview.kind = 'unsupported';
    }
    info.value.accessCount = (info.value.accessCount || 0) + 1;
  } catch (error) {
    preview.attempted = true;
    // 错误提示由请求封装处理，密码错误时保持当前状态
  } finally {
    loadingPreview.value = false;
  }
}
async function downloadContent() {
  if (!info.value) return;
  loadingDownload.value = true;
  try {
    const blob = await getPublicDocShareBlob(code, 'download', password.value);
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = info.value.fileName || 'document';
    link.click();
    URL.revokeObjectURL(url);
    info.value.accessCount = (info.value.accessCount || 0) + 1;
    message.success('开始下载');
  } catch {
    // 错误提示由请求封装处理
  } finally {
    loadingDownload.value = false;
  }
}
onMounted(() => {
  loadInfo();
});
onBeforeUnmount(() => {
  if (preview.url) URL.revokeObjectURL(preview.url);
});
</script>

<style scoped>
.share-page { min-height: 100vh; display: flex; align-items: center; justify-content: center; background: #f0f5ff; padding: 20px; box-sizing: border-box; }
.share-card { width: 100%; max-width: 860px; border-radius: 12px; }
.share-brand { font-size: 14px; color: #1677ff; margin-bottom: 12px; }
.share-title { margin: 0 0 8px; font-size: 22px; word-break: break-all; }
.share-meta { color: #8c8c8c; font-size: 13px; margin-bottom: 14px; word-break: break-all; }
.share-password { max-width: 320px; margin-bottom: 12px; }
.share-actions { display: flex; gap: 10px; margin-bottom: 16px; }
.share-preview { margin-top: 12px; }
.share-text { max-height: 65vh; overflow: auto; white-space: pre-wrap; word-break: break-all; background: #fafafa; padding: 12px; border-radius: 6px; }
</style>
