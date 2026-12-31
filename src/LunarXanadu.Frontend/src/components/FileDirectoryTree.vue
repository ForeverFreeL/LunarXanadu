<!--
  页面说明：文件目录树组件（FileDirectoryTree）。
  模块职责：展示文件管理页左侧的目录层级导航，包含“全部文件”根节点与按多级目录递归渲染的文件夹节点；
            点击目录节点向上抛出 select 事件，由页面调用文件接口按目录（含子目录）筛选列表。
-->
<template>
  <div class="file-directory-tree" data-testid="file-directory-tree">
    <!-- 全部文件根节点：选中时清空目录筛选条件 -->
    <div
      class="dir-root-row"
      :class="{ active: !selectedPath }"
      data-testid="file-directory-all"
      @click="$emit('select', '')"
    >
      <span class="dir-root-icon"><AppstoreOutlined /></span>
      <span class="dir-root-name">全部文件</span>
      <span class="dir-root-count">{{ totalCount }}</span>
    </div>
    <!-- 目录层级列表：每个顶级目录通过递归节点组件展开任意层级子目录 -->
    <ul v-if="nodes.length" class="dir-root-list">
      <FileDirectoryTreeNode
        v-for="node in nodes"
        :key="node.path"
        :node="node"
        :selected-path="selectedPath"
        :depth="0"
        @select="$emit('select', $event)"
      />
    </ul>
    <!-- 空态提示：当前租户尚未上传文件夹或所有文件均为单文件上传时显示 -->
    <div v-else class="dir-empty">暂无文件夹，上传文件夹后将按目录层级展示</div>
  </div>
</template>

<script setup>
// 目录树入口组件：接收目录树数据、选中路径与全部文件数，负责渲染根节点并组合递归目录节点。
import { AppstoreOutlined } from '@ant-design/icons-vue';
import FileDirectoryTreeNode from './FileDirectoryTreeNode.vue';

defineProps({
  // 后端返回的目录树节点集合（顶级目录，children 递归包含下级目录）
  nodes: {
    type: Array,
    default: () => [],
  },
  // 当前选中的目录完整路径，空字符串表示选中“全部文件”
  selectedPath: {
    type: String,
    default: '',
  },
  // 当前租户全部未删除文件数，用于“全部文件”根节点计数展示
  totalCount: {
    type: Number,
    default: 0,
  },
});

// 向文件管理页抛出选中的目录路径（根节点传空字符串）
defineEmits(['select']);
</script>

<style scoped>
.file-directory-tree {
  width: 100%;
}
/* “全部文件”根节点与目录行保持一致的视觉层级 */
.dir-root-row {
  display: flex;
  align-items: center;
  gap: 6px;
  height: 34px;
  padding: 0 8px;
  margin-bottom: 4px;
  border-radius: 6px;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
  cursor: pointer;
  user-select: none;
  transition: background-color 0.2s ease, color 0.2s ease;
}
.dir-root-row:hover {
  background: rgba(22, 119, 255, 0.06);
}
.dir-root-row.active {
  background: rgba(22, 119, 255, 0.12);
  color: var(--lx-primary, #1677ff);
  font-weight: 600;
}
.dir-root-icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 20px;
  color: var(--lx-primary, #1677ff);
  font-size: 14px;
  flex: none;
}
.dir-root-name {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: 13px;
}
.dir-root-count {
  flex: none;
  padding: 0 6px;
  border-radius: 10px;
  background: var(--lx-canvas-bg, #f5f5f5);
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 11px;
  font-weight: 400;
  line-height: 18px;
}
.dir-root-row.active .dir-root-count {
  background: rgba(22, 119, 255, 0.12);
  color: var(--lx-primary, #1677ff);
}
.dir-root-list {
  margin: 0;
  padding: 0;
  list-style: none;
}
/* 无目录时的空态文案：说明可通过上传文件夹生成目录层级 */
.dir-empty {
  padding: 16px 8px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 12px;
  line-height: 1.6;
  text-align: center;
}
</style>
