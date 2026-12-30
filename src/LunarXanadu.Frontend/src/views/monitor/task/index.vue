<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/monitor/task/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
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
        <div>
          <a-button v-if="can('monitor:task:create')" type="primary" data-testid="task-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新建任务
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1350 }"
        @change="handleTableChange"
      >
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
                v-if="can('monitor:task:cancel') && record.status === 0"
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
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      title="新建后台任务"
      :confirm-loading="modal.saving"
      :width="560"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-form-item label="任务类型" name="taskType">
          <a-select v-model:value="form.taskType" :options="handlerOptions" data-testid="task-type" />
        </a-form-item>
        <a-form-item label="任务参数" name="payload">
          <a-textarea v-model:value="form.payload" :rows="4" :maxlength="2000" placeholder="传递给处理器的文本参数（选填）" data-testid="task-payload" />
        </a-form-item>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, onUnmounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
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

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：handlers
const handlers = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', status: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
const statusOptions = [
  { value: 0, label: '排队中' },
  { value: 1, label: '执行中' },
  { value: 2, label: '成功' },
  { value: 3, label: '失败' },
  { value: 4, label: '已取消' },
];
// 方法说明：statusLabel —— 状态标签
const statusLabel = (status) => ({ 0: '排队中', 1: '执行中', 2: '成功', 3: '失败', 4: '已取消' }[status] || '未知');
// 方法说明：statusColor —— 状态颜色
const statusColor = (status) => ({ 0: 'blue', 1: 'orange', 2: 'green', 3: 'red', 4: 'default' }[status] || 'default');
// 响应式状态/监听：handlerOptions（处理器选项列表）
const handlerOptions = computed(() =>
  handlers.value.map((item) => ({ value: item.name, label: `${item.name} - ${item.description}` })),
);
// 响应式状态/监听：handlerMap（处理器映射）
const handlerMap = computed(() => Object.fromEntries(handlers.value.map((item) => [item.name, item.description])));
// 方法说明：handlerLabel —— 处理器标签
const handlerLabel = (name) => {
  const desc = handlerMap.value[name];
  return desc ? `${name}（${desc}）` : name;
};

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

let timer = null;

// 方法说明：loadHandlers —— 加载 Handlers
async function loadHandlers() {
  try {
    handlers.value = (await getTaskHandlers()) || [];
    if (!handlers.value.some((item) => item.name === form.taskType) && handlers.value.length) {
      form.taskType = handlers.value[0].name;
    }
  } catch {
    handlers.value = [];
  }
}

// 方法说明：loadData —— 加载数据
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
    if (!silent) {
      loading.value = false;
    }
  }
}

// 方法说明：handleTableChange —— 处理表修改
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 方法说明：handleSearch —— 处理搜索
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 方法说明：handleReset —— 处理重置
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 响应式状态/监听：form（表单数据）
const form = reactive({ taskType: 'noop', payload: '' });
const rules = {
  taskType: [{ required: true, message: '请选择任务类型', trigger: 'change' }],
};

// 方法说明：openCreate —— 打开创建
function openCreate() {
  form.payload = '';
  if (handlers.value.length && !handlers.value.some((item) => item.name === form.taskType)) {
    form.taskType = handlers.value[0].name;
  }
  modal.open = true;
}

// 方法说明：handleSave —— 处理保存
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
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

// 方法说明：handleRetry —— 处理重试
async function handleRetry(record) {
  try {
    await retryBackgroundTask(record.id);
    message.success('已重新入队');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 方法说明：handleCancel —— 处理取消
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
  await loadHandlers();
  await loadData();
  timer = setInterval(() => {
    loadData(true);
  }, 3000);
});

onUnmounted(() => {
  if (timer) {
    clearInterval(timer);
  }
});
</script>

<style scoped>
.task-error {
  color: #ff4d4f;
}
</style>
