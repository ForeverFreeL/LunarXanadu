<!--
  页面说明：系统管理 - 定时任务管理页（src/LunarXanadu.Frontend/src/views/system/job/index.vue）
  对应后端：Operations API 的 /system/jobs 系列接口（列表、处理器列表、Cron 预览、创建、更新、删除、立即执行、暂停、恢复、执行日志）
  核心流程：按名称/Cron/处理器关键字与状态分页查看任务；新增/编辑弹窗维护名称、Cron、处理器、参数与状态，
           并可调用后端预览 Cron 最近执行时间；支持立即执行、暂停/恢复、删除及分页查看任务执行日志（成功/失败与错误详情）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按任务名称/Cron/处理器关键字与任务状态筛选；新增任务按钮位于表格工具栏左侧并受 system:job:create 权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="任务名称 / Cron / 处理器"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.status"
            placeholder="任务状态"
            allow-clear
            style="width: 130px"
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

      <!-- 定时任务分页表格：展示名称、Cron、处理器（名称+说明）、状态、下次/上次执行、执行次数及操作列 -->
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
          <a-button v-if="can('system:job:create')" type="primary" data-testid="job-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增任务
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">
              {{ record.status === 1 ? '启用' : '暂停' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'handler'">
            {{ handlerLabel(record.handler) }}
          </template>
          <template v-else-if="column.key === 'nextRunTime'">
            {{ formatTime(record.nextRunTime) }}
          </template>
          <template v-else-if="column.key === 'lastRunTime'">
            {{ formatTime(record.lastRunTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:job:update')" type="link" size="small" @click="openEdit(record)">
                编辑
              </a-button>
              <a-button v-if="can('system:job:run')" type="link" size="small" @click="handleRun(record)">
                立即执行
              </a-button>
              <a-button v-if="can('system:job:update') && record.status === 1" type="link" size="small" @click="handlePause(record)">
                暂停
              </a-button>
              <a-button v-if="can('system:job:update') && record.status !== 1" type="link" size="small" @click="handleResume(record)">
                恢复
              </a-button>
              <a-button type="link" size="small" @click="openLogs(record)">日志</a-button>
              <a-button v-if="can('system:job:delete')" type="link" size="small" danger @click="handleDelete(record)">
                删除
              </a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 新增/编辑任务弹窗：维护任务名称、处理器、Cron 表达式（可预览下次执行时间）、状态、备注与任务参数 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增定时任务' : '编辑定时任务'"
      :confirm-loading="modal.saving"
      :width="620"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="任务名称" name="name">
              <a-input v-model:value="form.name" :maxlength="64" placeholder="例如 清理过期会话" data-testid="job-name" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="任务处理器" name="handler">
              <a-select v-model:value="form.handler" :options="handlerOptions" data-testid="job-handler" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="Cron 表达式（分 时 日 月 周）" name="cron">
              <div class="cron-row">
                <a-input
                  v-model:value="form.cron"
                  placeholder="例如 0 2 * * *"
                  data-testid="job-cron"
                />
                <a-button @click="handlePreviewCron">预览</a-button>
              </div>
              <div v-if="cronPreview.length" class="cron-preview">
                下次执行：{{ cronPreview.join('、') }}
              </div>
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="备注" name="remark">
              <a-input v-model:value="form.remark" :maxlength="256" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="任务参数" name="payload">
              <a-textarea v-model:value="form.payload" :rows="3" :maxlength="1000" placeholder="传递给处理器的文本参数（选填）" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 任务执行日志弹窗：分页展示该任务每次执行的状态、开始时间、耗时、处理器与结果/错误信息 -->
    <a-modal v-model:open="logModal.open" :title="`任务日志 - ${logModal.jobName}`" :width="960" :footer="null" destroy-on-close>
      <app-data-table @refresh="loadLogs"
        row-key="id"
        :columns="logColumns"
        :data-source="logModal.items"
        :loading="logModal.loading"
        :pagination="logPagination"
        :scroll="{ x: 900 }"
        size="small"
        @change="handleLogTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'startTime'">{{ formatTime(record.startTime) }}</template>
          <template v-else-if="column.key === 'detail'">
            <span :class="{ 'log-error': record.status !== 1 }">{{ record.error || record.result || '-' }}</span>
          </template>
        </template>
      </app-data-table>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：定时任务调度配置、Cron 预览与执行日志查询 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createJob,
  deleteJob,
  getJobHandlers,
  getJobLogs,
  getJobs,
  pauseJob,
  previewJobCron,
  resumeJob,
  runJob,
  updateJob,
} from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 任务列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页定时任务列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 后端可用的任务处理器列表（name 与 description），用于处理器下拉选项与表格展示说明
const handlers = ref([]);
// 列表筛选条件：keyword 模糊匹配任务名称/Cron/处理器，status 为启用状态（undefined 表示不限）
const query = reactive({ keyword: '', status: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 任务状态选项：1=启用（正常调度）、0=暂停
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '暂停' },
];
// 处理器下拉选项：将后端处理器列表转换为 { value: name, label: name - description }
const handlerOptions = computed(() =>
  handlers.value.map((item) => ({ value: item.name, label: `${item.name} - ${item.description}` })),
);
// 处理器名称到说明文字的映射表，供表格列把 handler 渲染为“名称（说明）”
const handlerMap = computed(() => Object.fromEntries(handlers.value.map((item) => [item.name, item.description])));
// 格式化处理器展示文本：能找到说明时拼接为“名称（说明）”，否则原样返回名称
const handlerLabel = (name) => {
  const desc = handlerMap.value[name];
  return desc ? `${name}（${desc}）` : name;
};

// 表格列定义：任务名称、Cron、处理器、状态、下次执行、上次执行、执行次数与固定右侧操作列
const columns = [
  { title: '任务名称', dataIndex: 'name', key: 'name', width: 180, ellipsis: true },
  { title: 'Cron', dataIndex: 'cron', key: 'cron', width: 150 },
  { title: '处理器', dataIndex: 'handler', key: 'handler', width: 230, ellipsis: true },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '下次执行', dataIndex: 'nextRunTime', key: 'nextRunTime', width: 165 },
  { title: '上次执行', dataIndex: 'lastRunTime', key: 'lastRunTime', width: 165 },
  { title: '执行次数', dataIndex: 'runCount', key: 'runCount', width: 90 },
  { title: '操作', key: 'actions', width: 300, fixed: 'right' },
];

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 任务表单实例引用，提交前用于 validate 校验
const formRef = ref();
// Cron 表达式预览结果：调用后端预览接口返回的最近若干次执行时间（已格式化为可读时间）
const cronPreview = ref([]);
// 生成默认任务表单：默认处理器 noop、状态启用，供新增与复位使用
const emptyForm = () => ({ name: '', cron: '', handler: 'noop', payload: '', status: 1, remark: '' });
// 定时任务新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 表单校验规则：任务名称、Cron 表达式与任务处理器均必填
const rules = {
  name: [{ required: true, message: '请输入任务名称', trigger: 'blur' }],
  cron: [{ required: true, message: '请输入 Cron 表达式', trigger: 'blur' }],
  handler: [{ required: true, message: '请选择任务处理器', trigger: 'change' }],
};

// 加载可选任务处理器；若当前表单处理器不在列表中则回退为第一个可用处理器，失败时清空列表
async function loadHandlers() {
  try {
    handlers.value = (await getJobHandlers()) || [];
    // 当前默认处理器 noop 不在后端列表中时，自动切换为第一个可用处理器
    if (!handlers.value.some((item) => item.name === form.handler) && handlers.value.length) {
      form.handler = handlers.value[0].name;
    }
  } catch {
    handlers.value = [];
  }
}

// 分页加载定时任务：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getJobs({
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
    loading.value = false;
  }
}

// 表格分页变化时同步页码与每页条数并重新加载
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按当前条件重新加载任务列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字和状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 打开新增任务弹窗：重置表单与 Cron 预览，若默认处理器不可用则选择第一个可用处理器
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  cronPreview.value = [];
  Object.assign(form, emptyForm());
  // 默认处理器 noop 不存在时自动选择第一个可用处理器，避免下拉显示空值
  if (handlers.value.length && !handlers.value.some((item) => item.name === 'noop')) {
    form.handler = handlers.value[0].name;
  }
  modal.open = true;
}

