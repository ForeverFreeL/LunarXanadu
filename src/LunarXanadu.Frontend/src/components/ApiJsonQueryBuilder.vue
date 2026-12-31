<!--
  组件说明：APIJSON 可视化查询构造器（src/LunarXanadu.Frontend/src/components/ApiJsonQueryBuilder.vue）
  对应后端：GET /api/apijson/schema 返回的白名单元数据与 POST /api/apijson 查询接口。
  核心目标：普通用户通过选择数据表、查询方式、每页条数、页码、返回列、排序字段与排序方向、条件过滤行
           完成查询，无需手写或编辑任何 JSON；组件内部自动生成与 ApiJsonService 一致的请求 JSON。
  数据契约：对外暴露 validate() 返回首个校验错误、getValue() 返回可直接提交给 /api/apijson 的请求对象；
           底部只读预览区展示自动生成的请求结构，仅用于了解与排查，不提供编辑入口。
-->
<template>
  <!-- 根容器：透传测试标识，便于自动化测试确认构造器已替代原始 JSON 输入框 -->
  <div class="apijson-builder" data-testid="apijson-builder">
    <!-- 白名单加载状态：加载中展示 Spin，加载失败展示错误说明与重试按钮 -->
    <a-spin :spinning="loadingSchema">
      <a-alert
        v-if="schemaError"
        type="warning"
        show-icon
        class="builder-alert"
        :message="schemaError"
        data-testid="apijson-schema-error"
      >
        <template #action>
          <a-button size="small" data-testid="apijson-schema-retry" @click="loadSchema">重新加载</a-button>
        </template>
      </a-alert>
      <!-- 查询表单：基础查询设置 + 条件过滤 + 只读请求预览 -->
      <template v-if="currentTable">
        <a-row :gutter="[12, 0]">
          <a-col :xs="24" :sm="12">
            <div class="field-label">查询数据表</div>
            <a-select
              v-model:value="table"
              style="width: 100%"
              placeholder="请选择要查询的数据表"
              :options="tableOptions"
              data-testid="apijson-table"
              @change="handleTableChange"
            />
          </a-col>
          <a-col :xs="24" :sm="12">
            <div class="field-label">查询方式</div>
            <a-radio-group v-model:value="mode" button-style="solid" data-testid="apijson-mode">
              <a-radio-button value="list">列表查询（分页）</a-radio-button>
              <a-radio-button value="single">单条查询</a-radio-button>
            </a-radio-group>
          </a-col>
        </a-row>
        <!-- 列表查询分页设置：每页条数与页码仅在列表查询方式下显示 -->
        <a-row v-if="mode === 'list'" :gutter="[12, 0]">
          <a-col :xs="12" :sm="6">
            <div class="field-label">每页条数（1-100）</div>
            <a-input-number
              v-model:value="count"
              style="width: 100%"
              :min="1"
              :max="100"
              :precision="0"
              data-testid="apijson-count"
            />
          </a-col>
          <a-col :xs="12" :sm="6">
            <div class="field-label">页码（从 0 开始）</div>
            <a-input-number
              v-model:value="page"
              style="width: 100%"
              :min="0"
              :precision="0"
              data-testid="apijson-page"
            />
          </a-col>
          <a-col :xs="24" :sm="12">
            <div class="field-label">返回字段（可多选，留空表示全部字段）</div>
            <a-select
              v-model:value="columns"
              mode="multiple"
              allow-clear
              style="width: 100%"
              placeholder="留空表示返回全部允许字段"
              :options="columnOptions"
              :max-tag-count="4"
              data-testid="apijson-columns"
            />
          </a-col>
        </a-row>
        <!-- 单条查询不涉及分页，仅保留返回字段选择 -->
        <a-row v-else :gutter="[12, 0]">
          <a-col :span="24">
            <div class="field-label">返回字段（可多选，留空表示全部字段）</div>
            <a-select
              v-model:value="columns"
              mode="multiple"
              allow-clear
              style="width: 100%"
              placeholder="留空表示返回全部允许字段"
              :options="columnOptions"
              :max-tag-count="6"
              data-testid="apijson-columns"
            />
          </a-col>
        </a-row>
        <!-- 排序设置：选择排序字段与升序/降序 -->
        <a-row :gutter="[12, 0]">
          <a-col :xs="24" :sm="12">
            <div class="field-label">排序字段（留空按默认编号倒序）</div>
            <a-select
              v-model:value="orderColumn"
              allow-clear
              style="width: 100%"
              placeholder="不指定排序字段"
              :options="columnOptions"
              data-testid="apijson-order-column"
            />
          </a-col>
          <a-col :xs="24" :sm="12">
            <div class="field-label">排序方向</div>
            <a-select
              v-model:value="orderDirection"
              style="width: 100%"
              :options="orderDirectionOptions"
              data-testid="apijson-order-direction"
            />
          </a-col>
        </a-row>
        <!-- 条件过滤：逐行选择字段、运算符并填写值，可添加多行组合过滤 -->
        <div class="builder-section-head">
          <div class="field-label">过滤条件（多个条件需同时满足）</div>
          <a-button
            type="dashed"
            size="small"
            data-testid="apijson-condition-add"
            @click="addCondition"
          >
            添加过滤条件
          </a-button>
        </div>
        <div v-if="!conditions.length" class="builder-empty">暂未设置过滤条件，将查询全部数据</div>
        <div
          v-for="(condition, index) in conditions"
          :key="condition.uid"
          class="condition-row"
          :data-testid="`apijson-condition-row-${index}`"
        >
          <a-select
            v-model:value="condition.field"
            class="condition-field"
            placeholder="选择字段"
            :options="columnOptions"
            :data-testid="`apijson-condition-field-${index}`"
          />
          <a-select
            v-model:value="condition.op"
            class="condition-op"
            :options="operatorOptions"
            :data-testid="`apijson-condition-op-${index}`"
          />
          <a-input
            v-model:value="condition.value"
            class="condition-value"
            :disabled="condition.op === 'isNull'"
            :placeholder="condition.op === 'isNull' ? '无需填写（查询该字段为空的数据）' : '请输入条件值'"
            :data-testid="`apijson-condition-value-${index}`"
          />
          <a-button
            type="text"
            danger
            class="condition-remove"
            :data-testid="`apijson-condition-remove-${index}`"
            @click="removeCondition(index)"
          >
            删除
          </a-button>
        </div>
        <!-- 只读请求预览：展示自动生成的查询结构，方便了解与排查，无需用户编辑 -->
        <div class="field-label preview-label">自动生成的查询结构（只读预览，无需修改）</div>
        <pre class="json-preview" data-testid="apijson-preview">{{ previewJson }}</pre>
      </template>
      <div v-else-if="!schemaError" class="builder-empty">正在读取可查询的数据表，请稍候…</div>
    </a-spin>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：白名单元数据加载、查询条件交互、请求结构生成与提交前校验 =====
