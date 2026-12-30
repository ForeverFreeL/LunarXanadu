<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/error/404.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div class="not-found">
    <a-result status="404" title="404" sub-title="抱歉，你访问的页面不存在或没有权限。">
      <template #extra>
        <a-button type="primary" @click="router.replace('/')">返回首页</a-button>
      </template>
    </a-result>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { useRouter } from 'vue-router';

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