// 打开编辑任务弹窗：清空上次 Cron 预览并把任务行数据回填到表单
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  cronPreview.value = [];
  Object.assign(form, {
    name: record.name,
    cron: record.cron,
    handler: record.handler,
    payload: record.payload || '',
    status: record.status,
    remark: record.remark || '',
  });
  modal.open = true;
}

// 预览 Cron 表达式：校验非空后请求后端计算最近执行时间，格式化后展示在弹窗内
async function handlePreviewCron() {
  // Cron 为空时先提示，不发起预览请求
  if (!form.cron.trim()) {
    message.warning('请先输入 Cron 表达式');
    return;
  }
  try {
    // 调用后端解析 Cron 并返回下次执行时间列表，这里统一格式化为可读日期展示
    const data = await previewJobCron({ cron: form.cron.trim() });
    cronPreview.value = (data.nextRuns || []).map((item) => formatTime(item));
  } catch {
    cronPreview.value = [];
  }
}

// 保存定时任务：校验通过后按创建/编辑模式提交，成功后关闭弹窗并刷新列表
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  modal.saving = true;
  // 组装提交数据：名称/Cron 去首尾空白，payload 与备注为空传 undefined
  const payload = {
    name: form.name.trim(),
    cron: form.cron.trim(),
    handler: form.handler,
    payload: form.payload.trim() || undefined,
    status: form.status,
    remark: form.remark.trim() || undefined,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
    if (modal.mode === 'create') {
      await createJob(payload);
      message.success('新增成功');
    } else {
      await updateJob(modal.editingId, payload);
      message.success('修改成功');
    }
    modal.open = false;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    modal.saving = false;
  }
}

