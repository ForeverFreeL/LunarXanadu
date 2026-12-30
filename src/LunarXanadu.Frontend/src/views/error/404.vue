<!--
  404 占位页（error/404.vue）
  业务定位：当用户访问未匹配的前端路由，或页面因权限/菜单调整已不存在时展示统一提示。
  交互流程：以全屏居中结果页说明“页面不存在或没有权限”，主按钮通过 router.replace('/') 返回首页，
  使用 replace 避免在浏览器历史中留下无法返回的 404 记录。
-->
<template>
  <div class="not-found">
    <!-- 404 结果提示区：展示错误状态说明与返回首页入口 -->
    <a-result status="404" title="404" sub-title="抱歉，你访问的页面不存在或没有权限。">
      <template #extra>
        <a-button type="primary" @click="router.replace('/')">返回首页</a-button>
      </template>
    </a-result>
  </div>
</template>

<script setup>
import { useRouter } from 'vue-router';

// 路由实例用于在错误页提供“返回首页”的编程式导航。
const router = useRouter();
</script>

<style scoped>
.not-found {
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  background: #fff;
}
</style>
