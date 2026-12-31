<!--
  后台任务队列管理页（monitor/task/index.vue）
  业务定位：查看和管理持久化后台任务，支持按任务类型/参数/创建人关键字与任务状态分页筛选，
  新建指定处理器类型的后台任务，对失败/已取消任务重新入队重试，对仍在排队中的任务执行取消。
  交互流程：挂载时先加载可用任务处理器再加载列表，并启动每 3 秒一次的静默轮询（不闪 loading）跟踪任务状态；
  页面卸载时清理轮询定时器；重试与取消按钮按权限码及任务状态动态显示。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：左侧关键字/状态筛选；新建任务按钮位于表格工具栏左侧并按权限显示 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="任务类型 / 参数 / 创建人"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.status"
            placeholder="任务状态"
            allow-clear
            style="width: 140px"
            :options="statusOptions"
          />
          <a-button type="primary" @click="handleSearch">
            <template #icon><SearchOutlined /></template>
            查询
          </a-button>
          <a-button @click="handleReset">
            <template #icon><ReloadOutlined /></template>
            重置
          </a-button>
        </div>
      </div>

      <!-- 任务列表表格：展示状态标签、结果/错误、重试次数，并按状态与权限提供重试/取消操作 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1350 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('monitor:task:create')" type="primary" data-testid="task-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新建任务
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'taskType'">
            {{ handlerLabel(record.taskType) }}
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="statusColor(record.status)">{{ statusLabel(record.status) }}</a-tag>
          </template>
          <template v-else-if="column.key === 'detail'">
            <span :class="{ 'task-error': record.status === 3 }">{{ record.error || record.result || '-' }}</span>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'finishedAt'">{{ formatTime(record.finishedAt) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button
                v-if="can('monitor:task:retry') && (record.status === 3 || record.status === 4)"
                type="link"
                size="small"
                @click="handleRetry(record)"
              >
                重试
              </a-button>
              <a-button
                v-if="can('monitor:task:cancel') && (record.status === 0 || record.status === 1)"
                type="link"
                size="small"
                danger
                @click="handleCancel(record)"
              >
                取消
              </a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 新建后台任务弹窗：选择处理器类型并可选填文本参数，提交后加入任务队列异步执行 -->
    <a-modal
      v-model:open="modal.open"
      title="新建后台任务"
      :confirm-loading="modal.saving"
      :width="1160"
      centered
      :body-style="{ maxHeight: 'calc(100vh - 240px)', overflowY: 'auto' }"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-form-item label="任务类型" name="taskType">
          <a-select
            v-model:value="form.taskType"
            show-search
            option-filter-prop="label"
            :options="handlerOptions"
            data-testid="task-type"
            @change="handleHandlerChange"
          />
          <!-- 展示当前处理器的分类与风险等级，高风险处理器需要高级任务权限 -->
          <div v-if="currentHandler" class="handler-meta">
            <a-tag color="blue">{{ currentHandler.category || '基础' }}</a-tag>
            <a-tag v-if="currentHandler.isCustom" color="purple">自定义</a-tag>
            <a-tag v-if="currentHandler.riskLevel === 'high'" color="red">高风险</a-tag>
            <a-tag v-else-if="currentHandler.riskLevel === 'medium'" color="orange">中风险</a-tag>
            <a-tag v-else color="default">低风险</a-tag>
            <span v-if="currentHandler.riskLevel === 'high'" class="handler-risk-tip">需要高级任务权限（system:job:advanced）</span>
          </div>
        </a-form-item>
        <!-- 配置化处理器按字段元数据动态渲染两列参数表单，旧处理器仍使用文本参数输入框 -->
        <template v-if="hasHandlerFields">
          <div class="task-payload-header">
            <span class="task-payload-title">执行参数</span>
            <span class="task-payload-hint">根据所选处理器的字段定义自动生成，填写后直接映射到执行器</span>
          </div>
          <task-payload-fields
            ref="payloadFieldsRef"
            v-model="form.payload"
            :handler="currentHandler"
            :handlers="handlers"
            testid-prefix="task"
          />
        </template>
        <a-form-item v-else label="任务参数" name="payload">
          <a-textarea v-model:value="form.payload" :rows="4" :maxlength="8000" placeholder="传递给处理器的文本参数（选填）" data-testid="task-payload" />
        </a-form-item>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
