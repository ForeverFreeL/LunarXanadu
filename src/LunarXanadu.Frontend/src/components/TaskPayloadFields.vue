<!--
  组件说明：动态任务参数表单组件（src/LunarXanadu.Frontend/src/components/TaskPayloadFields.vue）
  对应后端：/api/system/jobs/handlers 与 /api/monitor/tasks/handlers 返回的处理器 fields 元数据（TaskHandlerFieldDto）
  核心流程：根据选中处理器的字段定义动态渲染 string/textarea/number/boolean/select/json 输入控件，
           其中 json 字段不再让用户手写原始 JSON：请求头/查询参数/SQL 参数/模板变量等使用键值对编辑器，
           执行步骤使用步骤编排编辑器；字段值由组件内部序列化为 JSON 字符串通过 v-model 回传给父页面
           （任务 Payload），并在提交前校验必填项与结构化字段的行级错误。
  使用位置：定时任务新增/编辑弹窗、后台任务新建弹窗、自定义任务处理器参数模板编辑。
-->
<template>
  <!-- 动态字段容器：响应式网格（移动端单列），保留 data-testid 便于自动化测试确认表单已按处理器元数据渲染 -->
  <div class="task-payload-fields" :data-testid="`${testidPrefix}-payload-fields`">
    <a-row :gutter="16">
      <a-col
        v-for="field in fields"
        :key="field.key"
        :xs="24"
        :sm="24"
        :md="isWideField(field) ? 24 : 12"
      >
        <a-form-item
          :label="field.label || field.key"
          :required="field.required"
          class="task-field-item"
        >
          <!-- 单行文本字段：适用于地址、编码、动作名等短文本 -->
          <a-input
            v-if="field.type === 'string'"
            v-model:value="values[field.key]"
            allow-clear
            :maxlength="2000"
            :placeholder="field.placeholder || ''"
            :data-testid="`${testidPrefix}-field-${field.key}`"
            @change="emitValue"
          />
          <!-- 多行文本字段：适用于请求体、通知内容等长文本，默认两行高度保持弹窗紧凑 -->
          <a-textarea
            v-else-if="field.type === 'textarea'"
            v-model:value="values[field.key]"
            :rows="isWideField(field) ? 3 : 2"
            :maxlength="6000"
            :placeholder="field.placeholder || ''"
            :data-testid="`${testidPrefix}-field-${field.key}`"
            @change="emitValue"
          />
          <!-- 数字字段：普通模式使用数字输入框；参数模板模式改用文本输入以支持 {{字段键}} 占位符 -->
          <template v-else-if="field.type === 'number'">
            <a-input
              v-if="templateMode"
              v-model:value="values[field.key]"
              :placeholder="field.placeholder || '填写数字或 {{字段键}} 占位符'"
              :data-testid="`${testidPrefix}-field-${field.key}`"
              @change="emitValue"
            />
            <a-input-number
              v-else
              v-model:value="values[field.key]"
              class="task-field-number"
              :placeholder="field.placeholder || ''"
              :data-testid="`${testidPrefix}-field-${field.key}`"
              @change="emitValue"
            />
          </template>
          <!-- 布尔字段：开关类参数（允许写操作、允许 DDL、遇错停止等） -->
          <a-switch
            v-else-if="field.type === 'boolean'"
            v-model:checked="values[field.key]"
            :data-testid="`${testidPrefix}-field-${field.key}`"
            @change="emitValue"
          />
          <!-- 下拉字段：请求方法等枚举参数 -->
          <a-select
            v-else-if="field.type === 'select'"
            v-model:value="values[field.key]"
            :placeholder="field.placeholder || '请选择'"
            :options="(field.options || []).map((item) => ({ label: item, value: item }))"
            :data-testid="`${testidPrefix}-field-${field.key}`"
            @change="emitValue"
          />
          <!-- 执行步骤字段：使用步骤编排编辑器，每步选择处理器并填写参数，避免手写 JSON 数组 -->
          <steps-editor
            v-else-if="isStepsField(field)"
            :ref="(el) => setFieldRef(field.key, el)"
            :model-value="values[field.key]"
            :handlers="handlers"
            :options="field.options || []"
            :testid="`${testidPrefix}-field-${field.key}`"
            @update:model-value="(value) => handleStructuredChange(field.key, value)"
          />
          <!-- 其余 JSON 字段（请求头、查询参数、SQL 参数、模板变量、自定义键值对象）：使用键值对编辑器 -->
          <key-value-editor
            v-else
            :ref="(el) => setFieldRef(field.key, el)"
            :model-value="values[field.key]"
            :typed="field.key === 'parameters'"
            :key-pattern="field.key === 'parameters' ? '^[A-Za-z_][A-Za-z0-9_]*$' : null"
            key-rule-message="SQL 参数名需以字母或下划线开头，仅包含字母、数字和下划线"
            :ignore-case-keys="field.key === 'headers' || field.key === 'parameters'"
            :allow-placeholder="templateMode"
            :key-placeholder="keyPlaceholderForField(field)"
            :value-placeholder="valuePlaceholderForField(field)"
            :testid="`${testidPrefix}-field-${field.key}`"
            @update:model-value="(value) => handleStructuredChange(field.key, value)"
          />
          <!-- 字段帮助说明：展示该参数的业务含义与填写方式 -->
          <div v-if="field.help" class="task-field-help">{{ field.help }}</div>
        </a-form-item>
      </a-col>
    </a-row>
  </div>
