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

function menuTitle(item) {
  if (!item?.path) {
    return item?.name || '';
  }
  return localeStore.t(`menu.${item.path}`, item.name);
}
</script>