// 立即执行一次任务：调用运行接口后提示并刷新列表，以更新执行次数与执行时间
async function handleRun(record) {
  try {
    await runJob(record.id);
    message.success('执行成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 暂停任务调度：调用暂停接口后提示并刷新列表状态
async function handlePause(record) {
  try {
    await pauseJob(record.id);
    message.success('已暂停');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 恢复已暂停任务的调度：调用恢复接口后提示并刷新列表状态
async function handleResume(record) {
  try {
    await resumeJob(record.id);
    message.success('已恢复');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 删除定时任务：二次确认后调用删除接口并刷新任务列表
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除任务「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteJob(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 任务日志弹窗状态：open 显隐、loading 加载中、items 日志列表、jobId/jobName 记录查看目标
const logModal = reactive({ open: false, loading: false, items: [], jobId: null, jobName: '' });
// 日志弹窗分页配置：固定每页条数不支持切换，total 为接口返回的总日志数
const logPagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: false,
  showTotal: (total) => `共 ${total} 条`,
});
// 任务日志列定义：状态、开始时间、耗时(ms)、处理器与结果/错误详情
const logColumns = [
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '开始时间', dataIndex: 'startTime', key: 'startTime', width: 170 },
  { title: '耗时(ms)', dataIndex: 'durationMs', key: 'durationMs', width: 100 },
  { title: '处理器', dataIndex: 'handler', key: 'handler', width: 180 },
  { title: '结果/错误', dataIndex: 'detail', key: 'detail', ellipsis: true },
];

// 按任务 ID 与日志分页参数加载任务执行日志，异常由拦截器提示
async function loadLogs() {
  logModal.loading = true;
  try {
    const data = await getJobLogs({
      pageIndex: logPagination.current,
      pageSize: logPagination.pageSize,
      jobId: logModal.jobId,
    });
    logModal.items = data.items || [];
    logPagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    logModal.loading = false;
  }
}

// 打开指定任务的日志弹窗：记录任务 ID/名称，重置到第一页并加载日志
function openLogs(record) {
  logModal.jobId = record.id;
  logModal.jobName = record.name;
  logPagination.current = 1;
  logModal.open = true;
  loadLogs();
}

// 日志弹窗翻页时同步页码并重新加载当前任务的执行日志
function handleLogTableChange(pager) {
  logPagination.current = pager.current;
  loadLogs();
}

// 页面挂载后先加载处理器选项，再加载任务列表
onMounted(async () => {
  await loadHandlers();
  await loadData();
});
</script>

<style scoped>
.cron-row {
  display: flex;
  gap: 8px;
}
.cron-preview {
  margin-top: 6px;
  font-size: 12px;
  color: var(--lx-text-secondary);
}
.log-error {
  color: #ff4d4f;
}
</style>
