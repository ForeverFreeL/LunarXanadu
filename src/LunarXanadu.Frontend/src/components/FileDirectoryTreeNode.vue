<!--
  页面说明：文件目录树递归节点组件（FileDirectoryTreeNode）。
  模块职责：渲染单个目录节点及其下级子目录，支持按层级缩进、展开/折叠、当前目录高亮与文件数量展示；
            目录数据来源于后端按 sys_file.relative_path 聚合的多级目录树，不承担接口请求。
-->
<template>
  <li class="dir-tree-node">
    <!-- 目录行：点击选中该目录并触发筛选；左侧箭头单独控制展开/折叠，避免误触筛选 -->
    <div
      class="dir-row"
      :class="{ active: selectedPath === node.path }"
      :data-path="node.path"
      :title="node.path"
      @click="$emit('select', node.path)"
    >
      <button
        v-if="hasChildren"
        type="button"
        class="dir-toggle"
        :aria-label="expanded ? '折叠目录' : '展开目录'"
        @click.stop="toggleExpanded"
      >
        <DownOutlined v-if="expanded" />
        <RightOutlined v-else />
      </button>
      <span v-else class="dir-toggle-placeholder"></span>
      <FolderOutlined class="dir-folder-icon" />
      <span class="dir-name">{{ node.name }}</span>
      <span class="dir-count" :title="`直属文件 ${node.directFileCount} 个，含子目录共 ${node.totalFileCount} 个`">
        {{ node.totalFileCount }}
      </span>
    </div>
    <!-- 下级目录：递归渲染以支持任意层级，默认展开全部层级便于直观查看目录结构 -->
    <ul v-if="hasChildren && expanded" class="dir-children">
      <FileDirectoryTreeNode
        v-for="child in node.children"
        :key="child.path"
        :node="child"
        :selected-path="selectedPath"
        :depth="depth + 1"
        @select="$emit('select', $event)"
      />
    </ul>
  </li>
</template>

<script setup>
// 递归节点组件：接收单个目录节点、当前选中路径与层级深度，并向上抛出目录选择事件。
import { computed, ref, watch } from 'vue';
import { DownOutlined, FolderOutlined, RightOutlined } from '@ant-design/icons-vue';

const props = defineProps({
  // 当前目录节点：包含 name、path、directFileCount、totalFileCount 与 children 子节点
  node: {
    type: Object,
    required: true,
  },
  // 当前选中的目录完整路径，用于高亮当前节点
  selectedPath: {
    type: String,
    default: '',
  },
  // 当前节点层级深度（顶级为 0），仅用于语义标识与后续扩展
  depth: {
    type: Number,
    default: 0,
  },
});

// 向父级目录树透传用户选中的目录路径
defineEmits(['select']);

// 是否存在下级子目录：无子目录时不渲染展开箭头并保留占位对齐
const hasChildren = computed(() => Array.isArray(props.node.children) && props.node.children.length > 0);

// 目录默认展开全部层级，让多级目录结构在进入文件管理页后即可直观看到
const expanded = ref(true);

// 当外部选中路径位于当前目录或其子目录时自动展开当前节点，保证选中节点始终可见
watch(
  () => props.selectedPath,
  (path) => {
    if (path && (path === props.node.path || path.startsWith(`${props.node.path}/`))) {
      expanded.value = true;
    }
  },
);

// 切换当前目录节点的展开/折叠状态
function toggleExpanded() {
  expanded.value = !expanded.value;
}
</script>

<style scoped>
/* 目录树节点容器：去掉默认列表样式 */
.dir-tree-node {
  list-style: none;
}
/* 目录行：单行展示箭头、文件夹图标、目录名与文件数量，悬浮与选中态清晰区分 */
.dir-row {
  display: flex;
  align-items: center;
  gap: 4px;
  height: 32px;
  padding: 0 8px 0 4px;
  border-radius: 6px;
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
  cursor: pointer;
  user-select: none;
  transition: background-color 0.2s ease, color 0.2s ease;
}
.dir-row:hover {
  background: rgba(22, 119, 255, 0.06);
}
.dir-row.active {
  background: rgba(22, 119, 255, 0.12);
  color: var(--lx-primary, #1677ff);
  font-weight: 600;
}
/* 展开/折叠按钮：无边框透明按钮，保留足够点击热区 */
.dir-toggle {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 20px;
  height: 20px;
  padding: 0;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 11px;
  cursor: pointer;
  flex: none;
}
.dir-toggle:hover {
  background: rgba(0, 0, 0, 0.06);
}
.dir-toggle-placeholder {
  display: inline-block;
  width: 20px;
  flex: none;
}
.dir-folder-icon {
  color: #faad14;
  font-size: 14px;
  flex: none;
}
/* 目录名称：超长自动省略并通过 title 展示完整路径 */
.dir-name {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: 13px;
}
/* 文件数量徽标：展示当前目录及全部下级子目录的累计文件数 */
.dir-count {
  flex: none;
  padding: 0 6px;
  border-radius: 10px;
  background: var(--lx-canvas-bg, #f5f5f5);
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  font-size: 11px;
  font-weight: 400;
  line-height: 18px;
}
.dir-row.active .dir-count {
  background: rgba(22, 119, 255, 0.12);
  color: var(--lx-primary, #1677ff);
}
/* 子目录缩进：通过左缩进与浅色虚线连接体现层级关系 */
.dir-children {
  margin: 0 0 0 14px;
  padding: 0 0 0 8px;
  border-left: 1px dashed var(--lx-border, #f0f0f0);
  list-style: none;
}
</style>
