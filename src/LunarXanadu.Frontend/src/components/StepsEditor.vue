<!--
  组件说明：执行步骤可视化编排编辑器（src/LunarXanadu.Frontend/src/components/StepsEditor.vue）
  适用场景：定时任务/后台任务中 workflow 处理器的 steps 参数，用可增删、可上下移动的步骤卡片
  替代原始 JSON 数组文本输入；每步可选择处理器（排除嵌套 workflow 与自定义处理器）、填写步骤名称、
  执行条件（基于上一步返回结果）、失败是否继续，并按所选处理器的字段元数据渲染步骤参数表单。
  数据契约：v-model 为步骤对象数组，与后端 workflow 处理器的 steps 数组结构一致；
  暴露 validate() 返回首个校验错误文本，供外层任务参数表单提交前拦截。
-->
<template>
  <!-- 根容器：透传测试标识，内部每个步骤卡片、字段均有独立测试定位 -->
  <div class="steps-editor" :data-testid="testid || undefined">
    <!-- 空状态提示：尚未添加步骤时展示 -->
    <div v-if="!steps.length" class="step-empty">还没有执行步骤，点击下方按钮添加第一步</div>
    <!-- 步骤卡片列表：按顺序展示，每张卡片包含步骤信息、执行条件、步骤参数与失败策略 -->
    <div
      v-for="(step, index) in steps"
      :key="step.uid"
      class="step-card"
      :data-testid="stepTestId('card', index)"
    >
      <!-- 卡片头部：步骤序号、步骤名称、上移/下移与删除按钮 -->
      <div class="step-head">
        <span class="step-index">第 {{ index + 1 }} 步</span>
        <a-input
          v-model:value="step.name"
          class="step-name"
          placeholder="步骤名称（选填，如 查询数据）"
          :maxlength="64"
          :data-testid="stepTestId('name', index)"
          @change="emitValue"
        />
        <a-button size="small" :disabled="index === 0" @click="moveStep(index, -1)">上移</a-button>
        <a-button size="small" :disabled="index === steps.length - 1" @click="moveStep(index, 1)">下移</a-button>
        <a-button type="text" danger size="small" :data-testid="stepTestId('remove', index)" @click="removeStep(index)">
          删除
        </a-button>
      </div>
      <!-- 处理器与执行条件：处理器选项来自处理器元数据，条件用于根据上一步返回文本决定是否跳过本步 -->
      <a-row :gutter="[12, 0]">
        <a-col :xs="24" :sm="12">
          <div class="step-label">处理器</div>
          <a-select
            :value="step.handler || undefined"
            show-search
            option-filter-prop="label"
            placeholder="选择该步骤调用的处理器"
            style="width: 100%"
            :options="handlerOptionsFor(step)"
            :data-testid="stepTestId('handler', index)"
            @change="(value) => handleHandlerChange(step, value)"
          />
        </a-col>
        <a-col :xs="24" :sm="12">
          <div class="step-label">执行条件（可选，基于上一步返回结果）</div>
          <div class="step-when">
            <a-select
              v-model:value="step.whenType"
              style="width: 120px"
              :options="whenOptions"
              :data-testid="stepTestId('when-type', index)"
              @change="emitValue"
            />
            <a-input
              v-model:value="step.whenValue"
              :disabled="!step.whenType"
              placeholder="条件值（选填）"
              :data-testid="stepTestId('when-value', index)"
              @change="emitValue"
            />
          </div>
        </a-col>
      </a-row>
      <!-- 步骤参数：带字段元数据的处理器复用任务动态字段组件，其余处理器退化为文本参数输入 -->
      <div class="step-label" style="margin-top: 10px">步骤参数</div>
      <task-payload-fields
        v-if="hasFields(step.handler)"
        :ref="(el) => setFieldRef(step.uid, el)"
        :model-value="step.payloadJson"
        :handler="handlerMeta(step.handler)"
        :handlers="handlers"
        :testid-prefix="stepPrefix(index)"
        @update:model-value="(value) => handlePayloadJsonChange(step, value)"
      />
      <a-input
        v-else
        v-model:value="step.payloadText"
        placeholder="步骤参数文本（选填，例如 hello）"
        :data-testid="stepTestId('payload', index)"
        @change="emitValue"
      />
      <!-- 失败策略：开启后该步骤失败仍继续执行后续步骤 -->
      <div class="step-foot">
        <a-switch
          v-model:checked="step.continueOnError"
          checked-children="失败继续"
          un-checked-children="失败即停止"
          :data-testid="stepTestId('continue', index)"
          @change="emitValue"
        />
        <span class="step-foot-hint">开启后该步骤失败时继续执行后续步骤（全局“遇错停止”关闭时同样继续）</span>
      </div>
    </div>
    <!-- 添加步骤按钮：最多允许 20 步，与后端 workflow 处理器上限保持一致 -->
    <a-button
      type="dashed"
      block
      :disabled="steps.length >= 20"
      :data-testid="testid ? `${testid}-add` : undefined"
      @click="addStep"
    >
      添加执行步骤（{{ steps.length }}/20）
    </a-button>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：步骤行维护、处理器切换、嵌套字段校验与数组序列化 =====
