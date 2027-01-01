<!--
  文件说明：src/LunarXanadu.Frontend/src/components/TableActions.vue
  模块职责：表格操作列按钮组通用组件，统一权限控制、危险操作样式、二次确认、禁用状态与 testid 透传。
  主要能力：
  - 根据 actions 配置数组渲染按钮，保持原有 `.table-actions` 容器与 Ant link 按钮样式，兼容手机端 108px 操作列自动换行；
  - 每个动作支持 permission（单个/数组权限码）、match、danger、disabled、visible、testId、confirm、onClick；
  - confirm 支持字符串或配置对象，统一使用 Modal.confirm 弹出二次确认，危险操作自动使用 okType='danger' 生成 `.ant-btn-dangerous`；
  - 无权限动作默认不渲染（mode='hide'），也可切换 mode='disable' 渲染禁用按钮；点击统一阻止冒泡避免触发树表行点击。
-->
<template>
  <!-- 容器沿用全局 .table-actions 类名，桌面端间距与手机端紧凑换行样式保持与旧模板一致 -->
  <div v-if="visibleActions.length > 0" class="table-actions">
    <a-button
      v-for="(action, index) in visibleActions"
      :key="action.key || action.id || index"
      :type="buttonType"
      :size="buttonSize"
      :danger="!!action.danger"
      :disabled="resolveDisabled(action)"
      :data-testid="action.testId"
      :title="action.title"
      @click.stop="handleClick(action)"
    >
      {{ action.label }}
    </a-button>
  </div>
</template>

<script setup>
import { computed } from 'vue';
import { Modal } from 'ant-design-vue';
import { usePermission } from '../composables/usePermission';

const props = defineProps({
  // 操作按钮配置数组：{ key, label, permission, match, danger, disabled, visible, title, testId, confirm, onClick }
  actions: {
    type: Array,
    default: () => [],
  },
  // 权限码数组匹配模式：any=任一满足，all=全部满足
  match: {
    type: String,
    default: 'any',
  },
  // 无权限时的处理方式：hide=不渲染按钮（默认，保持原 v-if 语义），disable=渲染禁用按钮
  mode: {
    type: String,
    default: 'hide',
  },
  // 按钮类型，表格操作列默认使用 Ant link 按钮
  buttonType: {
    type: String,
    default: 'link',
  },
  // 按钮尺寸，表格操作列默认使用 small 尺寸
  buttonSize: {
    type: String,
    default: 'small',
  },
});

const emit = defineEmits(['action']);
const { hasPermission } = usePermission();

/**
 * 判断单个动作是否对当前用户可见：
 * visible===false 明确隐藏；具备权限或 mode=disable 时保留渲染。
 * @param {object} action 动作配置
 * @returns {boolean} 是否渲染该动作按钮
 */
function isActionVisible(action) {
  if (!action || action.visible === false) return false;
  return hasPermission(action.permission, action.match || props.match) || props.mode !== 'hide';
}

/**
 * 计算单个动作的禁用状态：业务 disabled 或 mode=disable 且缺少权限时为禁用。
 * @param {object} action 动作配置
 * @returns {boolean} 是否禁用
 */
function resolveDisabled(action) {
  if (action.disabled) return true;
  return !hasPermission(action.permission, action.match || props.match) && props.mode === 'disable';
}

// 过滤掉不可见动作，避免渲染空按钮占位
const visibleActions = computed(() => (props.actions || []).filter((action) => isActionVisible(action)));

/**
 * 执行动作回调并向父组件抛出 action 事件，统一返回 Promise 便于确认弹窗等待异步接口结果。
 * @param {object} action 动作配置
 * @returns {Promise<void>} 动作执行结果
 */
function executeAction(action) {
  emit('action', action);
  if (typeof action.onClick !== 'function') return Promise.resolve();
  return Promise.resolve(action.onClick({ action }));
}

/**
 * 处理按钮点击：
 * - 未配置 confirm：直接执行动作，异步异常由接口拦截器提示，这里吞掉拒绝避免未处理 Promise；
 * - 配置 confirm：弹出二次确认，确认后执行 onClick，失败时让 Promise 拒绝以保持确认框不关闭。
 * @param {object} action 动作配置
 */
function handleClick(action) {
  if (resolveDisabled(action)) return;
  if (!action.confirm) {
    executeAction(action).catch(() => {});
    return;
  }
  // confirm 可为字符串（作为标题）或对象（title/content/okText/cancelText/okType）
  const confirmConfig = typeof action.confirm === 'string' ? { title: action.confirm } : action.confirm || {};
  Modal.confirm({
    title: confirmConfig.title || `确认执行「${action.label}」？`,
    content: confirmConfig.content || '',
    okText: confirmConfig.okText || '确定',
    cancelText: confirmConfig.cancelText || '取消',
    okType: confirmConfig.okType || (action.danger ? 'danger' : 'primary'),
    onOk: () => executeAction(action),
  });
}
</script>
