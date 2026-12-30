<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/qr/confirm.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div class="qr-confirm-page">
    <a-card class="qr-card" title="扫码登录确认">
      <template v-if="!ticket">
        <a-result status="warning" title="缺少扫码票据" sub-title="请重新在登录页生成二维码" />
      </template>
      <template v-else-if="!loggedIn">
        <a-result status="info" title="请先登录后确认扫码登录" :sub-title="`票据：${ticket}`">
          <template #extra>
            <a-button type="primary" @click="goLogin">前往登录</a-button>
          </template>
        </a-result>
      </template>
      <template v-else>
        <a-result
          :status="state === 'done' ? 'success' : state === 'error' ? 'error' : 'info'"
          :title="title"
          :sub-title="subtitle"
        >
          <template #extra>
            <a-button v-if="state === 'done'" type="primary" @click="goHome">返回首页</a-button>
            <a-button v-else @click="confirm">重新确认</a-button>
          </template>
        </a-result>
      </template>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import { confirmQrLogin } from '../../api/auth';
import { useUserStore } from '../../stores/user';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();
const ticket = String(route.query.ticket || '');
// 响应式状态/监听：state（状态）
const state = ref('idle');
// 响应式状态/监听：errorMessage（错误消息）
const errorMessage = ref('');
// 响应式状态/监听：loggedIn（logged 内）
const loggedIn = computed(() => !!userStore.accessToken);
// 响应式状态/监听：title（标题）
const title = computed(() => {
  if (state.value === 'done') return '已确认登录';
  if (state.value === 'error') return '确认失败';
  if (state.value === 'loading') return '正在确认...';
  return '等待确认';
});
// 响应式状态/监听：subtitle
const subtitle = computed(() => (state.value === 'error' ? errorMessage.value : `票据：${ticket}`));

// 方法说明：confirm —— 确认
async function confirm() {
  if (!ticket) return;
  state.value = 'loading';
  try {
    await confirmQrLogin(ticket);
    state.value = 'done';
    message.success('已确认登录，请回到电脑端继续操作');
  } catch (error) {
    state.value = 'error';
    errorMessage.value = error?.message || '确认失败，请刷新二维码后重试';
  }
}
// 方法说明：goLogin —— go 登录
function goLogin() {
  router.push({ path: '/login', query: { redirect: `/qr-confirm?ticket=${encodeURIComponent(ticket)}` } });
}
// 方法说明：goHome —— goHome 的业务/交互处理
function goHome() {
  router.replace('/');
}
onMounted(() => {
  if (ticket && loggedIn.value) {
    confirm();
  }
});
</script>

<style scoped>
.qr-confirm-page {
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  background: linear-gradient(135deg, #0f2027 0%, #203a43 45%, #2c5364 100%);
  padding: 24px;
  box-sizing: border-box;
}
.qr-card {
  width: 460px;
  max-width: 100%;
  border-radius: 12px;
}
</style>