// 1. 声明事件：数据变化时通过 update:modelValue 通知父页面自动生成的请求对象；
// 2. 挂载时调用 getApiJsonSchema 加载白名单表与列，加载成功后按默认表初始化返回列与排序字段；
// 3. 切换数据表时重置返回列、排序与过滤条件，避免残留其他表的字段导致后端校验失败；
// 4. validate() 检查数据表、每页条数、页码与过滤条件完整性及重复条件；getValue() 返回最终请求对象。
import { computed, onMounted, ref, watch } from 'vue';
import { getApiJsonSchema } from '../api/operations';
import { isNumericText } from '../utils/structuredJson';

const emit = defineEmits(['update:modelValue']);

// 白名单元数据：数组元素为 { name, label, columns: [{ name, label }] }
const schemaTables = ref([]);
// 白名单加载中状态
const loadingSchema = ref(false);
// 白名单加载失败提示
const schemaError = ref('');

// 查询方式：list 列表分页查询（[] 包装节点），single 单条查询（顶层表对象）
const mode = ref('list');
// 当前选择的数据表名称（白名单表名）
const table = ref('');
// 列表查询每页条数（1-100）
const count = ref(5);
// 列表查询页码（从 0 开始）
const page = ref(0);
// 返回字段列表：为空时请求中不传 @column，由后端返回全部白名单列
const columns = ref([]);
// 排序字段：为空时不传 @order，由后端默认按 id 倒序
const orderColumn = ref('id');
// 排序方向：desc 降序 / asc 升序
const orderDirection = ref('desc');

// 过滤条件行唯一标识种子
let uidSeed = 0;
// 过滤条件行数组：每行含 uid、field（字段名）、op（运算键）、value（条件值文本）
const conditions = ref([]);

// 排序方向下拉选项
const orderDirectionOptions = [
  { value: 'desc', label: '降序（从大到小）' },
  { value: 'asc', label: '升序（从小到大）' },
];

// 过滤运算符下拉选项：与 ApiJsonService 支持的条件键后缀保持一致
const operatorOptions = [
  { value: 'eq', label: '等于' },
  { value: 'ne', label: '不等于' },
  { value: 'like', label: '包含' },
  { value: 'gt', label: '大于' },
  { value: 'gte', label: '大于等于' },
  { value: 'lt', label: '小于' },
  { value: 'lte', label: '小于等于' },
  { value: 'isNull', label: '为空' },
];

