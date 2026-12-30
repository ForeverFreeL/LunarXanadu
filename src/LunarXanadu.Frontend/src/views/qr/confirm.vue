<!--
  扫码登录确认页（qr/confirm.vue）
  业务定位：已登录用户（移动端或浏览器）打开二维码链接后，在此确认授权电脑端登录。
  交互流程：从 URL query 读取一次性 ticket；无票据提示重新生成二维码；未登录时引导前往登录页，
  并通过 redirect 参数在登录后携带原 ticket 返回本页；已登录则挂载时自动调用确认接口，
  成功后提示回到电脑端继续操作，失败展示错误原因并允许重新确认。
-->
<template>
  <div class="qr-confirm-page">
    <!-- 扫码确认卡片：根据票据有效性、登录状态与确认结果显示不同引导内容 -->
    <a-card class="qr-card" title="扫码登录确认">
      <!-- 无票据：说明二维码链接无效，需要回到登录页重新生成 -->
      <template v-if="!ticket">
        <a-result status="warning" title="缺少扫码票据" sub-title="请重新在登录页生成二维码" />
      </template>
      <!-- 已打开确认页但当前浏览器未登录：引导先登录并保留 ticket 回跳 -->
      <template v-else-if="!loggedIn">
        <a-result status="info" title="请先登录后确认扫码登录" :sub-title="`票据：${ticket}`">
          <template #extra>
            <a-button type="primary" @click="goLogin">前往登录</a-button>
          </template>
        </a-result>
      </template>
      <!-- 已登录：展示确认进度；成功后提供返回首页，其余状态允许重新发起确认 -->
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
// 用户 store 用于判断当前是否已登录以及登录后令牌是否已写入。
const userStore = useUserStore();
// 从 URL query 读取登录页生成的一次性扫码票据，缺失时页面展示票据错误。
const ticket = String(route.query.ticket || '');
// 确认流程状态：idle 等待、loading 确认中、done 已确认、error 确认失败。
const state = ref('idle');
// 确认接口失败时展示给用户的错误文案。
const errorMessage = ref('');
// 登录态判断：访问令牌存在即视为当前浏览器已登录，可以代表用户确认扫码。
const loggedIn = computed(() => !!userStore.accessToken);
// 结果标题：按确认状态映射为快捷提示文案。
const title = computed(() => {
  if (state.value === 'done') return '已确认登录';
  if (state.value === 'error') return '确认失败';
  if (state.value === 'loading') return '正在确认...';
  return '等待确认';
});
// 结果副标题：失败时展示具体错误原因，其余状态展示当前票据便于核对。
const subtitle = computed(() => (state.value === 'error' ? errorMessage.value : `票据：${ticket}`));

// 向服务端提交当前票据确认扫码：成功后等待电脑端轮询换取令牌，失败记录原因供重试。
async function confirm() {
  if (!ticket) return;
  state.value = 'loading';
  try {
    await confirmQrLogin(ticket);
    state.value = 'done';
    message.success('已确认登录，请回到电脑端继续操作');
  } catch (error) {
    state.value = 'error';
    // 优先使用后端返回的具体原因，兜底提示刷新二维码后重试。
    errorMessage.value = error?.message || '确认失败，请刷新二维码后重试';
  }
}

// 跳转登录页并在 redirect 中编码保留当前确认页地址与 ticket，登录成功后自动回到这里继续确认。
function goLogin() {
  router.push({ path: '/login', query: { redirect: `/qr-confirm?ticket=${encodeURIComponent(ticket)}` } });
}

// 确认成功后回到系统首页，使用 replace 避免返回确认页重复提交。
function goHome() {
  router.replace('/');
}

onMounted(() => {
  // 仅在票据有效且用户已登录时自动确认；未登录或缺少票据时由模板展示对应引导。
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
