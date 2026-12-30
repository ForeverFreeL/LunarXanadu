<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/App.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <a-config-provider :locale="localeStore.antdLocale" :theme="themeStore.antdTheme">
    <router-view />
  </a-config-provider>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { useLocaleStore } from './stores/locale';
import { useThemeStore } from './stores/theme';

const localeStore = useLocaleStore();
const themeStore = useThemeStore();

themeStore.apply();
localeStore.apply();
</script>
