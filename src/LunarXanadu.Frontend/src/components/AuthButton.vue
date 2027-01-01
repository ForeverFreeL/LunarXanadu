<!--
  文件说明：src/LunarXanadu.Frontend/src/components/AuthButton.vue
  模块职责：带权限校验的通用按钮组件，统一替代页面中重复的 `v-if="can('xxx')"` + `<a-button>` 写法。
  主要能力：
  - 根据 permission 权限码（单个或数组）与 match（任一/全部）判断当前用户是否具备操作权限；
  - 支持 mode="hide"（默认，无权限时不渲染按钮）与 mode="disable"（无权限时保留按钮但禁用）；
  - 透传所有 a-button 属性（type/danger/loading/data-testid 等）与默认插槽/图标插槽，保持现有 Ant 按钮 DOM 结构与 E2E 选择器不变；
  - 无权限或按钮禁用时拦截点击事件，避免隐藏逻辑外的误触发。
-->
<template>
  <a-button
    v-if="visible"
    v-bind="$attrs"
    :disabled="resolvedDisabled"
    @click="handleClick"
  >
    <!-- 透传全部具名插槽（例如 #icon 图标插槽），保证按钮图标与现有页面表现一致 -->
    <template v-for="(_, name) in $slots" #[name]="slotProps">
      <slot :name="name" v-bind="slotProps" />
    </template>
  </a-button>
</template>

<script setup>
import { computed } from 'vue';
import { usePermission } from '../composables/usePermission';

// 关闭属性自动继承：由根节点 a-button 通过 v-bind="$attrs" 统一接收 type、danger、loading、data-testid 等属性
defineOptions({ inheritAttrs: false });

const props = defineProps({
  // 权限码：支持单个字符串或字符串数组；不传表示无需权限直接渲染
  permission: {
    type: [String, Array],
    default: '',
  },
  // 权限码数组匹配模式：any=任一满足即可，all=全部满足
  match: {
    type: String,
    default: 'any',
  },
  // 无权限时的处理方式：hide=不渲染按钮（兼容原有 v-if 行为），disable=渲染禁用按钮（便于用户感知功能存在）
  mode: {
    type: String,
    default: 'hide',
  },
  // 业务自身传入的禁用状态，与权限禁用状态取并集
  disabled: {
    type: Boolean,
    default: false,
  },
});

const emit = defineEmits(['click']);
const { hasPermission } = usePermission();

// 当前用户是否满足该按钮权限要求
const permitted = computed(() => hasPermission(props.permission, props.match));
// hide 模式下无权限不渲染按钮；disable 模式下始终渲染以便展示禁用态
const visible = computed(() => permitted.value || props.mode !== 'hide');
// 按钮最终禁用状态：业务禁用或无权限且处于 disable 模式
const resolvedDisabled = computed(() => props.disabled || (!permitted.value && props.mode === 'disable'));

/**
 * 按钮点击事件：仅当具备权限且未禁用时向父组件抛出 click。
 * @param {MouseEvent} event 点击事件对象
 */
function handleClick(event) {
  if (!permitted.value || props.disabled) return;
  emit('click', event);
}
</script>