</template>

<script setup>
// ===== 脚本逻辑分区 =====
// 1. 声明属性与事件：handler 为处理器元数据，modelValue 为 JSON 参数文本，testidPrefix 区分页面定位前缀，
//    handlers 为可选处理器列表（透传给步骤编辑器作为步骤处理器下拉），templateMode 表示参数模板编辑场景；
// 2. 监听处理器与参数文本变化，把 JSON 参数解析回填到字段表单（JSON 字段解析为对象/数组后交给结构化编辑器）；
// 3. 字段修改时把表单值（含结构化对象与步骤数组）序列化为 JSON 字符串回传父页面；
// 4. 提供 validate 方法校验必填字段并收集结构化子编辑器（键值对/步骤）的校验错误，供父页面提交前调用。
import { defineAsyncComponent, reactive, ref, watch } from 'vue';
import KeyValueEditor from './KeyValueEditor.vue';

// 步骤编排编辑器采用异步组件加载：步骤编辑器内部会复用本组件渲染每步参数字段，异步加载可避免组件互相静态引用成环。
const StepsEditor = defineAsyncComponent(() => import('./StepsEditor.vue'));

const props = defineProps({
  // 当前选中的任务处理器元数据（含 fields 字段列表），来自处理器列表接口
  handler: {
    type: Object,
    default: null,
  },
  // 父页面双向绑定的参数 JSON 文本，表单变更时通过 update:modelValue 回写
  modelValue: {
    type: String,
    default: '',
  },
  // 自动化测试定位前缀：job 用于定时任务页，task 用于后台任务页，custom-template 用于处理器模板编辑
  testidPrefix: {
    type: String,
    default: 'job',
  },
  // 可选处理器元数据列表：步骤编辑器展示步骤处理器下拉选项时使用
  handlers: {
    type: Array,
    default: () => [],
  },
  // 参数模板编辑模式：数字字段允许填写 {{字段键}} 占位符，键值对中数字类型同样允许占位符
  templateMode: {
    type: Boolean,
    default: false,
  },
});

const emit = defineEmits(['update:modelValue']);