// 运算符到后端条件键后缀的映射：等于无后缀，其余对应 !、$、>、>=、<、<=
const operatorSuffix = {
  eq: '',
  ne: '!',
  like: '$',
  gt: '>',
  gte: '>=',
  lt: '<',
  lte: '<=',
};

// 当前选中的数据表元数据；未加载或表不存在时为 null
const currentTable = computed(() => schemaTables.value.find((item) => item.name === table.value) || null);

// 数据表下拉选项：label 使用中文表名并附带表名，便于识别
const tableOptions = computed(() =>
  schemaTables.value.map((item) => ({
    value: item.name,
    label: item.label && item.label !== item.name ? `${item.label}（${item.name}）` : item.name,
  })),
);

// 当前表的字段下拉选项：label 使用中文字段名并附带字段名
const columnOptions = computed(() => {
  const list = currentTable.value?.columns || [];
  return list.map((item) => ({
    value: item.name,
    label: item.label && item.label !== item.name ? `${item.label}（${item.name}）` : item.name,
  }));
});

// 为指定表生成默认返回字段：优先选择编号、名称/标题、状态等常用字段，不足时取前三个字段
function defaultColumnsFor(tableMeta) {
  if (!tableMeta) return [];
  const names = tableMeta.columns.map((item) => item.name);
  const preferred = ['id', 'title', 'name', 'label', 'status'].filter((name) => names.includes(name));
  const picked = preferred.slice(0, 3);
  return picked.length ? picked : names.slice(0, 3);
}

// 为指定表生成默认排序字段：优先编号字段，否则取第一个字段
function defaultOrderColumnFor(tableMeta) {
  if (!tableMeta) return '';
  const names = tableMeta.columns.map((item) => item.name);
  return names.includes('id') ? 'id' : names[0] || '';
}

// 重置当前表的返回字段、排序与过滤条件
function resetTableState(tableMeta) {
  columns.value = defaultColumnsFor(tableMeta);
  orderColumn.value = defaultOrderColumnFor(tableMeta);
  orderDirection.value = 'desc';
  conditions.value = [];
}

// 切换数据表：重新应用新表的默认字段与排序，并清空过滤条件
function handleTableChange(value) {
  const meta = schemaTables.value.find((item) => item.name === value) || null;
  resetTableState(meta);
}

// 加载白名单元数据：调用只读元数据接口，成功后默认选中第一张表并初始化字段与排序
async function loadSchema() {
  loadingSchema.value = true;
  schemaError.value = '';
  try {
    const data = await getApiJsonSchema();
    const tables = Array.isArray(data?.tables) ? data.tables : [];
    schemaTables.value = tables.filter((item) => item && typeof item.name === 'string');
    if (!schemaTables.value.length) {
      schemaError.value = '暂无可查询的数据表，请联系管理员检查查询白名单配置';
      table.value = '';
      return;
    }
    const existing = schemaTables.value.find((item) => item.name === table.value);
    const next = existing || schemaTables.value.find((item) => item.name === 'sys_notice') || schemaTables.value[0];
    table.value = next.name;
    resetTableState(next);
  } catch {
    // 错误提示由接口拦截器统一展示，这里保留空态并展示可重试的提示
    schemaTables.value = [];
    schemaError.value = '可查询数据表信息加载失败，请检查网络或稍后重试';
  } finally {
    loadingSchema.value = false;
  }
}

// 添加一个空白过滤条件行
function addCondition() {
  conditions.value.push({ uid: (uidSeed += 1), field: undefined, op: 'eq', value: '' });
}

// 删除指定过滤条件行
function removeCondition(index) {
  conditions.value.splice(index, 1);
}

// 把过滤条件行转换为后端表查询对象中的条件键值；重复字段与运算符返回错误
function buildConditions() {
  const result = {};
  const seen = new Set();
  for (let index = 0; index < conditions.value.length; index += 1) {
    const condition = conditions.value[index];
    if (!condition.field) {
      return { error: `第 ${index + 1} 个过滤条件请选择字段`, result: null };
    }
    const suffix = condition.op === 'isNull' ? 'null' : operatorSuffix[condition.op] ?? '';
    const key = suffix === 'null' ? condition.field : `${condition.field}${suffix}`;
    if (seen.has(key)) {
      return { error: `第 ${index + 1} 个过滤条件与前面条件重复，请调整字段或运算符`, result: null };
    }
    seen.add(key);
    if (condition.op === 'isNull') {
      result[condition.field] = null;
      continue;
    }
    const valueText = condition.value === null || condition.value === undefined ? '' : String(condition.value).trim();
    if (!valueText) {
      return { error: `第 ${index + 1} 个过滤条件请填写条件值`, result: null };
    }
    // 条件值自动按类型转换：纯数字文本转为数字，其余保持文本，与后端标量条件值约定兼容。
    result[key] = isNumericText(valueText) ? Number(valueText) : valueText;
  }
  return { error: null, result };
}

