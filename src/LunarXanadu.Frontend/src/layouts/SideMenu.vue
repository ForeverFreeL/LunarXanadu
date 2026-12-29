<template>
  <template v-for="item in menus" :key="item.id">
    <a-sub-menu v-if="item.children && item.children.length" :key="`dir-${item.id}`">
      <template #icon>
        <component :is="resolveIcon(item.icon)" />
      </template>
      <template #title>{{ item.name }}</template>
      <SideMenu :menus="item.children" />
    </a-sub-menu>
    <a-menu-item v-else-if="item.type === 2" :key="item.path">
      <template #icon>
        <component :is="resolveIcon(item.icon)" />
      </template>
      <span>{{ item.name }}</span>
    </a-menu-item>
  </template>
</template>

<script setup>
import { resolveIcon } from '../utils/icons';

defineOptions({ name: 'SideMenu' });
defineProps({
  menus: {
    type: Array,
    default: () => [],
  },
});
</script>
