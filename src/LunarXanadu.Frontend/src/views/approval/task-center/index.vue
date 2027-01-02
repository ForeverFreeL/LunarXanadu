<!--
  审批独立任务中心页面（approval/task-center/index.vue）
  业务定位：同一组件承载“我发起的 / 待办任务 / 已办任务 / 抄送我的”四个独立菜单页面，
  根据当前路由路径切换数据源、统计卡片、列表列与可用操作；顶部展示聚合统计卡片，
  支持筛选查询、审批处理（通过/驳回/转交/加签）、实例运行控制（催办/暂停/恢复/撤回/取消/删除）与详情抽屉查看。
-->
<template>
  <div :data-testid="`task-center-${mode}`">
    <a-card class="page-card" :bordered="false">
      <!-- 统计卡片：根据当前视图展示相关聚合计数 -->
      <a-row :gutter="12" class="stat-row" data-testid="task-center-stats">
        <a-col v-for="card in statCards" :key="card.label" :xs="12" :sm="6">
          <div class="stat-card">
            <div class="stat-value">{{ card.value }}</div>
            <div class="stat-label">{{ card.label }}</div>
          </div>
        </a-col>
      </a-row>

      <!-- 查询工具栏：关键字、状态筛选与刷新 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            :placeholder="mode === 'mine' ? '申请标题 / 流程名称' : '申请标题 / 流程名称'"
            allow-clear
            style="width: 230px"
            data-testid="task-center-keyword"
            @press-enter="handleSearch"
          />
          <a-select
            v-if="mode === 'mine'"
            v-model:value="query.status"
            placeholder="申请状态"
            allow-clear
            style="width: 130px"
            :options="instanceStatusOptions"
          />
          <a-select
            v-if="mode === 'done'"
            v-model:value="query.status"
            placeholder="处理结果"
            allow-clear
            style="width: 130px"
            :options="doneStatusOptions"
          />
          <a-button type="primary" @click="handleSearch">
            <template #icon><SearchOutlined /></template>
            {{ t('common.search') }}
          </a-button>
          <a-button @click="handleReset">
            <template #icon><ReloadOutlined /></template>
            {{ t('common.reset') }}
          </a-button>
        </div>
        <div class="toolbar-right">
          <a-button v-if="mode === 'mine' && can('approval:instance:create')" type="primary" @click="goStartCenter">
            发起流程
          </a-button>
        </div>
      </div>

      <!-- 列表表格：按视图切换列定义与行操作 -->
      <app-data-table
        @refresh="loadList"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1200 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'priority'">
            <a-tag :color="priorityMap[record.priority]?.color || 'default'">{{ priorityMap[record.priority]?.label || '普通' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="statusMap[record.status]?.color || 'default'">{{ statusMap[record.status]?.label || '未知' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'instanceStatus'">
            <a-tag :color="statusMap[record.instanceStatus]?.color || 'default'">{{ statusMap[record.instanceStatus]?.label || '未知' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'mode'">
            <a-tag :color="record.mode === 'all' ? 'purple' : record.mode === 'ratio' ? 'orange' : 'blue'">
              {{ record.mode === 'all' ? '会签' : record.mode === 'ratio' ? '比例通过' : '或签' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'nodeName'">
            <span>{{ record.nodeName }}</span>
            <a-tag v-if="record.delegateFromName" color="orange" style="margin-left: 4px">代 {{ record.delegateFromName }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'handleTime'">{{ formatTime(record.handleTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="mode !== 'mine'" type="link" size="small" @click="openDetail(record.instanceId)">详情</a-button>
              <template v-if="mode === 'mine'">
                <a-button type="link" size="small" @click="openDetail(record.id)">详情</a-button>
                <a-button v-if="record.status === 0 && can('approval:instance:create')" type="link" size="small" @click="urgeInstance(record)">催办</a-button>
                <a-button v-if="record.status === 0 && can('approval:instance:create')" type="link" size="small" @click="pauseInstance(record)">暂停</a-button>
                <a-button v-if="record.status === 4 && can('approval:instance:create')" type="link" size="small" @click="resumeInstance(record)">恢复</a-button>
                <a-button v-if="record.status === 0 && can('approval:instance:create')" type="link" size="small" danger @click="withdrawInstance(record)">撤回</a-button>
                <a-button v-if="(record.status === 0 || record.status === 4) && can('approval:instance:create')" type="link" size="small" danger @click="cancelInstance(record)">取消</a-button>
                <a-button v-if="can('approval:instance:create')" type="link" size="small" danger @click="deleteInstance(record)">删除</a-button>
              </template>
              <template v-if="mode === 'todo' && can('approval:approve')">
                <a-button type="link" size="small" data-testid="task-center-approve" @click="openHandle(record, true)">通过</a-button>
                <a-button type="link" size="small" danger data-testid="task-center-reject" @click="openHandle(record, false)">驳回</a-button>
                <a-button type="link" size="small" @click="openTaskAction(record, 'transfer')">转交</a-button>
                <a-button type="link" size="small" @click="openTaskAction(record, 'add_sign')">加签</a-button>
              </template>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 审批处理弹窗：通过/驳回填写意见 -->
    <a-modal
      v-model:open="handleModal.open"
      :title="handleModal.approved ? '通过审批' : '驳回审批'"
      :confirm-loading="handleModal.saving"
      :width="isMobile ? '94%' : 620"
      destroy-on-close
      @ok="submitHandle"
    >
      <p>{{ handleModal.task?.instanceTitle }}（{{ handleModal.task?.nodeName }}）</p>
      <a-textarea v-model:value="handleModal.comment" :rows="3" :maxlength="1000" placeholder="请输入审批意见（可选）" />
    </a-modal>

    <!-- 转交/加签弹窗 -->
    <a-modal
      v-model:open="taskAction.open"
      :title="taskAction.type === 'transfer' ? '转交审批任务' : '加签审批人'"
      :confirm-loading="taskAction.saving"
      :width="isMobile ? '94%' : 620"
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
            :options="taskUserOptions"
          />
        </a-form-item>
        <a-form-item label="说明（可选）">
          <a-textarea v-model:value="taskAction.comment" :rows="2" :maxlength="1000" />
        </a-form-item>
      </a-form>
    </a-modal>

    <!-- 详情抽屉：展示基础信息、变量、审批记录、任务与评论 -->
    <a-drawer v-model:open="detail.open" title="审批详情" :width="isMobile ? '92%' : 660" destroy-on-close>
      <a-spin :spinning="detail.loading">
        <template v-if="detail.data">
          <a-descriptions :column="isMobile ? 1 : 2" size="small" bordered>
            <a-descriptions-item label="申请标题" :span="isMobile ? 1 : 2">{{ detail.data.instance.title }}</a-descriptions-item>
            <a-descriptions-item label="流程">{{ detail.data.instance.flowName }}</a-descriptions-item>
            <a-descriptions-item label="流程版本">{{ detail.data.instance.flowVersionNo ? `v${detail.data.instance.flowVersionNo}` : '-' }}</a-descriptions-item>
            <a-descriptions-item label="状态">
              <a-tag :color="statusMap[detail.data.instance.status]?.color || 'default'">{{ statusMap[detail.data.instance.status]?.label || '未知' }}</a-tag>
            </a-descriptions-item>
            <a-descriptions-item label="优先级">
              <a-tag :color="priorityMap[detail.data.instance.priority]?.color || 'default'">{{ priorityMap[detail.data.instance.priority]?.label || '普通' }}</a-tag>
            </a-descriptions-item>
            <a-descriptions-item label="申请人">{{ detail.data.instance.applicantName }}</a-descriptions-item>
            <a-descriptions-item label="发起部门">{{ detail.data.instance.applicantOrgName || '-' }}</a-descriptions-item>
            <a-descriptions-item label="流程分类">{{ detail.data.instance.categoryName || '-' }}</a-descriptions-item>
            <a-descriptions-item label="当前步骤">{{ detail.data.instance.currentStep || '-' }}</a-descriptions-item>
            <a-descriptions-item label="发起时间">{{ formatTime(detail.data.instance.createTime) }}</a-descriptions-item>
            <a-descriptions-item label="申请内容" :span="isMobile ? 1 : 2">{{ detail.data.instance.content || '-' }}</a-descriptions-item>
            <a-descriptions-item v-if="detail.data.instance.variablesJson" label="申请变量" :span="isMobile ? 1 : 2">
              <div class="variable-list">
                <div v-for="item in detailVariableEntries" :key="item.key" class="variable-row">
                  <span class="variable-key">{{ item.key }}</span>
                  <span class="variable-value">{{ item.value }}</span>
                </div>
              </div>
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
          <app-data-table
            row-key="id"
            size="small"
            :columns="detailTaskColumns"
            :data-source="detail.data.tasks || []"
            :pagination="false"
          >
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'">
                <a-tag :color="taskStatusMap[record.status]?.color || 'default'">{{ taskStatusMap[record.status]?.label || '未知' }}</a-tag>
              </template>
              <template v-else-if="column.key === 'handleTime'">{{ formatTime(record.handleTime) }}</template>
            </template>
          </app-data-table>

          <h4 class="detail-title">审批评论</h4>
          <div class="comment-list">
            <div v-if="!detail.data.comments?.length" class="muted-text">暂无评论</div>
            <div v-for="comment in detail.data.comments || []" :key="comment.id" class="comment-item">
              <div class="comment-head">
                <strong>{{ comment.userName }}</strong>
                <span class="muted-text">{{ formatTime(comment.createTime) }}</span>
              </div>
              <div class="comment-content">{{ comment.content }}</div>
            </div>
          </div>
          <div class="comment-editor">
            <a-textarea v-model:value="detailComment" :rows="2" :maxlength="2000" placeholder="发表审批评论" />
            <a-button type="primary" size="small" :loading="commentSaving" @click="submitDetailComment">发表评论</a-button>
          </div>
        </template>
      </a-spin>
    </a-drawer>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  addApprovalComment,
  addSignApprovalTask,
  cancelApproval,
  deleteApprovalInstance,
  getApprovalDetail,
  getApprovalOverviewStats,
  getMyApprovalCc,
  getMyApprovals,
  getMyApprovalTasks,
  getMyDoneApprovalTasks,
  handleApprovalTask,
  pauseApproval,
  resumeApproval,
  transferApprovalTask,
  urgeApproval,
  withdrawApproval,
} from '../../../api/approval';
import { getUsers } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { formatReadableValue, safeParseObject } from '../../../utils/structuredJson';
import { useLocaleStore } from '../../../stores/locale';
import { useIsMobile } from '../../../composables/useResponsive';

const route = useRoute();
const router = useRouter();
const userStore = useUserStore();
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 是否手机视口（≤768px）：详情抽屉与弹窗宽度自适应
const isMobile = useIsMobile();
// 权限判断辅助函数
const can = (code) => userStore.hasPermission(code);

// 当前视图模式：根据路由路径区分我发起的/待办/已办/抄送我的
const mode = computed(() => {
  if (route.path.startsWith('/approval/todo')) return 'todo';
  if (route.path.startsWith('/approval/done')) return 'done';
  if (route.path.startsWith('/approval/cc')) return 'cc';
  return 'mine';
});
// 各视图标题与说明
const modeTitle = computed(() => ({ mine: '我发起的', todo: '待办任务', done: '已办任务', cc: '抄送我的' }[mode.value] || '审批列表'));

// 状态、优先级、任务状态与动作中文映射
const statusMap = {
  0: { label: '进行中', color: 'processing' },
  1: { label: '已通过', color: 'green' },
  2: { label: '已驳回', color: 'red' },
  3: { label: '已撤回', color: 'default' },
  4: { label: '已暂停', color: 'orange' },
  5: { label: '已取消', color: 'default' },
};
const taskStatusMap = {
  0: { label: '待处理', color: 'processing' },
  1: { label: '已通过', color: 'green' },
  2: { label: '已驳回', color: 'red' },
  3: { label: '已关闭', color: 'default' },
};
const priorityMap = {
  0: { label: '普通', color: 'default' },
  1: { label: '紧急', color: 'orange' },
  2: { label: '特急', color: 'red' },
};
const actionLabels = {
  submit: '提交申请',
  approve: '通过',
  reject: '驳回',
  withdraw: '撤回申请',
  transfer: '转交',
  add_sign: '加签',
  skip: '条件跳过',
  urge: '催办',
  pause: '暂停审批',
  resume: '恢复审批',
  cancel: '取消申请',
  timeout_remind: '超时提醒',
};
function actionLabel(action) {
  return actionLabels[action] || action;
}
const instanceStatusOptions = [
  { value: 0, label: '进行中' },
  { value: 1, label: '已通过' },
  { value: 2, label: '已驳回' },
  { value: 3, label: '已撤回' },
  { value: 4, label: '已暂停' },
  { value: 5, label: '已取消' },
];
const doneStatusOptions = [
  { value: 1, label: '已通过' },
  { value: 2, label: '已驳回' },
];

// 查询条件、分页与列表数据
const query = reactive({ keyword: '', status: undefined });
const loading = ref(false);
const rows = ref([]);
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 统计卡片数据
const stats = reactive({ startedTotal: 0, startedInProgress: 0, startedEnded: 0, todoPending: 0, overdueTodo: 0, doneHandled: 0, ccTotal: 0 });
const statCards = computed(() => {
  const s = stats;
  if (mode.value === 'mine') {
    return [
      { label: '我发起的', value: s.startedTotal },
      { label: '进行中', value: s.startedInProgress },
      { label: '已结束', value: s.startedEnded },
      { label: '抄送我的', value: s.ccTotal },
    ];
  }
  if (mode.value === 'todo') {
    return [
      { label: '待办任务', value: s.todoPending },
      { label: '超时待办', value: s.overdueTodo },
      { label: '已办任务', value: s.doneHandled },
      { label: '我发起的', value: s.startedTotal },
    ];
  }
  if (mode.value === 'done') {
    return [
      { label: '已办任务', value: s.doneHandled },
      { label: '待办任务', value: s.todoPending },
      { label: '已结束申请', value: s.startedEnded },
      { label: '抄送我的', value: s.ccTotal },
    ];
  }
  return [
    { label: '抄送我的', value: s.ccTotal },
    { label: '我发起的', value: s.startedTotal },
    { label: '待办任务', value: s.todoPending },
    { label: '已办任务', value: s.doneHandled },
  ];
});

// 列表列定义：按当前模式切换
const columns = computed(() => {
  if (mode.value === 'mine') {
    return [
      { title: '申请标题', dataIndex: 'title', key: 'title', width: 200, ellipsis: true },
      { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 140 },
      { title: '分类', dataIndex: 'categoryName', key: 'categoryName', width: 100 },
      { title: '当前步骤', dataIndex: 'currentStep', key: 'currentStep', width: 130, ellipsis: true },
      { title: '优先级', key: 'priority', width: 80 },
      { title: t('common.status'), key: 'status', width: 90 },
      { title: '发起部门', dataIndex: 'applicantOrgName', key: 'applicantOrgName', width: 120, ellipsis: true },
      { title: '发起时间', key: 'createTime', width: 160 },
      { title: t('common.actions'), key: 'actions', width: 360, fixed: 'right' },
    ];
  }
  if (mode.value === 'todo') {
    return [
      { title: '申请标题', dataIndex: 'instanceTitle', key: 'instanceTitle', width: 200, ellipsis: true },
      { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 140 },
      { title: '分类', dataIndex: 'categoryName', key: 'categoryName', width: 100 },
      { title: '当前节点', key: 'nodeName', width: 150 },
      { title: '签核方式', key: 'mode', width: 90 },
      { title: '优先级', key: 'priority', width: 80 },
      { title: '发起人', dataIndex: 'applicantName', key: 'applicantName', width: 100 },
      { title: '发起部门', dataIndex: 'applicantOrgName', key: 'applicantOrgName', width: 120, ellipsis: true },
      { title: '到达时间', key: 'createTime', width: 160 },
      { title: t('common.actions'), key: 'actions', width: 300, fixed: 'right' },
    ];
  }
  if (mode.value === 'done') {
    return [
      { title: '申请标题', dataIndex: 'instanceTitle', key: 'instanceTitle', width: 200, ellipsis: true },
      { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 140 },
      { title: '分类', dataIndex: 'categoryName', key: 'categoryName', width: 100 },
      { title: '处理节点', dataIndex: 'nodeName', key: 'nodeName', width: 130 },
      { title: '签核方式', key: 'mode', width: 90 },
      { title: '处理结果', key: 'status', width: 90 },
      { title: '处理意见', dataIndex: 'comment', key: 'comment', ellipsis: true },
      { title: '发起人', dataIndex: 'applicantName', key: 'applicantName', width: 100 },
      { title: '处理时间', key: 'handleTime', width: 160 },
      { title: t('common.actions'), key: 'actions', width: 90, fixed: 'right' },
    ];
  }
  return [
    { title: '申请标题', dataIndex: 'instanceTitle', key: 'instanceTitle', width: 200, ellipsis: true },
    { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 150 },
    { title: '抄送节点', dataIndex: 'nodeName', key: 'nodeName', width: 140 },
    { title: '发起人', dataIndex: 'applicantName', key: 'applicantName', width: 110 },
    { title: t('common.status'), key: 'instanceStatus', width: 90 },
    { title: '优先级', key: 'priority', width: 80 },
    { title: '抄送时间', key: 'createTime', width: 160 },
    { title: t('common.actions'), key: 'actions', width: 90, fixed: 'right' },
  ];
});

// 加载统计卡片数据
async function loadStats() {
  try {
    const data = await getApprovalOverviewStats();
    Object.assign(stats, {
      startedTotal: data?.startedTotal || 0,
      startedInProgress: data?.startedInProgress || 0,
      startedEnded: data?.startedEnded || 0,
      todoPending: data?.todoPending || 0,
      overdueTodo: data?.overdueTodo || 0,
      doneHandled: data?.doneHandled || 0,
      ccTotal: data?.ccTotal || 0,
    });
  } catch {
    // 错误提示由拦截器处理
  }
}
// 按当前视图加载列表数据
async function loadList() {
  loading.value = true;
  try {
    const params = {
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword.trim() || undefined,
      status: mode.value === 'mine' || mode.value === 'done' ? query.status : undefined,
    };
    let data;
    if (mode.value === 'todo') data = await getMyApprovalTasks(params);
    else if (mode.value === 'done') data = await getMyDoneApprovalTasks(params);
    else if (mode.value === 'cc') data = await getMyApprovalCc(params);
    else data = await getMyApprovals(params);
    rows.value = data?.items || [];
    pagination.total = data?.total || 0;
  } catch {
    rows.value = [];
    pagination.total = 0;
  } finally {
    loading.value = false;
  }
}
// 查询与重置
function handleSearch() {
  pagination.current = 1;
  loadList();
}
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadList();
}
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadList();
}
// 跳转独立的发起流程中心
function goStartCenter() {
  router.push('/approval/start').catch(() => {});
}

// 实例运行控制操作：催办/暂停/恢复/撤回/取消/删除
function confirmInstanceAction(record, title, content, okText, action, danger = true) {
  Modal.confirm({
    title,
    content,
    okText,
    okType: danger ? 'danger' : 'primary',
    cancelText: '取消',
    async onOk() {
      await action(record.id);
      message.success(`${okText}成功`);
      loadList();
      loadStats();
    },
  });
}
function urgeInstance(record) {
  confirmInstanceAction(record, `确认催办申请「${record.title}」？`, '将向当前待办审批人发送催办消息。', '催办', urgeApproval, false);
}
function pauseInstance(record) {
  confirmInstanceAction(record, `确认暂停申请「${record.title}」？`, '暂停期间审批人无法处理该申请，可随时恢复。', '暂停', pauseApproval, false);
}
async function resumeInstance(record) {
  try {
    await resumeApproval(record.id);
    message.success('已恢复');
    loadList();
    loadStats();
  } catch {
    // 错误提示由拦截器处理
  }
}
function withdrawInstance(record) {
  confirmInstanceAction(record, `确认撤回申请「${record.title}」？`, '撤回后流程终止且不可恢复。', '撤回', withdrawApproval);
}
function cancelInstance(record) {
  confirmInstanceAction(record, `确认取消申请「${record.title}」？`, '取消后待办任务将自动关闭。', '取消', cancelApproval);
}
function deleteInstance(record) {
  confirmInstanceAction(record, `确认删除申请「${record.title}」？`, '运行中的申请会先自动取消并保留留痕后隐藏。', '删除', deleteApprovalInstance);
}

// 待办任务处理：通过/驳回
const handleModal = reactive({ open: false, saving: false, approved: true, task: null, comment: '' });
function openHandle(task, approved) {
  handleModal.task = task;
  handleModal.approved = approved;
  handleModal.comment = '';
  handleModal.open = true;
}
async function submitHandle() {
  handleModal.saving = true;
  try {
    await handleApprovalTask(handleModal.task.id, {
      approved: handleModal.approved,
      comment: handleModal.comment.trim() || undefined,
    });
    message.success(handleModal.approved ? '已通过' : '已驳回');
    handleModal.open = false;
    loadList();
    loadStats();
  } catch {
    // 错误提示由拦截器处理
  } finally {
    handleModal.saving = false;
  }
}

// 转交/加签
const taskAction = reactive({ open: false, saving: false, type: 'transfer', task: null, userId: undefined, comment: '' });
const taskUserOptions = ref([]);
async function loadTaskUsers() {
  if (taskUserOptions.value.length) return;
  try {
    const data = await getUsers({ pageIndex: 1, pageSize: 200 });
    taskUserOptions.value = (data?.items || []).map((item) => ({
      value: item.id,
      label: `${item.name}（${item.account}）`,
    }));
  } catch {
    taskUserOptions.value = [];
  }
}
async function openTaskAction(task, type) {
  await loadTaskUsers();
  taskAction.task = task;
  taskAction.type = type;
  taskAction.userId = undefined;
  taskAction.comment = '';
  taskAction.open = true;
}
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
    loadList();
    loadStats();
  } catch {
    // 错误提示由拦截器处理
  } finally {
    taskAction.saving = false;
  }
}

// 详情抽屉与评论
const detail = reactive({ open: false, loading: false, data: null });
const detailComment = ref('');
const commentSaving = ref(false);
const detailTaskColumns = [
  { title: '节点', dataIndex: 'nodeName', key: 'nodeName', width: 120 },
  { title: '审批人', dataIndex: 'assigneeName', key: 'assigneeName', width: 130 },
  { title: t('common.status'), key: 'status', width: 90 },
  { title: '处理时间', key: 'handleTime', width: 150 },
];
const detailVariablesParsed = computed(() => safeParseObject(detail.data?.instance?.variablesJson || ''));
const detailVariableEntries = computed(() => {
  const parsed = detailVariablesParsed.value;
  if (!parsed) return [];
  return Object.entries(parsed).map(([key, value]) => ({
    key,
    value: formatReadableValue(value) || '（空）',
  }));
});
async function openDetail(instanceId) {
  if (!instanceId) return;
  detail.open = true;
  detail.data = null;
  detail.loading = true;
  detailComment.value = '';
  try {
    detail.data = await getApprovalDetail(instanceId);
  } catch {
    // 错误提示由拦截器处理
  } finally {
    detail.loading = false;
  }
}
async function submitDetailComment() {
  const content = String(detailComment.value || '').trim();
  if (!content) {
    message.warning('请输入评论内容');
    return;
  }
  if (!detail.data?.instance?.id) return;
  commentSaving.value = true;
  try {
    await addApprovalComment(detail.data.instance.id, { content });
    message.success('评论成功');
    detailComment.value = '';
    detail.data = await getApprovalDetail(detail.data.instance.id);
  } catch {
    // 错误提示由拦截器处理
  } finally {
    commentSaving.value = false;
  }
}

// 路由切换时重置筛选并刷新数据（同一组件复用于四个菜单路径）
watch(
  () => route.path,
  () => {
    query.keyword = '';
    query.status = undefined;
    pagination.current = 1;
    pagination.total = 0;
    loadStats();
    loadList();
  },
);

onMounted(() => {
  loadStats();
  loadList();
});
</script>

<style scoped>
.stat-row {
  margin-bottom: 12px;
}
.stat-card {
  background: #fafafa;
  border: 1px solid #f0f0f0;
  border-radius: 8px;
  padding: 12px 14px;
  text-align: center;
}
.stat-value {
  font-size: 24px;
  font-weight: 600;
  color: #1677ff;
  line-height: 1.2;
}
.stat-label {
  margin-top: 4px;
  font-size: 12px;
  color: #8c8c8c;
}
.detail-title {
  margin: 18px 0 10px;
  font-weight: 600;
}
.record-node {
  color: #8c8c8c;
  font-size: 12px;
  margin-top: 2px;
}
.record-comment {
  margin-top: 4px;
  white-space: pre-wrap;
}
.variable-list {
  width: 100%;
  border: 1px solid #f0f0f0;
  border-radius: 6px;
  overflow: hidden;
}
.variable-row {
  display: flex;
  gap: 12px;
  padding: 8px 10px;
  border-bottom: 1px solid #f0f0f0;
  font-size: 13px;
  line-height: 1.5;
}
.variable-row:last-child {
  border-bottom: none;
}
.variable-key {
  flex: 0 0 130px;
  color: #595959;
  word-break: break-all;
}
.variable-value {
  flex: 1;
  color: #262626;
  word-break: break-all;
  white-space: pre-wrap;
}
.muted-text {
  color: #8c8c8c;
  font-size: 12px;
}
.comment-list {
  border: 1px solid #f0f0f0;
  border-radius: 6px;
  padding: 4px 12px;
  margin-bottom: 10px;
}
.comment-item {
  padding: 8px 0;
  border-bottom: 1px solid #f0f0f0;
}
.comment-item:last-child {
  border-bottom: none;
}
.comment-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-size: 13px;
}
.comment-content {
  margin-top: 4px;
  white-space: pre-wrap;
  word-break: break-word;
  line-height: 1.6;
}
.comment-editor {
  display: flex;
  flex-direction: column;
  gap: 8px;
  align-items: flex-start;
}
.toolbar-right {
  margin-left: auto;
}
</style>
