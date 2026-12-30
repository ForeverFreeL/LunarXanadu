<!--
  页面说明：动态任务参数表单组件（src/LunarXanadu.Frontend/src/components/TaskPayloadFields.vue）
  对应后端：/api/system/jobs/handlers 与 /api/monitor/tasks/handlers 返回的处理器 fields 元数据（TaskHandlerFieldDto）
  核心流程：根据选中处理器的字段定义动态渲染 string/textarea/number/boolean/select/json 输入控件，
           把字段值序列化为 JSON 字符串通过 v-model 回传给父页面（任务 Payload），并在提交前校验必填项与 JSON 字段合法性。
  使用位置：定时任务新增/编辑弹窗、后台任务新建弹窗。
-->
<template>
  <!-- 动态字段容器：两列响应式网格（移动端单列），保留 data-testid 便于自动化测试确认表单已按处理器元数据渲染 -->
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
          <!-- 数字字段：超时时间、重试次数等数值参数 -->
          <a-input-number
            v-else-if="field.type === 'number'"
            v-model:value="values[field.key]"
            class="task-field-number"
            :placeholder="field.placeholder || ''"
            :data-testid="`${testidPrefix}-field-${field.key}`"
            @change="emitValue"
          />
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
          <!-- JSON 字段：请求头、查询参数、SQL 参数、步骤数组等结构化配置，提交前校验 JSON 合法性 -->
          <a-textarea
            v-else
            v-model:value="values[field.key]"
            :rows="isWideField(field) ? 4 : 2"
            class="task-field-json"
            :placeholder="field.placeholder || ''"
            :data-testid="`${testidPrefix}-field-${field.key}`"
            @change="emitValue"
          />
          <!-- 字段帮助说明：展示该参数的业务含义与填写示例 -->
          <div v-if="field.help" class="task-field-help">{{ field.help }}</div>
        </a-form-item>
      </a-col>
    </a-row>
  </div>
</template>

<script setup>
// ===== 脚本逻辑分区 =====
// 1. 声明属性与事件：handler 为处理器元数据，modelValue 为 JSON 参数文本，testidPrefix 区分页面定位前缀；
// 2. 监听处理器与参数文本变化，把 JSON 参数回填到字段表单；
// 3. 字段修改时把表单值序列化为 JSON 字符串回传父页面；
// 4. 提供 validate 方法校验必填字段与 JSON 字段合法性，供父页面提交前调用。
import { reactive, ref, watch } from 'vue';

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
  // 自动化测试定位前缀：job 用于定时任务页，task 用于后台任务页
  testidPrefix: {
    type: String,
    default: 'job',
  },
});

const emit = defineEmits(['update:modelValue']);

// 当前处理器的字段定义列表，空数组时组件不渲染任何内容（由父页面回退到文本参数输入框）
const fields = ref([]);
// 字段表单值对象：键为字段 key，值按字段类型保存字符串、数字或布尔
const values = reactive({});
// 最近一次由本组件序列化回传的 JSON 文本，用于忽略父组件回写引发的重复解析
let lastEmitted = '';

// 判断字段是否独占整行：SQL 语句与多步骤编排的 steps 内容较长且需要更大编辑区，其余字段按两列并排展示以缩短弹窗高度
function isWideField(field) {
  return field.key === 'sql' || field.key === 'steps';
}

// 把字段值数组转换为 JSON 字符串：空的可选字段不写入结果对象，json 字段合法时解析为对象/数组写入，非法时保留原文交由 validate 拦截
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
      result[field.key] = Number(value);
      continue;
    }
    if (type === 'json') {
      const text = typeof value === 'string' ? value.trim() : '';
      if (!text) {
        continue;
      }
      try {
        result[field.key] = JSON.parse(text);
      } catch {
        // 保留原始文本，由 validate 提示用户修正为合法 JSON。
        result[field.key] = text;
      }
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

// 根据处理器字段定义与当前 modelValue 回填表单：默认布尔为 false、其余为空；合法 JSON 对象的字段值回填到对应控件
function hydrateFromModel() {
  const nextFields = props.handler?.fields || [];
  fields.value = nextFields;
  for (const key of Object.keys(values)) {
    delete values[key];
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
      values[field.key] = typeof raw === 'number' ? raw : raw !== undefined && raw !== null && raw !== '' ? Number(raw) : null;
    } else if (type === 'json') {
      values[field.key] = raw === undefined || raw === null ? '' : typeof raw === 'string' ? raw : JSON.stringify(raw, null, 2);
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

// 提交前校验：检查必填字段非空与 json 字段可解析为对象或数组，返回错误提示文本；全部通过返回 null
function validate() {
  for (const field of fields.value) {
    const label = field.label || field.key;
    const type = field.type || 'string';
    const value = values[field.key];
    if (field.required) {
      const empty =
        value === null ||
        value === undefined ||
        (typeof value === 'string' && !value.trim());
      if (empty) {
        return `请填写${label}`;
      }
    }
    if (type === 'json') {
      const text = typeof value === 'string' ? value.trim() : '';
      if (!text) {
        continue;
      }
      try {
        const parsed = JSON.parse(text);
        if (parsed === null || typeof parsed !== 'object') {
          return `${label}必须是 JSON 对象或数组`;
        }
      } catch {
        return `${label}必须是合法 JSON`;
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
.task-field-json {
  font-family: Consolas, Monaco, 'Courier New', monospace;
  font-size: 12px;
  line-height: 1.5;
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
