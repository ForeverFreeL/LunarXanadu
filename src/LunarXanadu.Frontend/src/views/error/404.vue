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
