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
import { computed, onMounted, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message } from 'ant-design-vue';
import { confirmQrLogin } from '../../api/auth';
import { useUserStore } from '../../stores/user';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();
const ticket = String(route.query.ticket || '');
const state = ref('idle');
const errorMessage = ref('');
const loggedIn = computed(() => !!userStore.accessToken);
const title = computed(() => {
  if (state.value === 'done') return '已确认登录';
  if (state.value === 'error') return '确认失败';
  if (state.value === 'loading') return '正在确认...';
  return '等待确认';
});
const subtitle = computed(() => (state.value === 'error' ? errorMessage.value : `票据：${ticket}`));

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
function goLogin() {
  router.push({ path: '/login', query: { redirect: `/qr-confirm?ticket=${encodeURIComponent(ticket)}` } });
}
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