import { computed, onMounted, onUnmounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import TaskPayloadFields from '../../../components/TaskPayloadFields.vue';
import {
  cancelBackgroundTask,
  createBackgroundTask,
  getBackgroundTask,
  getBackgroundTasks,
  getTaskHandlers,
  retryBackgroundTask,
} from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

// 用户 store：用于校验新建、重试、取消后台任务所需的权限码。
const userStore = useUserStore();
// 权限判断辅助函数：检查当前用户是否拥有指定权限。
const can = (code) => userStore.hasPermission(code);

// 任务列表非静默请求的加载标记，控制表格 loading；后台轮询使用静默模式不会触发。
const loading = ref(false);
// 当前页后台任务列表，包含任务类型、状态、参数、结果/错误、重试次数与时间字段。
const rows = ref([]);
// 后端注册的可用任务处理器列表，每项含 name 与 description。
const handlers = ref([]);
// 任务筛选条件：keyword 匹配任务类型/参数/创建人，status 为任务状态枚举。
const query = reactive({ keyword: '', status: undefined });
// 任务列表分页配置：维护当前页、每页条数、总数，支持切换每页条数与快速跳页。
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 任务状态筛选选项：0 排队中、1 执行中、2 成功、3 失败、4 已取消。
// 选项由公共字典 task_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('task_status', [
  { value: 0, label: '排队中' },
  { value: 1, label: '执行中' },
  { value: 2, label: '成功' },
  { value: 3, label: '失败' },
  { value: 4, label: '已取消' },
], { valueType: 'number' });
// 将任务状态枚举转换为中文标签，未知状态回退为“未知”。
const statusLabel = (status) => statusOptions.find((item) => item.value === Number(status))?.label || ({ 0: '排队中', 1: '执行中', 2: '成功', 3: '失败', 4: '已取消' }[status] || '未知');
// 将任务状态枚举映射为 Ant Design Tag 颜色：排队蓝、执行橙、成功绿、失败红、取消灰。
const statusColor = (status) => ({ 0: 'blue', 1: 'orange', 2: 'green', 3: 'red', 4: 'default' }[status] || 'default');
// 新建任务弹窗的任务类型下拉选项：展示处理器名称与描述。
const handlerOptions = computed(() =>
  handlers.value.map((item) => ({ value: item.name, label: `${item.name} - ${item.description}` })),
);
// 处理器名称到描述的映射表，供列表中的任务类型列快速查询并展示中文说明。
const handlerMap = computed(() => Object.fromEntries(handlers.value.map((item) => [item.name, item.description])));
// 将任务类型名称格式化为“名称（描述）”；处理器列表未加载到该类型时原样返回名称。
const handlerLabel = (name) => {
  const desc = handlerMap.value[name];
  return desc ? `${name}（${desc}）` : name;
};
// 当前选中处理器的完整元数据（分类、风险等级、参数示例与动态字段定义）。
const currentHandler = computed(() => handlers.value.find((item) => item.name === form.taskType) || null);
// 当前处理器是否配置了动态字段：有字段时渲染配置化表单，否则回退为文本参数输入框。
const hasHandlerFields = computed(() => (currentHandler.value?.fields || []).length > 0);
// 动态参数表单组件引用：提交前调用其 validate 校验必填字段与 JSON 格式。
const payloadFieldsRef = ref();

// 后台任务表格列定义：ID、任务类型、状态、参数、结果/错误、重试次数、创建人、时间与操作列。
const columns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '任务类型', dataIndex: 'taskType', key: 'taskType', width: 230, ellipsis: true },
  { title: '状态', dataIndex: 'status', key: 'status', width: 90 },
  { title: '参数', dataIndex: 'payload', key: 'payload', width: 180, ellipsis: true },
  { title: '结果/错误', dataIndex: 'detail', key: 'detail', width: 260, ellipsis: true },
  { title: '重试次数', dataIndex: 'retryCount', key: 'retryCount', width: 90 },
  { title: '创建人', dataIndex: 'createBy', key: 'createBy', width: 100 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '结束时间', dataIndex: 'finishedAt', key: 'finishedAt', width: 165 },
  { title: '操作', key: 'actions', width: 110, fixed: 'right' },
];

// 任务状态轮询定时器句柄，onUnmounted 时清理。
let timer = null;

// 加载后端已注册的任务处理器列表并作为下拉选项；若当前表单选中的 taskType 不在新列表中，
// 自动切换到第一个可用处理器，避免提交无效任务类型；请求失败清空处理器列表。
async function loadHandlers() {
  try {
    handlers.value = (await getTaskHandlers()) || [];
    if (!handlers.value.some((item) => item.name === form.taskType) && handlers.value.length) {
      form.taskType = handlers.value[0].name;
      applyHandlerExample(form.taskType);
    }
  } catch {
    handlers.value = [];
  }
}

