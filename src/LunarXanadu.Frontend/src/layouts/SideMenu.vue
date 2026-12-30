<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/layouts/SideMenu.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <template v-for="item in menus" :key="item.id">
    <a-sub-menu v-if="item.children && item.children.length" :key="`dir-${item.id}`">
      <template #icon>
        <component :is="resolveIcon(item.icon)" />
      </template>
      <template #title>{{ menuTitle(item) }}</template>
      <SideMenu :menus="item.children" />
    </a-sub-menu>
    <a-menu-item v-else-if="item.type === 2" :key="item.path">
      <template #icon>
        <component :is="resolveIcon(item.icon)" />
      </template>
      <span>{{ menuTitle(item) }}</span>
    </a-menu-item>
  </template>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { resolveIcon } from '../utils/icons';
import { useLocaleStore } from '../stores/locale';

defineOptions({ name: 'SideMenu' });
defineProps({
  menus: {
    type: Array,
    default: () => [],
  },
});

const localeStore = useLocaleStore();

// 方法说明：menuTitle —— 菜单标题
function menuTitle(item) {
  if (!item?.path) {
    return item?.name || '';
  }
  return localeStore.t(`menu.${item.path}`, item.name);
}
</script>
