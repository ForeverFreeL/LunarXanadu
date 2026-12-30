<!--
  404 占位页（error/404.vue）
  业务定位：当用户访问未匹配的前端路由，或页面因权限/菜单调整已不存在时展示统一提示。
  交互流程：以全屏居中结果页说明“页面不存在或没有权限”，主按钮通过 router.replace('/') 返回首页，
  使用 replace 避免在浏览器历史中留下无法返回的 404 记录。
-->
<template>
  <div class="not-found">
    <!-- 404 结果提示区：展示错误状态说明，并提供返回首页与已登录状态下的退出登录入口 -->
    <a-result status="404" title="404" sub-title="抱歉，你访问的页面不存在或没有权限。">
      <template #extra>
        <a-space>
          <a-button type="primary" @click="router.replace('/')">返回首页</a-button>
          <a-button v-if="userStore.accessToken" data-testid="not-found-logout" @click="handleLogout">退出登录</a-button>
        </a-space>
      </template>
    </a-result>
  </div>
</template>

<script setup>
import { useRouter } from 'vue-router';
import { useUserStore } from '../../stores/user';

// 路由实例用于在错误页提供“返回首页”或回到登录页的编程式导航。
const router = useRouter();
// 用户 store 用于判断当前是否仍登录，并在退出时撤销后端会话、清理本地令牌。
const userStore = useUserStore();

// 退出当前登录并返回登录页：经过 404 页面的用户可能存在令牌但路由/菜单不可用，提供主动退出入口避免被登录页守卫重定向回来。
async function handleLogout() {
  await userStore.logout();
  router.replace('/login');
}
</script>

<style scoped>
.not-found {
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--lx-bg-layout, #f0f2f5);
}
</style>
