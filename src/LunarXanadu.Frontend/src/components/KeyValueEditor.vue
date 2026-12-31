<!--
  组件说明：键值对可视化编辑器（src/LunarXanadu.Frontend/src/components/KeyValueEditor.vue）
  适用场景：请求头、查询参数、SQL 参数、模板变量、审批申请变量、MQTT 附加数据、K3 调用参数等配置项，
  用“键名 + 值类型 + 值”的逐行表单替代原始 JSON 文本域，普通用户无需了解 JSON 语法。
  数据契约：v-model 为普通对象；带类型模式（typed=true）按行类型输出文本/数字/布尔/多值数组，
  普通模式所有值统一按文本输出；组件暴露 validate() 返回首个校验错误文本，供父页面提交前拦截。
-->
<template>
  <!-- 根容器：透传 data-testid 便于自动化测试定位整个编辑器 -->
  <div class="kv-editor" :data-testid="testid || undefined">
    <!-- 空状态提示：尚未添加配置项时展示，避免空白区域让用户误以为功能缺失 -->
    <div v-if="!rows.length" class="kv-empty">{{ emptyText }}</div>
    <!-- 逐行编辑区：每行包含键名、可选类型下拉、值输入与删除按钮，所有变更即时回写对象 -->
    <div v-for="(row, index) in rows" :key="row.uid" class="kv-row">
      <a-input
        v-model:value="row.key"
        class="kv-key"
        :placeholder="keyPlaceholder"
        :data-testid="rowTestId('key', index)"
        @change="emitValue"
      />
      <!-- 类型选择：仅在需要区分文本/数字/布尔/多值的场景显示（如审批变量、SQL 参数） -->
      <a-select
        v-if="typed"
        v-model:value="row.type"
        class="kv-type"
        :options="typeOptions"
        :data-testid="rowTestId('type', index)"
        @change="emitValue"
      />
      <a-input
        v-model:value="row.value"
        class="kv-value"
        :placeholder="typed ? valuePlaceholderTyped : valuePlaceholder"
        :data-testid="rowTestId('value', index)"
        @change="emitValue"
      />
      <a-button
        type="text"
        danger
        class="kv-remove"
        :data-testid="rowTestId('remove', index)"
        @click="removeRow(index)"
      >
        <template #icon><MinusCircleOutlined /></template>
      </a-button>
    </div>
    <!-- 底部操作区：添加行按钮与可选填写说明 -->
    <div class="kv-footer">
      <a-button
        type="dashed"
        block
        size="small"
        :data-testid="testid ? `${testid}-add` : undefined"
        @click="addRow"
      >
        <template #icon><PlusOutlined /></template>
        {{ addLabel }}
      </a-button>
      <div v-if="hint" class="kv-hint">{{ hint }}</div>
    </div>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：属性声明、行数据维护、对象组装与校验 =====
// 1. 声明属性与事件：modelValue 为键值对象，typed 控制是否显示类型，testid 透传测试定位；
// 2. 监听外部 modelValue 变化重建行数组，忽略本组件刚回写的数据，避免输入过程被重置；
// 3. 行变化时调用公共工具组装对象并回写，同时缓存当前校验错误；
// 4. 暴露 validate() 与 getValue() 供父页面提交前校验并获取最终对象。
import { onMounted, ref, watch } from 'vue';
import { MinusCircleOutlined, PlusOutlined } from '@ant-design/icons-vue';
import { buildObjectFromRows, rowsFromObject } from '../utils/structuredJson';

const props = defineProps({
  // 双向绑定的键值对象（普通对象），组件变更时通过 update:modelValue 回写
  modelValue: {
    type: Object,
    default: () => ({}),
  },
  // 是否启用类型选择：true 时每行可选择文本/数字/布尔/多值，false 时全部按文本处理
  typed: {
    type: Boolean,
    default: false,
  },
  // 键名输入框占位提示
  keyPlaceholder: {
    type: String,
    default: '名称',
  },
  // 普通模式下的值输入框占位提示
  valuePlaceholder: {
    type: String,
    default: '值',
  },
  // 带类型模式下的值输入框占位提示
  valuePlaceholderTyped: {
    type: String,
    default: '值（多值用逗号分隔）',
  },
  // 键名格式校验正则，例如 SQL 参数名规则；空值表示仅校验非空与重复
  keyPattern: {
    type: [RegExp, String],
    default: null,
  },
  // 键名格式不符时的提示文本
  keyRuleMessage: {
    type: String,
    default: '',
  },
  // 数字类型的值是否允许填写 {{字段键}} 占位符（自定义任务处理器参数模板场景）
  allowPlaceholder: {
    type: Boolean,
    default: false,
  },
  // 重复键是否忽略大小写（请求头、SQL 参数等不区分大小写的场景）
  ignoreCaseKeys: {
    type: Boolean,
    default: false,
  },
  // 行类型提示映射（键名 -> string/number/boolean/list）：仅当带类型模式下该键值为空时用于预选类型
  typeHints: {
    type: Object,
    default: () => ({}),
  },
  // 自动化测试定位标识：根容器与行内控件会基于该标识生成 data-testid
  testid: {
    type: String,
    default: '',
  },
  // 添加行按钮文案
  addLabel: {
    type: String,
    default: '添加一项',
  },
  // 空状态提示文案
  emptyText: {
    type: String,
    default: '暂无配置项，点击下方按钮添加',
  },
  // 底部补充说明
  hint: {
    type: String,
    default: '',
  },
});

