<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/oauth/callback.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div class="oauth-callback">
    <a-spin size="large" tip="正在完成第三方登录..." />
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import { oauthCallback } from '../../api/auth';
import { useUserStore } from '../../stores/user';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();

onMounted(async () => {
  const code = String(route.query.code || '');
  const state = String(route.query.state || '');
  const provider = state.split(':')[0] || '';
  if (!code || !state || !provider) {
    message.error('第三方登录参数不完整');
    router.replace('/login');
    return;
  }
  try {
    const data = await oauthCallback(provider, { code, state });
    userStore.setTokens(data.accessToken, data.refreshToken);
    message.success('登录成功');
    router.replace('/');
  } catch {
    router.replace('/login');
  }
});
</script>

<style scoped>
.oauth-callback {
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
}
</style>