// 1. 声明属性与事件：modelValue 为步骤对象数组，handlers 为可选处理器元数据列表；
// 2. 监听外部数组变化重建步骤卡片，忽略本组件刚回写的数组，避免输入过程重置；
// 3. 步骤变更时组装与后端一致的 steps 数组（name/handler/payload/when/continueOnError）并回写；
// 4. 暴露 validate() 校验步骤数量、处理器必填、条件值完整性与嵌套参数表单校验结果。
import { computed, ref, watch } from 'vue';
import TaskPayloadFields from './TaskPayloadFields.vue';

const props = defineProps({
  // 双向绑定的步骤数组，组件变更时通过 update:modelValue 回写
  modelValue: {
    type: Array,
    default: () => [],
  },
  // 可选处理器元数据列表（含 fields 字段定义），用于步骤处理器下拉与步骤参数字段渲染
  handlers: {
    type: Array,
    default: () => [],
  },
  // 字段元数据声明的可选步骤处理器名称清单：非空时仅展示清单内的处理器，避免普通用户选到后端禁止的处理器
  options: {
    type: Array,
    default: () => [],
  },
  // 自动化测试定位标识
  testid: {
    type: String,
    default: '',
  },
});

const emit = defineEmits(['update:modelValue', 'change']);

// 步骤卡片唯一标识种子
let uidSeed = 0;
// 生成步骤唯一标识
const nextUid = () => `step-${(uidSeed += 1)}`;

// 条件下拉选项：无条件、包含、不包含、等于
const whenOptions = [
  { value: '', label: '无条件' },
  { value: 'contains', label: '包含' },
  { value: 'notContains', label: '不包含' },
  { value: 'equals', label: '等于' },
];

// 步骤卡片数组：每项含 uid、名称、处理器、两种参数承载方式、条件与失败继续标记
const steps = ref([]);
// 最近一次由本组件回写数组的序列化文本，用于忽略父组件回流
let lastEmittedJson = '';
// 嵌套动态字段组件实例表：key 为步骤 uid，value 为 TaskPayloadFields 暴露的实例
const fieldRefs = new Map();

// 按名称查找处理器元数据；未找到时返回 null
function handlerMeta(name) {
  if (!name) return null;
  return props.handlers.find((item) => item.name === name) || null;
}

// 判断处理器是否声明了字段定义：有字段时渲染动态字段表单，无字段时渲染文本参数输入框
function hasFields(name) {
  const meta = handlerMeta(name);
  return !!(meta && Array.isArray(meta.fields) && meta.fields.length > 0);
}

// 步骤可选处理器下拉选项：排除 workflow 自身（后端禁止嵌套）与自定义处理器（注册表无法在步骤中解析），
// 字段元数据提供 options 时再按清单过滤，确保只展示后端允许作为步骤执行的处理器。
const baseHandlerOptions = computed(() => {
  const allowList = Array.isArray(props.options) && props.options.length > 0 ? props.options : null;
  return props.handlers
    .filter((item) => item.name !== 'workflow' && !item.isCustom)
    .filter((item) => !allowList || allowList.includes(item.name))
    .map((item) => ({ value: item.name, label: `${item.name} - ${item.description || ''}` }));
});

