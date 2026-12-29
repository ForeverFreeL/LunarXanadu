<template>
  <div class="oauth-callback">
    <a-spin size="large" tip="正在完成第三方登录..." />
  </div>
</template>

<script setup>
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
