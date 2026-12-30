<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/approval/instance/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <a-tabs v-model:activeKey="activeTab">
        <a-tab-pane key="mine" tab="我的申请">
          <div class="toolbar">
            <div class="toolbar-left">
              <a-select
                v-model:value="mineQuery.status"
                placeholder="申请状态"
                allow-clear
                style="width: 130px"
                :options="statusOptions"
              />
              <a-button type="primary" @click="handleMineSearch">
                <template #icon><SearchOutlined /></template>
                查询
              </a-button>
              <a-button @click="loadMine">
                <template #icon><ReloadOutlined /></template>
                刷新
              </a-button>
            </div>
            <div>
              <a-button
                v-if="can('approval:instance:create')"
                type="primary"
                data-testid="approval-start"
                @click="openStart"
              >
                <template #icon><PlusOutlined /></template>
                发起申请
              </a-button>
            </div>
          </div>
          <a-table
            row-key="id"
            :columns="mineColumns"
            :data-source="mineRows"
            :loading="mineLoading"
            :pagination="minePagination"
            :scroll="{ x: 1000 }"
            @change="handleMineTableChange"
          >
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'">
                <a-tag :color="statusMap[record.status]?.color || 'default'">
                  {{ statusMap[record.status]?.label || '未知' }}
                </a-tag>
              </template>
              <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
              <template v-else-if="column.key === 'actions'">
                <div class="table-actions">
                  <a-button type="link" size="small" @click="openDetail(record.id)">详情</a-button>
                  <a-button
                    v-if="record.status === 0 && can('approval:instance:create')"
                    type="link"
                    size="small"
                    danger
                    @click="handleWithdraw(record)"
                  >
                    撤回
                  </a-button>
                </div>
              </template>
            </template>
          </a-table>
        </a-tab-pane>

        <a-tab-pane key="todo" tab="待办审批">
          <div class="toolbar">
            <div class="toolbar-left">
              <a-input
                v-model:value="taskQuery.keyword"
                placeholder="申请标题 / 流程名称"
                allow-clear
                style="width: 240px"
                @press-enter="handleTaskSearch"
              />
              <a-button type="primary" @click="handleTaskSearch">
                <template #icon><SearchOutlined /></template>
                查询
              </a-button>
              <a-button @click="loadTasks">
                <template #icon><ReloadOutlined /></template>
                刷新
              </a-button>
            </div>
          </div>
          <a-table
            row-key="id"
            :columns="taskColumns"
            :data-source="taskRows"
            :loading="taskLoading"
            :pagination="taskPagination"
            :scroll="{ x: 1000 }"
            @change="handleTaskTableChange"
          >
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'mode'">
                <a-tag :color="record.mode === 'all' ? 'purple' : record.mode === 'ratio' ? 'orange' : 'blue'">
                  {{ record.mode === 'all' ? '会签' : record.mode === 'ratio' ? '比例通过' : '或签' }}
                </a-tag>
              </template>
              <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
              <template v-else-if="column.key === 'actions'">
                <div class="table-actions">
                  <a-button type="link" size="small" @click="openDetail(record.instanceId)">详情</a-button>
                  <template v-if="can('approval:approve')">
                    <a-button type="link" size="small" data-testid="approval-approve" @click="openHandle(record, true)">
                      通过
                    </a-button>
                    <a-button type="link" size="small" danger data-testid="approval-reject" @click="openHandle(record, false)">
                      驳回
                    </a-button>
                    <a-button type="link" size="small" data-testid="approval-transfer" @click="openTaskAction(record, 'transfer')">
                      转交
                    </a-button>
                    <a-button type="link" size="small" data-testid="approval-add-sign" @click="openTaskAction(record, 'add_sign')">
                      加签
                    </a-button>
                  </template>
                </div>
              </template>
            </template>
          </a-table>
        </a-tab-pane>
      </a-tabs>
    </a-card>

    <a-modal
      v-model:open="startModal.open"
      title="发起审批申请"
      :confirm-loading="startModal.saving"
      destroy-on-close
      @ok="handleStart"
    >
      <a-form layout="vertical">
        <a-form-item label="审批流程" required>
          <a-select
            v-model:value="startForm.flowId"
            placeholder="请选择审批流程"
            :options="flowOptions"
            data-testid="approval-flow-select"
          />
        </a-form-item>
        <a-form-item label="申请标题" required>
          <a-input v-model:value="startForm.title" :maxlength="200" placeholder="请输入申请标题" data-testid="approval-title" />
        </a-form-item>
        <a-form-item label="申请内容">
          <a-textarea v-model:value="startForm.content" :rows="3" :maxlength="4000" placeholder="请输入申请说明" />
        </a-form-item>
        <a-form-item label="申请变量 JSON（可选，用于条件分支）">
          <a-textarea
            v-model:value="startForm.variablesJson"
            :rows="3"
            :maxlength="4000"
            placeholder='如：{"days": 5, "amount": 1200, "department": "研发部"}'
            data-testid="approval-variables"
          />
        </a-form-item>
      </a-form>
    </a-modal>

    <a-modal
      v-model:open="taskAction.open"
      :title="taskAction.type === 'transfer' ? '转交审批任务' : '加签审批人'"
      :confirm-loading="taskAction.saving"
      destroy-on-close
      @ok="submitTaskAction"
    >
      <p>{{ taskAction.task?.instanceTitle }}（{{ taskAction.task?.nodeName }}）</p>
      <a-form layout="vertical">
        <a-form-item :label="taskAction.type === 'transfer' ? '转交给' : '加签给'" required>
          <a-select
            v-model:value="taskAction.userId"
            show-search
            option-filter-prop="label"
            placeholder="选择目标用户"
            style="width: 100%"
            :options="taskUserOptions"
            data-testid="approval-action-user"
          />
        </a-form-item>
        <a-form-item label="说明（可选）">
          <a-textarea v-model:value="taskAction.comment" :rows="2" :maxlength="1000" placeholder="请输入说明" />
        </a-form-item>
      </a-form>
    </a-modal>

    <a-modal
      v-model:open="handleModal.open"
      :title="handleModal.approved ? '通过审批' : '驳回审批'"
      :confirm-loading="handleModal.saving"
      destroy-on-close
      @ok="handleSubmit"
    >
      <p>{{ handleModal.task?.instanceTitle }}（{{ handleModal.task?.nodeName }}）</p>
      <a-textarea v-model:value="handleModal.comment" :rows="3" :maxlength="1000" placeholder="请输入审批意见（可选）" />
    </a-modal>

    <a-drawer v-model:open="detail.open" title="审批详情" width="640" destroy-on-close>
      <a-spin :spinning="detail.loading">
        <template v-if="detail.data">
          <a-descriptions :column="2" size="small" bordered>
            <a-descriptions-item label="申请标题" :span="2">{{ detail.data.instance.title }}</a-descriptions-item>
            <a-descriptions-item label="流程">{{ detail.data.instance.flowName }}</a-descriptions-item>
            <a-descriptions-item label="状态">
              <a-tag :color="statusMap[detail.data.instance.status]?.color || 'default'">
                {{ statusMap[detail.data.instance.status]?.label || '未知' }}
              </a-tag>
            </a-descriptions-item>
            <a-descriptions-item label="申请人">{{ detail.data.instance.applicantName }}</a-descriptions-item>
            <a-descriptions-item label="发起时间">{{ formatTime(detail.data.instance.createTime) }}</a-descriptions-item>
            <a-descriptions-item label="申请内容" :span="2">{{ detail.data.instance.content || '-' }}</a-descriptions-item>
            <a-descriptions-item v-if="detail.data.instance.variablesJson" label="申请变量" :span="2">
              {{ detail.data.instance.variablesJson }}
            </a-descriptions-item>
          </a-descriptions>

          <h4 class="detail-title">审批记录</h4>
          <a-timeline v-if="detail.data.records?.length">
            <a-timeline-item v-for="record in detail.data.records" :key="record.id">
              <div>
                <strong>{{ record.operatorName }}</strong>
                <a-tag style="margin-left: 6px">{{ actionLabel(record.action) }}</a-tag>
              </div>
              <div class="record-node">{{ record.nodeName }} · {{ formatTime(record.actionTime) }}</div>
              <div v-if="record.comment" class="record-comment">{{ record.comment }}</div>
            </a-timeline-item>
          </a-timeline>
          <a-empty v-else description="暂无审批记录" />

          <h4 class="detail-title">审批任务</h4>
          <a-table
            row-key="id"
            size="small"
            :columns="detailTaskColumns"
            :data-source="detail.data.tasks || []"
            :pagination="false"
          >
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'">
                <a-tag :color="taskStatusMap[record.status]?.color || 'default'">
                  {{ taskStatusMap[record.status]?.label || '未知' }}
                </a-tag>
              </template>
              <template v-else-if="column.key === 'handleTime'">{{ formatTime(record.handleTime) }}</template>
            </template>
          </a-table>
        </template>
      </a-spin>
    </a-drawer>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  addSignApprovalTask,
  getApprovalDetail,
  getEnabledApprovalFlows,
  getMyApprovals,
  getMyApprovalTasks,
  handleApprovalTask,
  startApproval,
  transferApprovalTask,
  withdrawApproval,
} from '../../../api/approval';
import { getUsers } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：activeTab（激活状态 Tab）
const activeTab = ref('mine');
const statusOptions = [
  { value: 0, label: '进行中' },
  { value: 1, label: '已通过' },
  { value: 2, label: '已驳回' },
  { value: 3, label: '已撤回' },
];
const statusMap = {
  0: { label: '进行中', color: 'processing' },
  1: { label: '已通过', color: 'green' },
  2: { label: '已驳回', color: 'red' },
  3: { label: '已撤回', color: 'default' },
};
const taskStatusMap = {
  0: { label: '待处理', color: 'processing' },
  1: { label: '已通过', color: 'green' },
  2: { label: '已驳回', color: 'red' },
  3: { label: '已关闭', color: 'default' },
};
const actionLabels = {
  submit: '提交申请',
  approve: '通过',
  reject: '驳回',
  withdraw: '撤回申请',
  cc: '抄送',
  transfer: '转交',
  add_sign: '加签',
  skip: '条件跳过',
};
// 方法说明：actionLabel —— 动作标签
function actionLabel(action) {
  return actionLabels[action] || action;
}