const emit = defineEmits(['update:modelValue', 'change']);

// 行唯一标识种子：每次重建行数组时自增，保证 v-for 的 key 稳定且不与旧行冲突
let uidSeed = 0;
// 生成行唯一标识的辅助函数
const nextUid = () => `kv-${(uidSeed += 1)}`;

// 类型下拉选项：文本、数字、布尔（是/否）、多值（数组）
const typeOptions = [
  { value: 'string', label: '文本' },
  { value: 'number', label: '数字' },
  { value: 'boolean', label: '布尔' },
  { value: 'list', label: '多值' },
];

// 编辑行数组：每行为 { uid, key, type, value }
const rows = ref([]);
// 最近一次由本组件回写对象的序列化文本，用于忽略父组件回写触发的重建
let lastEmittedJson = '';
// 当前行数据组装时的首个校验错误，供 validate() 返回
const currentError = ref(null);

// 根据外部 modelValue 重建编辑行；数组和 null 等非对象值按空对象处理
function hydrate(value) {
  const source = value && typeof value === 'object' && !Array.isArray(value) ? value : {};
  rows.value = rowsFromObject(source, props.typed, props.typeHints).map((row) => ({ ...row, uid: nextUid() }));
  currentError.value = null;
}

// 组装当前行数据为对象并同步错误文本，不触发事件
function buildResult() {
  return buildObjectFromRows(rows.value, {
    typed: props.typed,
    keyPattern: props.keyPattern,
    keyRuleMessage: props.keyRuleMessage,
    allowPlaceholder: props.allowPlaceholder,
    ignoreCaseKeys: props.ignoreCaseKeys,
  });
}

// 行数据变更后回写父组件：先更新错误缓存，再记录本次输出并触发双向绑定与变更事件
function emitValue() {
  const { value, error } = buildResult();
  currentError.value = error;
  lastEmittedJson = JSON.stringify(value);
  emit('update:modelValue', value);
  emit('change', value);
}

// 添加一个空白行：仅更新本地行数组，待用户填写后再回写对象，避免新增空行立即改变外部数据
function addRow() {
  rows.value.push({ uid: nextUid(), key: '', type: 'string', value: '' });
}

// 删除指定行并立即回写剩余配置
function removeRow(index) {
  rows.value.splice(index, 1);
  emitValue();
}

// 生成行内控件测试标识：未配置 testid 时返回 undefined，避免生成无意义属性
function rowTestId(kind, index) {
  return props.testid ? `${props.testid}-${kind}-${index}` : undefined;
}

// 监听外部 modelValue：若与最近回写内容一致说明是自身触发的回流，跳过重建；否则按新对象回填
watch(
  () => props.modelValue,
  (value) => {
    const json = JSON.stringify(value ?? {});
    if (json === lastEmittedJson) return;
    hydrate(value);
  },
  { immediate: true },
);

// 监听类型模式切换：切换后按新模式重新回填当前对象，避免行类型与展示不一致
watch(
  () => props.typed,
  () => {
    lastEmittedJson = '';
    hydrate(props.modelValue);
  },
);

// 监听行类型提示变化（如审批流程切换导致条件变量类型变化）：重新回填行数据以应用新的预选类型
watch(
  () => props.typeHints,
  () => {
    lastEmittedJson = '';
    hydrate(props.modelValue);
  },
  { deep: true },
);

// 首次挂载后同步一次错误状态，保证未编辑时直接提交也能拿到当前行校验结果
onMounted(() => {
  currentError.value = buildResult().error;
});

// 校验当前行数据：返回首个错误文本，全部通过返回 null
function validate() {
  const { error } = buildResult();
  currentError.value = error;
  return error || null;
}

// 获取当前组装后的键值对象：供父组件在提交或预览时读取
function getValue() {
  return buildResult().value;
}

defineExpose({ validate, getValue });
</script>

<style scoped>
/* 键值对编辑器容器：与动态表单字段宽度保持一致 */
.kv-editor {
  width: 100%;
}
/* 空状态提示：浅色小字，不占用过多高度 */
.kv-empty {
  padding: 6px 0 10px;
  font-size: 12px;
  color: var(--lx-text-secondary, #8c8c8c);
}
/* 单行布局：键名、可选类型、值依次横向排列，窄屏下允许换行 */
.kv-row {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
  margin-bottom: 8px;
}
/* 键名输入：占约三分之一宽度，保证长键名可读 */
.kv-key {
  flex: 0 0 34%;
  min-width: 140px;
}
/* 类型下拉：固定宽度，避免挤压值输入框 */
.kv-type {
  flex: 0 0 88px;
  width: 88px;
}
/* 值输入：占据剩余空间并允许收缩 */
.kv-value {
  flex: 1;
  min-width: 140px;
}
/* 删除按钮：固定图标宽度 */
.kv-remove {
  flex: 0 0 auto;
  padding: 0 4px;
}
/* 底部操作区：与行间距保持一致 */
.kv-footer {
  margin-top: 2px;
}
/* 补充说明：浅色小字帮助用户理解填写规则 */
.kv-hint {
  margin-top: 6px;
  font-size: 12px;
  line-height: 1.45;
  color: var(--lx-text-secondary, #8c8c8c);
}
/* 移动端适配：键名与值各占整行，类型与删除按钮同排显示，避免输入框过窄 */
@media (max-width: 576px) {
  .kv-key,
  .kv-value {
    flex: 1 1 100%;
  }
  .kv-type {
    flex: 1;
    width: auto;
  }
}
</style>
