<!--
  文件说明：src/LunarXanadu.Frontend/src/App.vue
  模块职责：应用根组件，作为全局主题与语言配置的外壳。
  主要功能：通过 a-config-provider 将 locale store 的 Ant Design 语言包与 theme store 的动态主题算法/主色
  注入所有子组件；内部渲染 router-view 承载登录页、基础布局及各业务页面；启动时立即应用主题与语言设置。
-->
<template>
  <!-- 全局配置外壳：统一 Ant Design 组件文案语言与主题 token/算法，下方路由出口渲染当前页面 -->
  <a-config-provider :locale="localeStore.antdLocale" :theme="themeStore.antdTheme">
    <router-view />
  </a-config-provider>
</template>

<script setup>
// 脚本逻辑区：仅在启动时初始化全局主题与语言，不包含页面业务状态。
import { useLocaleStore } from './stores/locale';
import { useThemeStore } from './stores/theme';

// 语言仓库实例：提供 Ant Design 语言包并响应语言切换。
const localeStore = useLocaleStore();
// 主题仓库实例：提供 Ant Design 主题配置并响应亮暗/主色/紧凑切换。
const themeStore = useThemeStore();

// 首次挂载前将主题偏好写入 CSS 变量并持久化，避免页面闪烁默认主题。
themeStore.apply();
// 同步初始语言到 <html lang> 与 dayjs 语言环境。
localeStore.apply();
</script>