// 当前处理器的字段定义列表，空数组时组件不渲染任何内容（由父页面回退到文本参数输入框）
const fields = ref([]);
// 字段表单值对象：键为字段 key，值按字段类型保存字符串、数字、布尔、JSON 对象（键值字段）或步骤数组（steps 字段）
const values = reactive({});
// 最近一次由本组件序列化回传的 JSON 文本，用于忽略父组件回写引发的重复解析
let lastEmitted = '';
// 结构化子编辑器实例表：key 为字段键（如 headers/steps），用于提交前收集行级校验错误
const fieldRefs = {};

// 登记或清理结构化子编辑器实例
function setFieldRef(key, instance) {
  if (instance) fieldRefs[key] = instance;
  else delete fieldRefs[key];
}

// 判断字段是否独占整行：SQL 语句、步骤编排与所有键值/JSON 字段需要更大编辑区，其余字段两列并排缩短弹窗高度
function isWideField(field) {
  return field.key === 'sql' || field.key === 'body' || field.type === 'json';
}

// 判断字段是否为执行步骤数组字段
function isStepsField(field) {
  return field.type === 'json' && field.key === 'steps';
}

// 根据字段键生成键值对编辑器键名占位提示：用业务语言引导填写，避免用户看到示例 JSON 字符串
function keyPlaceholderForField(field) {
  switch (field.key) {
    case 'headers':
      return '请求头名称，如 Authorization';
    case 'query':
      return '参数名，如 page';
    case 'parameters':
      return '参数名，如 userId';
    case 'variables':
      return '变量名，如 name';
    default:
      return '字段名称';
  }
}

// 根据字段键生成键值对编辑器值占位提示
function valuePlaceholderForField(field) {
  switch (field.key) {
    case 'headers':
      return '请求头值';
    case 'query':
      return '参数值';
    case 'parameters':
      return '参数值';
    case 'variables':
      return '变量值';
    default:
      return '字段值';
  }
}

// 把字段值数组转换为 JSON 字符串：
// 标量字段与旧逻辑一致，空的可选字段不写入结果对象；json 字段直接写入对象（键值对）或数组（步骤），
// 若为空对象/空数组且字段非必填则不写入，保持与旧版默认行为一致。
function serializeValues() {
  const result = {};
  for (const field of fields.value) {
    const value = values[field.key];
    const type = field.type || 'string';
    if (type === 'boolean') {
      result[field.key] = Boolean(value);
      continue;
    }
    if (type === 'number') {
      if (value === null || value === undefined || value === '') {
        continue;
      }
      // 模板模式允许数字字段填写 {{字段键}} 占位符，此时保持字符串原样以便后端运行期替换。
      if (props.templateMode && typeof value === 'string' && value.includes('{{')) {
        result[field.key] = value;
        continue;
      }
      const numberValue = Number(value);
      if (Number.isNaN(numberValue)) {
        if (props.templateMode) result[field.key] = String(value);
        continue;
      }
      result[field.key] = numberValue;
      continue;
    }
    if (type === 'json') {
      if (isStepsField(field)) {
        const list = Array.isArray(value) ? value : [];
        if (!list.length && !field.required) {
          continue;
        }
        result[field.key] = list;
        continue;
      }
      const obj = value && typeof value === 'object' && !Array.isArray(value) ? value : {};
      if (!Object.keys(obj).length && !field.required) {
        continue;
      }
      result[field.key] = obj;
      continue;
    }
    const text = value === null || value === undefined ? '' : String(value);
    if (!text && !field.required) {
      continue;
    }
    result[field.key] = text;
  }
  return JSON.stringify(result);
}

// 将当前表单值序列化并通知父页面更新参数文本，同时记录 lastEmitted 避免自身回写触发重新解析
function emitValue() {
  const serialized = serializeValues();
  lastEmitted = serialized;
  emit('update:modelValue', serialized);
}

// 处理结构化子编辑器（键值对/步骤）回传的值：替换对应字段值后立即回写外层参数文本
function handleStructuredChange(key, value) {
  values[key] = value;
  emitValue();
}