// 响应式状态/监听：mineLoading（mine 加载状态）
const mineLoading = ref(false);
// 响应式状态/监听：mineRows（mine 表格数据）
const mineRows = ref([]);
// 响应式状态/监听：mineQuery（mine 查询）
const mineQuery = reactive({ status: undefined });
// 响应式状态/监听：minePagination（mine 分页参数）
const minePagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
const mineColumns = [
  { title: '申请标题', dataIndex: 'title', key: 'title', width: 220, ellipsis: true },
  { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 150 },
  { title: '状态', key: 'status', width: 100 },
  { title: '申请人', dataIndex: 'applicantName', key: 'applicantName', width: 120 },
  { title: '发起时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 150, fixed: 'right' },
];

// 响应式状态/监听：taskLoading（任务加载状态）
const taskLoading = ref(false);
// 响应式状态/监听：taskRows（任务表格数据）
const taskRows = ref([]);
// 响应式状态/监听：taskQuery（任务查询）
const taskQuery = reactive({ keyword: '' });
// 响应式状态/监听：taskPagination（任务分页参数）
const taskPagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
const taskColumns = [
  { title: '申请标题', dataIndex: 'instanceTitle', key: 'instanceTitle', width: 220, ellipsis: true },
  { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 150 },
  { title: '当前节点', dataIndex: 'nodeName', key: 'nodeName', width: 140 },
  { title: '签核方式', key: 'mode', width: 90 },
  { title: '申请人', dataIndex: 'applicantName', key: 'applicantName', width: 110 },
  { title: '到达时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 320, fixed: 'right' },
];
const detailTaskColumns = [
  { title: '节点', dataIndex: 'nodeName', key: 'nodeName', width: 120 },
  { title: '审批人', dataIndex: 'assigneeName', key: 'assigneeName', width: 110 },
  { title: '状态', key: 'status', width: 90 },
  { title: '处理时间', key: 'handleTime', width: 150 },
];

// 方法说明：loadMine —— 加载 Mine
async function loadMine() {
  mineLoading.value = true;
  try {
    const data = await getMyApprovals({
      pageIndex: minePagination.current,
      pageSize: minePagination.pageSize,
      status: mineQuery.status ?? undefined,
    });
    mineRows.value = data.items || [];
    minePagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    mineLoading.value = false;
  }
}
// 方法说明：handleMineSearch —— 处理 Mine 搜索
function handleMineSearch() {
  minePagination.current = 1;
  loadMine();
}
// 方法说明：handleMineTableChange —— 处理 Mine 表修改
function handleMineTableChange(pager) {
  minePagination.current = pager.current;
  minePagination.pageSize = pager.pageSize;
  loadMine();
}

// 方法说明：loadTasks —— 加载任务
async function loadTasks() {
  if (!can('approval:approve')) {
    taskRows.value = [];
    return;
  }
  taskLoading.value = true;
  try {
    const data = await getMyApprovalTasks({
      pageIndex: taskPagination.current,
      pageSize: taskPagination.pageSize,
      keyword: taskQuery.keyword || undefined,
    });
    taskRows.value = data.items || [];
    taskPagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    taskLoading.value = false;
  }
}
// 方法说明：handleTaskSearch —— 处理任务搜索
function handleTaskSearch() {
  taskPagination.current = 1;
  loadTasks();
}
// 方法说明：handleTaskTableChange —— 处理任务表修改
function handleTaskTableChange(pager) {
  taskPagination.current = pager.current;
  taskPagination.pageSize = pager.pageSize;
  loadTasks();
}

// 响应式状态/监听：startModal（启动弹窗状态）
const startModal = reactive({ open: false, saving: false });
// 响应式状态/监听：flowOptions（流程选项列表）
const flowOptions = ref([]);
// 响应式状态/监听：startForm（启动表单数据）
const startForm = reactive({ flowId: undefined, title: '', content: '', variablesJson: '' });
// 方法说明：openStart —— 打开启动
async function openStart() {
  try {
    const flows = (await getEnabledApprovalFlows()) || [];
    flowOptions.value = flows.map((item) => ({ value: item.id, label: item.name }));
  } catch {
    flowOptions.value = [];
  }
  Object.assign(startForm, { flowId: flowOptions.value[0]?.value, title: '', content: '', variablesJson: '' });
  startModal.open = true;
}
// 方法说明：handleStart —— 处理启动
async function handleStart() {
  if (!startForm.flowId) {
    message.warning('请选择审批流程');
    return;
  }
  if (!startForm.title.trim()) {
    message.warning('请输入申请标题');
    return;
  }
  let variablesJson = startForm.variablesJson.trim() || undefined;
  if (variablesJson) {
    try {
      const parsed = JSON.parse(variablesJson);
      if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
        message.warning('申请变量必须是 JSON 对象');
        return;
      }
      variablesJson = JSON.stringify(parsed);
    } catch {
      message.warning('申请变量 JSON 格式不正确');
      return;
    }
  }
  startModal.saving = true;
  try {
    await startApproval({
      flowId: startForm.flowId,
      title: startForm.title.trim(),
      content: startForm.content.trim() || undefined,
      variablesJson,
    });
    message.success('发起成功');
    startModal.open = false;
    activeTab.value = 'mine';
    loadMine();
    loadTasks();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    startModal.saving = false;
  }
}

// 响应式状态/监听：handleModal（处理弹窗状态）
const handleModal = reactive({ open: false, saving: false, approved: true, task: null, comment: '' });
// 方法说明：openHandle —— 打开处理
function openHandle(task, approved) {
  handleModal.task = task;
  handleModal.approved = approved;
  handleModal.comment = '';
  handleModal.open = true;
}
// 方法说明：handleSubmit —— 处理 Submit
async function handleSubmit() {
  handleModal.saving = true;
  try {
    await handleApprovalTask(handleModal.task.id, {
      approved: handleModal.approved,
      comment: handleModal.comment.trim() || undefined,
    });
    message.success(handleModal.approved ? '已通过' : '已驳回');
    handleModal.open = false;
    loadTasks();
    loadMine();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    handleModal.saving = false;
  }
}

// 响应式状态/监听：taskAction（任务动作）
const taskAction = reactive({ open: false, saving: false, type: 'transfer', task: null, userId: undefined, comment: '' });
// 响应式状态/监听：taskUserOptions（任务用户选项列表）
const taskUserOptions = ref([]);
// 方法说明：loadTaskUsers —— 加载任务用户
async function loadTaskUsers() {
  if (taskUserOptions.value.length) return;
  try {
    const data = await getUsers({ pageIndex: 1, pageSize: 200 });
    taskUserOptions.value = (data.items || []).map((item) => ({
      value: item.id,
      label: `${item.name}（${item.account}）`,
    }));
  } catch {
    taskUserOptions.value = [];
  }
}
// 方法说明：openTaskAction —— 打开任务动作
async function openTaskAction(task, type) {
  await loadTaskUsers();
  taskAction.task = task;
  taskAction.type = type;
  taskAction.userId = undefined;
  taskAction.comment = '';
  taskAction.open = true;
}
// 方法说明：submitTaskAction —— submit 任务动作
async function submitTaskAction() {
  if (!taskAction.userId) {
    message.warning('请选择目标用户');
    return;
  }
  taskAction.saving = true;
  const payload = { userId: taskAction.userId, comment: taskAction.comment.trim() || undefined };
  try {
    if (taskAction.type === 'transfer') {
      await transferApprovalTask(taskAction.task.id, payload);
      message.success('转交成功');
    } else {
      await addSignApprovalTask(taskAction.task.id, payload);
      message.success('加签成功');
    }
    taskAction.open = false;
    loadTasks();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    taskAction.saving = false;
  }
}

// 响应式状态/监听：detail（详情数据）
const detail = reactive({ open: false, loading: false, data: null });
// 方法说明：openDetail —— 打开详情数据
async function openDetail(id) {
  detail.open = true;
  detail.data = null;
  detail.loading = true;
  try {
    detail.data = await getApprovalDetail(id);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    detail.loading = false;
  }
}

// 方法说明：handleWithdraw —— 处理 Withdraw
function handleWithdraw(record) {
  Modal.confirm({
    title: `确认撤回申请「${record.title}」？`,
    okText: '撤回',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await withdrawApproval(record.id);
        message.success('已撤回');
        loadMine();
        loadTasks();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}

onMounted(() => {
  loadMine();
  loadTasks();
});
</script>

<style scoped>
.detail-title {
  margin: 20px 0 12px;
  font-weight: 600;
}
.record-node {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
  margin-top: 2px;
}
.record-comment {
  margin-top: 4px;
  white-space: pre-wrap;
}
</style>