// 校验并组装最终请求对象：返回 { payload, error }，error 非空表示当前表单尚不能提交
function buildPayload() {
  if (loadingSchema.value) {
    return { payload: null, error: '正在加载可查询数据表，请稍候重试' };
  }
  const meta = currentTable.value;
  if (!meta) {
    return { payload: null, error: '请选择要查询的数据表' };
  }
  if (mode.value === 'list') {
    const countValue = Number(count.value);
    if (!Number.isInteger(countValue) || countValue < 1 || countValue > 100) {
      return { payload: null, error: '每页条数必须是 1 到 100 之间的整数' };
    }
    const pageValue = Number(page.value);
    if (!Number.isInteger(pageValue) || pageValue < 0) {
      return { payload: null, error: '页码必须是不小于 0 的整数' };
    }
  }
  // 返回字段为空时省略 @column 表示查询全部字段；有选中时按顺序拼接
  const options = {};
  if (columns.value.length) {
    options['@column'] = columns.value.join(',');
  }
  if (orderColumn.value) {
    options['@order'] = `${orderColumn.value}${orderDirection.value === 'asc' ? '+' : '-'}`;
  }
  const conditionResult = buildConditions();
  if (conditionResult.error) {
    return { payload: null, error: conditionResult.error };
  }
  Object.assign(options, conditionResult.result);
  let payload;
  if (mode.value === 'list') {
    payload = {
      '[]': {
        count: Number(count.value),
        page: Number(page.value),
        [meta.name]: options,
      },
    };
  } else {
    payload = { [meta.name]: options };
  }
  return { payload, error: null };
}

// 只读预览文本：根据当前表单实时生成格式化 JSON；校验失败时展示错误提示而不展示残缺请求
const previewJson = computed(() => {
  const { payload, error } = buildPayload();
  return error ? `当前表单尚未完善：${error}` : JSON.stringify(payload, null, 2);
});

// 向父页面同步自动生成的请求对象（仅在表单可提交时同步非空对象）
watch(
  () => [
    mode.value,
    table.value,
    count.value,
    page.value,
    columns.value,
    orderColumn.value,
    orderDirection.value,
    conditions.value,
  ],
  () => {
    const { payload } = buildPayload();
    if (payload) emit('update:modelValue', payload);
  },
  { deep: true },
);

// 提交前校验：返回首个错误提示文本，通过时返回 null
function validate() {
  return buildPayload().error;
}

// 获取当前请求对象：供父页面直接提交给 /api/apijson
function getValue() {
  return buildPayload().payload;
}

// 组件挂载时立即加载白名单元数据
onMounted(loadSchema);

defineExpose({ validate, getValue, reload: loadSchema });
</script>

<style scoped>
/* 构造器容器：与工具面板宽度一致 */
.apijson-builder {
  width: 100%;
}
/* 顶部间距元素 */
.builder-alert {
  margin-bottom: 12px;
}
/* 分区标题与添加按钮：左右分布 */
.builder-section-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  margin: 12px 0 6px;
}
/* 表单字段标签：与工具页原标签风格一致 */
.field-label {
  margin: 10px 0 6px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
/* 条件行：字段、运算符、条件值与删除按钮横向排布，窄屏自动换行 */
.condition-row {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
  margin-bottom: 8px;
}
/* 条件字段下拉：占约三成宽度 */
.condition-field {
  flex: 1 1 180px;
  min-width: 150px;
}
/* 条件运算符下拉：固定宽度 */
.condition-op {
  flex: 0 0 120px;
  width: 120px;
}
/* 条件值输入：占据剩余空间 */
.condition-value {
  flex: 1 1 160px;
  min-width: 140px;
}
/* 删除按钮：固定宽度 */
.condition-remove {
  flex: 0 0 auto;
  padding: 0 4px;
}
/* 空状态提示文字 */
.builder-empty {
  padding: 4px 0 8px;
  font-size: 12px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}
/* 只读请求预览区：等宽字体、可滚动，限制高度避免撑长页面 */
.json-preview {
  margin: 0;
  max-height: 220px;
  overflow: auto;
  padding: 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
  white-space: pre-wrap;
  word-break: break-all;
  font-size: 12px;
  line-height: 1.6;
}
/* 预览标题上方留白 */
.preview-label {
  margin-top: 12px;
}
</style>
