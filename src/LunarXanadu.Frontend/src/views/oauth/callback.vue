<!--
  第三方登录回调页（oauth/callback.vue）
  业务定位：承接 GitHub / Gitee 等 OAuth2 授权后携带 code、state 的浏览器回跳请求。
  交互流程：页面挂载后从 query 中读取 code 与 state，约定 state 冒号前部分为 provider 标识；
  参数完整时调用 oauthCallback 用授权码换取 JWT，写入用户 store 后 replace 到首页；
  参数缺失或换取失败提示用户并回到登录页，整个异步过程展示加载动画。
-->
<template>
  <div class="oauth-callback">
    <!-- 授权码换取令牌期间的整页加载提示 -->
    <a-spin size="large" tip="正在完成第三方登录..." />
  </div>
</template>

<script setup>
import { onMounted } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import { oauthCallback } from '../../api/auth';
import { useUserStore } from '../../stores/user';

// 当前路由用于读取第三方回跳参数 code/state。
const route = useRoute();
// 路由实例用于在登录成功或失败后执行站内跳转。
const router = useRouter();
// 用户 store 负责保存登录成功后的访问令牌与刷新令牌。
const userStore = useUserStore();

onMounted(async () => {
  // OAuth2 授权码与 state 均由第三方平台通过 URL query 回传，统一转为字符串避免空值。
  const code = String(route.query.code || '');
  const state = String(route.query.state || '');
  // state 的格式约定为 “provider:随机值”，取第一段即可确定回调对应的第三方提供方。
  const provider = state.split(':')[0] || '';
  // 缺少任一关键参数说明回跳链接不完整或已被篡改，直接回登录页重新发起。
  if (!code || !state || !provider) {
    message.error('第三方登录参数不完整');
    router.replace('/login');
    return;
  }
  try {
    // 用授权码和 state 向后端换取 LunarXanadu 自己的双 Token，后端同时校验 state 防 CSRF。
    const data = await oauthCallback(provider, { code, state });
    userStore.setTokens(data.accessToken, data.refreshToken);
    message.success('登录成功');
    // 使用 replace 避免用户点击后退再次触发一次性授权码回调。
    router.replace('/');
  } catch {
    // 换取失败时错误提示已由请求拦截器展示，这里仅负责回到登录页。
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
