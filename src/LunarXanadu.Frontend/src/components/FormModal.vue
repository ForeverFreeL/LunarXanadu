<!--
  文件说明：src/LunarXanadu.Frontend/src/components/FormModal.vue
  模块职责：通用表单弹窗壳组件，统一新增/编辑弹窗的标题、宽高、确认 loading、底部按钮与移动端样式类。
  主要能力：
  - 保留 Ant Design Vue a-modal 的原生 DOM 结构（.ant-modal/.ant-modal-footer/.ant-btn-primary 等），兼容现有 E2E 与全局手机端弹窗样式；
  - 统一 v-model:open 双向绑定、confirmLoading 对应 loading 属性、okText/cancelText、destroyOnClose 与 lx-form-modal 类名；
  - 点击“确定”只向父组件抛出 ok 事件，由业务校验与提交成功后自行关闭弹窗，避免校验失败时弹窗被误关闭；
  - 点击“取消”、右上角关闭、遮罩或 Esc 时同步关闭 open 并抛出 cancel；支持透传 title/footer 插槽与所有 a-modal 剩余属性。
-->
<template>
  <a-modal
    v-bind="$attrs"
    :open="open"
    :title="title"
    :width="width"
    :confirm-loading="loading"
    :destroy-on-close="destroyOnClose"
    :ok-text="okText"
    :cancel-text="cancelText"
    :wrap-class-name="wrapClassName"
    @update:open="handleOpenChange"
    @ok="handleOk"
    @cancel="handleCancel"
  >
    <!-- 默认插槽承载页面原有 a-form 等表单内容，不做字段级二次封装以保留 Ant 表单校验能力 -->
    <slot />
    <!-- 可选标题插槽：需要自定义复杂标题时覆盖默认 title 属性 -->
    <template v-if="$slots.title" #title>
      <slot name="title" />
    </template>
    <!-- 可选底部插槽：需要自定义按钮时覆盖默认确定/取消按钮 -->
    <template v-if="$slots.footer" #footer>
      <slot name="footer" />
    </template>
  </a-modal>
</template>

<script setup>
// 关闭属性自动继承：由根节点 a-modal 通过 v-bind="$attrs" 统一接收 centered、maskClosable、okButtonProps 等属性
defineOptions({ inheritAttrs: false });

const props = defineProps({
  // 弹窗显隐，支持 v-model:open 双向绑定
  open: {
    type: Boolean,
    default: false,
  },
  // 弹窗标题；复杂标题可使用 #title 插槽覆盖
  title: {
    type: [String, Number],
    default: '',
  },
  // 弹窗宽度，数字像素或字符串；手机端由全局样式统一限制在视口内
  width: {
    type: [Number, String],
    default: 720,
  },
  // 确定按钮加载/禁用状态，对应 a-modal 的 confirmLoading，提交期间防止重复点击
  loading: {
    type: Boolean,
    default: false,
  },
  // 关闭时销毁内部表单组件，避免再次打开时残留旧值；默认关闭以保持 Ant 原生行为，表单弹窗建议显式开启
  destroyOnClose: {
    type: Boolean,
    default: false,
  },
  // 确定按钮文案
  okText: {
    type: String,
    default: '确定',
  },
  // 取消按钮文案
  cancelText: {
    type: String,
    default: '取消',
  },
  // 弹窗根类名：默认复用全局 lx-form-modal 表单弹窗样式与手机端宽度限制
  wrapClassName: {
    type: String,
    default: 'lx-form-modal',
  },
});

const emit = defineEmits(['update:open', 'ok', 'cancel']);

/**
 * 同步 a-modal 的 open 状态变化（含点击遮罩、右上角关闭、Esc 以及 v-model 更新），
 * 统一向父组件抛出 update:open，父组件通过 v-model:open 更新显隐状态。
 * @param {boolean} value 新的显隐状态
 */
function handleOpenChange(value) {
  emit('update:open', value);
}

/**
 * 点击确定按钮：仅抛出 ok 事件，不自动关闭弹窗。
 * 业务在 handleOk 中先校验表单、再调用接口，成功后由业务设置 open=false，校验失败或请求失败时保持弹窗打开。
 */
function handleOk() {
  emit('ok');
}

/**
 * 点击取消按钮、关闭图标、遮罩或按 Esc 时触发：确保 v-model:open 被关闭并通知业务取消事件。
 */
function handleCancel() {
  emit('update:open', false);
  emit('cancel');
}
</script>