// 按处理器元数据预填参数示例：声明了字段的处理器使用其 payloadExample，旧文本处理器清空参数。
function applyHandlerExample(handlerName) {
  const meta = handlers.value.find((item) => item.name === handlerName);
  form.payload = meta?.fields?.length ? meta.payloadExample || '{}' : '';
}

// 处理器下拉切换时重置参数为该处理器的字段示例，避免不同处理器 JSON 结构互相串用。
function handleHandlerChange(value) {
  applyHandlerExample(value);
}

// 加载后台任务列表：silent 为 true 时供 3 秒轮询静默调用，不显示 loading 遮罩也不抢占用户操作。
async function loadData(silent = false) {
  if (!silent) {
    loading.value = true;
  }
  try {
    const data = await getBackgroundTasks({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      status: query.status ?? undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    // 仅非静默请求负责关闭 loading，避免轮询结束时误关主动查询的加载态。
    if (!silent) {
      loading.value = false;
    }
  }
}

// 表格分页变化时同步页码/每页条数并重新加载任务列表。
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 任务筛选查询：回到第一页后按关键字与状态加载。
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置任务筛选条件并回到第一页重新加载。
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 新建任务弹窗状态：open 控制显隐，saving 控制确定按钮加载并防重复提交。
const modal = reactive({ open: false, saving: false });
// 表单实例引用，用于提交时触发表单校验。
const formRef = ref();
// 新建任务表单：taskType 为处理器名称（默认 noop），payload 为传给处理器的文本参数。
const form = reactive({ taskType: 'noop', payload: '' });
// 表单校验规则：任务类型必选。
const rules = {
  taskType: [{ required: true, message: '请选择任务类型', trigger: 'change' }],
};

// 打开新建任务弹窗：清空上次参数；若当前默认处理器不可用则自动选中首个可用处理器。
function openCreate() {
  form.payload = '';
  if (handlers.value.length && !handlers.value.some((item) => item.name === form.taskType)) {
    form.taskType = handlers.value[0].name;
  }
  // 打开弹窗时按当前处理器元数据预填参数示例，配置化处理器立即可见字段表单。
  applyHandlerExample(form.taskType);
  modal.open = true;
}

// 提交新建后台任务：表单校验通过后调用创建接口（空参数不传），成功提示“已加入队列”并刷新列表。
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    // 校验失败由表单展示错误，不继续提交。
    return;
  }
  // 动态参数表单校验必填项与 JSON 字段合法性，校验失败提示并阻止提交。
  if (hasHandlerFields.value) {
    const error = payloadFieldsRef.value?.validate?.();
    if (error) {
      message.warning(error);
      return;
    }
  }
  modal.saving = true;
  try {
    await createBackgroundTask({
      taskType: form.taskType,
      payload: form.payload.trim() || undefined,
    });
    message.success('已加入队列');
    modal.open = false;
    await loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    modal.saving = false;
  }
}

// 重试失败或已取消的任务：调用重试接口将任务重新入队，然后刷新列表查看最新状态。
async function handleRetry(record) {
  try {
    await retryBackgroundTask(record.id);
    message.success('已重新入队');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 取消仍在排队中的任务：调用取消接口标记任务已取消并刷新列表。
async function handleCancel(record) {
  try {
    await cancelBackgroundTask(record.id);
    message.success('已取消');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

onMounted(async () => {
  // 先获取处理器列表用于任务类型映射与新建下拉，再加载首屏任务数据。
  await loadHandlers();
  await loadData();
  // 每 3 秒静默轮询一次，及时反映排队/执行中任务的最终状态；轮询期间不显示 loading。
  timer = setInterval(() => {
    loadData(true);
  }, 3000);
});

onUnmounted(() => {
  // 离开页面时清理轮询定时器，防止组件卸载后仍持续发请求。
  if (timer) {
    clearInterval(timer);
  }
});
</script>

<style scoped>
.task-error {
  color: #ff4d4f;
}
.handler-meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  margin-top: 6px;
}
.handler-risk-tip {
  font-size: 12px;
  color: var(--lx-text-secondary);
}
.task-payload-header {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 8px;
  margin: 2px 0 10px;
  padding-top: 12px;
  border-top: 1px solid var(--lx-border-secondary, rgba(128, 128, 128, 0.18));
}
.task-payload-title {
  font-size: 14px;
  font-weight: 600;
  color: var(--lx-text);
}
.task-payload-hint {
  font-size: 12px;
  color: var(--lx-text-secondary);
}
</style>