// 生成指定步骤的处理器下拉选项：若历史配置使用了不在清单中的处理器，追加一个原值选项避免回显丢失
function handlerOptionsFor(step) {
  const options = baseHandlerOptions.value;
  if (step.handler && !options.some((item) => item.value === step.handler)) {
    return [...options, { value: step.handler, label: `${step.handler}（当前值）` }];
  }
  return options;
}

// 把单个后端步骤对象转换为编辑结构：兼容 payload 为字符串或对象，以及 when 三种条件键
function hydrateStep(raw) {
  const step = raw && typeof raw === 'object' ? raw : {};
  const handler = typeof step.handler === 'string' ? step.handler : '';
  const useFields = hasFields(handler);
  let payloadText = '';
  let payloadJson = '{}';
  const payload = step.payload;
  if (useFields) {
    if (payload && typeof payload === 'object') payloadJson = JSON.stringify(payload, null, 2);
    else if (typeof payload === 'string' && payload.trim().startsWith('{')) payloadJson = payload;
  } else if (typeof payload === 'string') {
    payloadText = payload;
  } else if (payload !== undefined && payload !== null) {
    payloadText = JSON.stringify(payload);
  }
  // 解析条件：优先按下拉顺序取第一个非空条件键，保存时按单条件重建 when 对象
  let whenType = '';
  let whenValue = '';
  const when = step.when && typeof step.when === 'object' ? step.when : null;
  if (when) {
    if (typeof when.contains === 'string' && when.contains) {
      whenType = 'contains';
      whenValue = when.contains;
    } else if (typeof when.notContains === 'string' && when.notContains) {
      whenType = 'notContains';
      whenValue = when.notContains;
    } else if (typeof when.equals === 'string' && when.equals) {
      whenType = 'equals';
      whenValue = when.equals;
    }
  }
  return {
    uid: nextUid(),
    name: typeof step.name === 'string' ? step.name : '',
    handler,
    payloadText,
    payloadJson,
    whenType,
    whenValue,
    continueOnError: step.continueOnError === true,
  };
}

// 根据外部步骤数组重建步骤卡片；非数组统一按空数组处理
function hydrate(value) {
  const list = Array.isArray(value) ? value : [];
  steps.value = list.map((item) => hydrateStep(item));
}

// 组装当前步骤卡片为后端所需 steps 数组：payload 按处理器字段模式还原为对象或文本
function buildSteps() {
  return steps.value.map((step) => {
    const item = {};
    const name = (step.name || '').trim();
    if (name) item.name = name;
    item.handler = step.handler || '';
    if (step.handler) {
      if (hasFields(step.handler)) {
        const text = (step.payloadJson || '').trim();
        if (text) {
          try {
            item.payload = JSON.parse(text);
          } catch {
            // 异常文本保留原文，由提交前校验拦截，避免静默丢弃用户输入。
            item.payload = text;
          }
        }
      } else if ((step.payloadText || '').trim()) {
        item.payload = step.payloadText;
      }
    }
    if (step.whenType && step.whenValue) {
      item.when = { [step.whenType]: step.whenValue };
    }
    if (step.continueOnError) item.continueOnError = true;
    return item;
  });
}

// 步骤变更后回写父组件：记录本次数组序列化文本并触发双向绑定与变更事件
function emitValue() {
  const value = buildSteps();
  lastEmittedJson = JSON.stringify(value);
  emit('update:modelValue', value);
  emit('change', value);
}

// 添加一个空白步骤：默认不带处理器与参数，等待用户选择处理器后展开对应参数字段
function addStep() {
  if (steps.value.length >= 20) return;
  steps.value.push({
    uid: nextUid(),
    name: '',
    handler: '',
    payloadText: '',
    payloadJson: '{}',
    whenType: '',
    whenValue: '',
    continueOnError: false,
  });
  emitValue();
}

// 删除指定步骤并回写
function removeStep(index) {
  steps.value.splice(index, 1);
  emitValue();
}