// 解析旧值中的 JSON 对象或数组：兼容历史数据把 json 字段保存为字符串的情况，失败时回退为空值
function parseStructuredValue(raw, expectArray) {
  if (expectArray) {
    if (Array.isArray(raw)) return raw;
    if (typeof raw === 'string' && raw.trim()) {
      try {
        const parsed = JSON.parse(raw);
        return Array.isArray(parsed) ? parsed : [];
      } catch {
        return [];
      }
    }
    return [];
  }
  if (raw && typeof raw === 'object' && !Array.isArray(raw)) return raw;
  if (typeof raw === 'string' && raw.trim()) {
    try {
      const parsed = JSON.parse(raw);
      return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : {};
    } catch {
      return {};
    }
  }
  return {};
}

// 根据处理器字段定义与当前 modelValue 回填表单：布尔默认 false、数字为空、json 字段回填对象或数组、文本为空
function hydrateFromModel() {
  const nextFields = props.handler?.fields || [];
  fields.value = nextFields;
  for (const key of Object.keys(values)) {
    delete values[key];
  }
  for (const key of Object.keys(fieldRefs)) {
    delete fieldRefs[key];
  }
  let parsed = null;
  if (props.modelValue && props.modelValue.trim().startsWith('{')) {
    try {
      parsed = JSON.parse(props.modelValue);
    } catch {
      parsed = null;
    }
  }
  for (const field of nextFields) {
    const type = field.type || 'string';
    const raw = parsed && Object.prototype.hasOwnProperty.call(parsed, field.key) ? parsed[field.key] : undefined;
    if (type === 'boolean') {
      values[field.key] = raw === true;
    } else if (type === 'number') {
      if (props.templateMode) {
        values[field.key] = raw === undefined || raw === null ? '' : String(raw);
      } else {
        values[field.key] = typeof raw === 'number' ? raw : raw !== undefined && raw !== null && raw !== '' ? Number(raw) : null;
      }
    } else if (type === 'json') {
      values[field.key] = parseStructuredValue(raw, isStepsField(field));
    } else {
      values[field.key] = raw === undefined || raw === null ? '' : String(raw);
    }
  }
}

// 监听处理器切换与外部参数文本变化：处理器变化立即重新初始化；参数文本变化仅在不是本组件刚回传的值时重新解析
watch(
  () => [props.handler?.name, props.handler?.fields],
  () => {
    hydrateFromModel();
  },
  { immediate: true, deep: true },
);

watch(
  () => props.modelValue,
  (value) => {
    if (value !== lastEmitted) {
      hydrateFromModel();
    }
  },
);

// 提交前校验：检查必填字段（json 字段按空对象/空数组判断）并收集键值对/步骤子编辑器的行级错误；
// 返回首个错误提示文本，全部通过返回 null
function validate() {
  for (const field of fields.value) {
    const label = field.label || field.key;
    const type = field.type || 'string';
    const value = values[field.key];
    if (field.required) {
      let empty;
      if (type === 'json') {
        empty = isStepsField(field)
          ? !Array.isArray(value) || value.length === 0
          : !value || typeof value !== 'object' || Array.isArray(value) || Object.keys(value).length === 0;
      } else {
        empty = value === null || value === undefined || (typeof value === 'string' && !value.trim());
      }
      if (empty) {
        return `请填写${label}`;
      }
    }
    if (type === 'json') {
      const error = fieldRefs[field.key]?.validate?.();
      if (error) {
        return `${label}：${error}`;
      }
    }
  }
  return null;
}

defineExpose({ validate });
</script>

<style scoped>
.task-payload-fields {
  margin-top: 2px;
}
.task-field-item {
  margin-bottom: 12px;
}
.task-field-number {
  width: 100%;
}
.task-field-help {
  margin-top: 3px;
  font-size: 12px;
  line-height: 1.45;
  color: var(--lx-text-secondary);
}
@media (max-width: 768px) {
  .task-field-item {
    margin-bottom: 10px;
  }
}
</style>
