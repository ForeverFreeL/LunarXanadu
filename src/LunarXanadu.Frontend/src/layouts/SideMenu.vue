<!--
  文件说明：src/LunarXanadu.Frontend/src/layouts/SideMenu.vue
  模块职责：侧边栏菜单递归渲染组件，根据后端下发的菜单树生成 Ant Design 菜单项。
  主要功能：
  - 含子节点的菜单渲染为可展开的 a-sub-menu（目录），并递归渲染子菜单；
  - 无子节点且 type === 2 的菜单渲染为可点击的 a-menu-item，key 使用菜单 path 供布局监听跳转；
  - 图标通过 resolveIcon 动态解析，标题通过 localeStore 按 menu.<path> 做中英文翻译并回退菜单名。
-->
<template>
  <!-- 遍历菜单树：目录节点渲染 a-sub-menu 并递归 SideMenu，页面节点渲染 a-menu-item -->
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
// 脚本逻辑区：仅接收父级传入的菜单树并进行标题国际化与图标解析，不持有额外状态。
import { resolveIcon } from '../utils/icons';
import { useLocaleStore } from '../stores/locale';

// 显式声明组件名，支持模板内递归调用自身渲染多级菜单。
defineOptions({ name: 'SideMenu' });
// 菜单节点数组：由 BasicLayout 传入 userStore.menus，子级递归时传入 children。
defineProps({
  menus: {
    type: Array,
    default: () => [],
  },
});

// 语言仓库：用于按菜单路径查找对应语言的菜单标题。
const localeStore = useLocaleStore();

/**
 * 计算菜单显示标题。
 * 有 path 的菜单优先按 i18n 的 menu.<path> 键翻译，缺失时回退后端下发的 menu.name；
 * 无 path 的目录节点直接显示 menu.name，空值返回空字符串。
 * @param {object} item 菜单节点
 * @returns {string} 菜单标题文本
 */
function menuTitle(item) {
  if (!item?.path) {
    return item?.name || '';
  }
  return localeStore.t(`menu.${item.path}`, item.name);
}
</script>