// 上移或下移步骤：交换相邻卡片并回写顺序
function moveStep(index, delta) {
  const target = index + delta;
  if (target < 0 || target >= steps.value.length) return;
  const list = steps.value;
  [list[index], list[target]] = [list[target], list[index]];
  emitValue();
}

// 切换步骤处理器：重置该步骤参数，避免旧处理器参数结构与新处理器不匹配
function handleHandlerChange(step, value) {
  step.handler = value || '';
  step.payloadText = '';
  step.payloadJson = '{}';
  emitValue();
}

// 接收嵌套动态字段组件回传的 JSON 参数文本：更新步骤后同步回写外层
function handlePayloadJsonChange(step, value) {
  step.payloadJson = value;
  emitValue();
}

// 登记/清理嵌套动态字段组件实例，用于提交前收集校验错误
function setFieldRef(uid, instance) {
  if (instance) fieldRefs.set(uid, instance);
  else fieldRefs.delete(uid);
}

// 生成嵌套字段测试前缀：按步骤序号区分，如 step-1、step-2，避免多步同名字段测试定位冲突
function stepPrefix(index) {
  return `step-${index + 1}`;
}

// 生成步骤内控件测试标识
function stepTestId(kind, index) {
  return props.testid ? `${props.testid}-${kind}-${index}` : undefined;
}

// 监听外部步骤数组：与最近回写内容一致时忽略，否则重建编辑器
watch(
  () => props.modelValue,
  (value) => {
    const json = JSON.stringify(Array.isArray(value) ? value : []);
    if (json === lastEmittedJson) return;
    hydrate(value);
  },
  { immediate: true },
);

// 提交前校验：步骤数量 1-20、每步处理器必填、条件值完整、嵌套动态字段全部通过
function validate() {
  const count = steps.value.length;
  if (count === 0) return '请至少添加一个执行步骤';
  if (count > 20) return '执行步骤最多 20 个';
  for (let index = 0; index < count; index += 1) {
    const step = steps.value[index];
    if (!step.handler) return `第 ${index + 1} 步请选择处理器`;
    if (step.whenType && !(step.whenValue || '').trim()) {
      return `第 ${index + 1} 步已选择执行条件，请填写条件值`;
    }
    if (step.whenValue && !step.whenType) {
      return `第 ${index + 1} 步已填写条件值，请选择条件类型`;
    }
    if (hasFields(step.handler)) {
      const error = fieldRefs.get(step.uid)?.validate?.();
      if (error) return `第 ${index + 1} 步：${error}`;
    }
  }
  return null;
}

// 获取当前组装后的步骤数组
function getValue() {
  return buildSteps();
}

defineExpose({ validate, getValue });
</script>

<style scoped>
/* 步骤编辑器容器 */
.steps-editor {
  width: 100%;
}
/* 空状态提示 */
.step-empty {
  padding: 8px 0 10px;
  font-size: 12px;
  color: var(--lx-text-secondary, #8c8c8c);
}
/* 步骤卡片：浅色背景与边框区分每一步的编辑区域 */
.step-card {
  margin-bottom: 12px;
  padding: 12px;
  border: 1px solid var(--lx-border-color, #e8e8e8);
  border-radius: 6px;
  background: var(--lx-fill-secondary, #fafafa);
}
/* 卡片头部：序号、名称与排序删除按钮横向排布 */
.step-head {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
  margin-bottom: 10px;
}
/* 步骤序号标签 */
.step-index {
  flex: 0 0 auto;
  font-weight: 600;
  color: var(--lx-text-primary, #262626);
}
/* 步骤名称输入：占据剩余空间 */
.step-name {
  flex: 1;
  min-width: 160px;
}
/* 字段小标签 */
.step-label {
  margin-bottom: 4px;
  font-size: 12px;
  color: var(--lx-text-secondary, #595959);
}
/* 条件行：类型下拉与条件值横向排列 */
.step-when {
  display: flex;
  gap: 8px;
}
/* 卡片底部：失败继续开关与说明文字 */
.step-foot {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
  margin-top: 10px;
}
/* 失败策略说明文字 */
.step-foot-hint {
  font-size: 12px;
  color: var(--lx-text-secondary, #8c8c8c);
}
</style>
