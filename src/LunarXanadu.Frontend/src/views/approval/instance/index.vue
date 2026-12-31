<!--
  审批实例与待办处理页（approval/instance/index.vue）
  业务定位：分为“我的申请”和“待办审批”两个标签页。我的申请支持按状态筛选、发起新申请、查看详情及撤回进行中的申请；
  待办审批支持按标题/流程关键字查询，对有审批权限的用户提供通过、驳回、转交、加签操作。
  核心交互：发起申请时选择启用流程并填写标题/内容，可选填申请变量 JSON（必须是对象，用于流程条件分支）；
  审批操作在弹窗中填写意见后提交并刷新待办与我的申请；详情抽屉展示基础信息、审批记录时间线与任务分配明细。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 实例视图切换：mine 我的申请 / todo 待办审批，各自维护独立查询与分页状态 -->
      <a-tabs v-model:activeKey="activeTab">
        <!-- 我的申请：状态筛选、发起入口与申请列表 -->
        <a-tab-pane key="mine" tab="我的申请">
          <!-- 我的申请查询栏：状态筛选、查询/刷新；发起申请按钮位于表格工具栏左侧并按权限显示 -->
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
          </div>
          <!-- 我的申请表格：展示状态标签，进行中的申请且具备权限时显示撤回按钮 -->
          <app-data-table @refresh="loadMine"
            row-key="id"
            :columns="mineColumns"
            :data-source="mineRows"
            :loading="mineLoading"
            :pagination="minePagination"
            :scroll="{ x: 1000 }"
            @change="handleMineTableChange"
          >
            <template #toolbar-buttons>
              <a-button
                v-if="can('approval:instance:create')"
                type="primary"
                data-testid="approval-start"
                @click="openStart"
              >
                <template #icon><PlusOutlined /></template>
                发起申请
              </a-button>
            </template>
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
                  <!-- 已关联来源业务单据的申请可打开业务关联详情（审批参与人可见来源单据摘要） -->
                  <a-button
                    v-if="record.bizType && record.bizId"
                    type="link"
                    size="small"
                    data-testid="approval-association-mine"
                    @click="openAssociation(record)"
                  >
                    关联
                  </a-button>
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
          </app-data-table>
        </a-tab-pane>

        <!-- 待办审批：搜索并处理分配给当前用户的审批任务 -->
        <a-tab-pane key="todo" tab="待办审批">
          <!-- 待办工具栏：按申请标题/流程名称搜索与刷新 -->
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
          <!-- 待办任务表格：展示当前节点与签核方式，操作列按审批权限显示通过/驳回/转交/加签 -->
          <app-data-table @refresh="loadTasks"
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
                  <!-- 待办任务所属实例关联了来源业务单据时可查看业务关联详情，便于审批人核对来源单据 -->
                  <a-button
                    v-if="record.bizType && record.bizId"
                    type="link"
                    size="small"
                    data-testid="approval-association-task"
                    @click="openAssociation(record)"
                  >
                    关联
                  </a-button>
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
          </app-data-table>
        </a-tab-pane>
      </a-tabs>
    </a-card>

    <!-- 发起申请弹窗：宽度加宽至 1160px 并使用响应式栅格，选择启用的审批流程，填写标题/内容与可选 JSON 变量用于条件分支 -->
    <a-modal
      v-model:open="startModal.open"
      title="发起审批申请"
      :confirm-loading="startModal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleStart"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="审批流程" required>
              <a-select
                v-model:value="startForm.flowId"
                placeholder="请选择审批流程"
                :options="flowOptions"
                data-testid="approval-flow-select"
              />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="申请标题" required>
              <a-input v-model:value="startForm.title" :maxlength="200" placeholder="请输入申请标题" data-testid="approval-title" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="申请内容">
              <a-textarea v-model:value="startForm.content" :rows="3" :maxlength="4000" placeholder="请输入申请说明" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="申请变量 JSON（可选，用于条件分支）">
              <a-textarea
                v-model:value="startForm.variablesJson"
                :rows="3"
                :maxlength="4000"
                placeholder='如：{"days": 5, "amount": 1200, "department": "研发部"}'
                data-testid="approval-variables"
              />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 转交/加签弹窗：宽度加宽至 1160px，复用同一表单，按 taskAction.type 切换标题与提示，选择目标用户并填写可选说明 -->
    <a-modal
      v-model:open="taskAction.open"
      :title="taskAction.type === 'transfer' ? '转交审批任务' : '加签审批人'"
      :confirm-loading="taskAction.saving"
      :width="1160"
      destroy-on-close
      @ok="submitTaskAction"
      wrap-class-name="lx-form-modal"
    >
      <p>{{ taskAction.task?.instanceTitle }}（{{ taskAction.task?.nodeName }}）</p>
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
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
          </a-col>
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="说明（可选）">
              <a-textarea v-model:value="taskAction.comment" :rows="2" :maxlength="1000" placeholder="请输入说明" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 通过/驳回弹窗：宽度加宽至 1160px，展示申请标题与当前节点，填写可选审批意见后提交 -->
    <a-modal
      v-model:open="handleModal.open"
      :title="handleModal.approved ? '通过审批' : '驳回审批'"
      :confirm-loading="handleModal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSubmit"
      wrap-class-name="lx-form-modal"
    >
      <p>{{ handleModal.task?.instanceTitle }}（{{ handleModal.task?.nodeName }}）</p>
      <a-textarea v-model:value="handleModal.comment" :rows="3" :maxlength="1000" placeholder="请输入审批意见（可选）" />
    </a-modal>

    <!-- 审批详情抽屉：异步加载实例详情，包含基础信息、审批记录时间线与审批任务明细 -->
    <a-drawer v-model:open="detail.open" title="审批详情" width="640" destroy-on-close>
      <a-spin :spinning="detail.loading">
        <template v-if="detail.data">
          <!-- 申请基础信息：标题、流程、状态、申请人、时间、内容与申请变量 -->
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

          <!-- 审批记录时间线：按时间展示各节点操作人、动作、节点名与审批意见 -->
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

          <!-- 审批任务明细表：列出各节点审批人、任务状态与处理时间 -->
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
                <a-tag :color="taskStatusMap[record.status]?.color || 'default'">
                  {{ taskStatusMap[record.status]?.label || '未知' }}
                </a-tag>
              </template>
              <template v-else-if="column.key === 'handleTime'">{{ formatTime(record.handleTime) }}</template>
            </template>
          </app-data-table>
        </template>
      </a-spin>
    </a-drawer>

    <!-- 业务关联详情弹窗：按申请或任务记录携带的 bizType/bizId 展示来源业务单据及其关联审批、附件、支付、消息、打印记录 -->
    <biz-association-modal
      v-model:open="assoc.open"
      :biz-type="assoc.bizType"
      :biz-id="assoc.bizId"
    />
  </div>
</template>

<script setup>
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
import BizAssociationModal from '../../../components/BizAssociationModal.vue';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

// 用户 store：用于校验发起申请、撤回审批与审批操作按钮的权限码。
const userStore = useUserStore();
// 权限判断辅助函数：传入权限码返回当前用户是否具备该操作权限。
const can = (code) => userStore.hasPermission(code);

// 当前激活的标签页：mine 我的申请（默认）或 todo 待办审批。
const activeTab = ref('mine');
// 申请状态筛选项：0 进行中、1 已通过、2 已驳回、3 已撤回。
// 选项由公共字典 approval_instance_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('approval_instance_status', [
  { value: 0, label: '进行中' },
  { value: 1, label: '已通过' },
  { value: 2, label: '已驳回' },
  { value: 3, label: '已撤回' },
], { valueType: 'number' });
// 申请实例状态枚举到标签文本与颜色的映射，用于表格与详情抽屉的状态标签展示。
const statusMap = {
  0: { label: '进行中', color: 'processing' },
  1: { label: '已通过', color: 'green' },
  2: { label: '已驳回', color: 'red' },
  3: { label: '已撤回', color: 'default' },
};
// 审批任务状态枚举映射：0 待处理、1 已通过、2 已驳回、3 已关闭。
const taskStatusMap = {
  0: { label: '待处理', color: 'processing' },
  1: { label: '已通过', color: 'green' },
  2: { label: '已驳回', color: 'red' },
  3: { label: '已关闭', color: 'default' },
};
// 审批动作编码到中文名称的映射，用于详情时间线中展示操作类型。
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
// 将审批动作编码转为中文标签，未知编码原样返回避免显示空白。
function actionLabel(action) {
  return actionLabels[action] || action;
}

// 我的申请列表请求中的加载标记。
const mineLoading = ref(false);
// 我的申请当前页数据。
const mineRows = ref([]);
// 我的申请筛选条件：仅支持按申请状态过滤。
const mineQuery = reactive({ status: undefined });
// 我的申请分页配置：当前页、每页条数与总条数，支持切换每页条数。
const minePagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 我的申请表格列：标题、流程、状态、申请人、发起时间与操作列。
const mineColumns = [
  { title: '申请标题', dataIndex: 'title', key: 'title', width: 220, ellipsis: true },
  { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 150 },
  { title: '状态', key: 'status', width: 100 },
  { title: '申请人', dataIndex: 'applicantName', key: 'applicantName', width: 120 },
  { title: '发起时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 150, fixed: 'right' },
];

// 待办任务列表请求中的加载标记。
const taskLoading = ref(false);
// 当前用户待处理的审批任务列表。
const taskRows = ref([]);
// 待办任务筛选条件：keyword 模糊匹配申请标题或流程名称。
const taskQuery = reactive({ keyword: '' });
// 待办任务分页配置：当前页、每页条数与总条数，支持切换每页条数。
const taskPagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 待办任务表格列：申请标题、流程、当前节点、签核方式、申请人、到达时间与操作列。
const taskColumns = [
  { title: '申请标题', dataIndex: 'instanceTitle', key: 'instanceTitle', width: 220, ellipsis: true },
  { title: '流程', dataIndex: 'flowName', key: 'flowName', width: 150 },
  { title: '当前节点', dataIndex: 'nodeName', key: 'nodeName', width: 140 },
  { title: '签核方式', key: 'mode', width: 90 },
  { title: '申请人', dataIndex: 'applicantName', key: 'applicantName', width: 110 },
  { title: '到达时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 320, fixed: 'right' },
];
// 详情抽屉内的审批任务明细表列：节点、审批人、任务状态与处理时间。
const detailTaskColumns = [
  { title: '节点', dataIndex: 'nodeName', key: 'nodeName', width: 120 },
  { title: '审批人', dataIndex: 'assigneeName', key: 'assigneeName', width: 110 },
  { title: '状态', key: 'status', width: 90 },
  { title: '处理时间', key: 'handleTime', width: 150 },
];

// 加载“我的申请”列表：按状态筛选与分页参数查询，并同步当前页数据和总条数。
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
// 点击我的申请查询按钮：重置到第一页后按状态筛选条件加载。
function handleMineSearch() {
  minePagination.current = 1;
  loadMine();
}
// 我的申请分页变化：同步页码/每页条数后重新查询。
function handleMineTableChange(pager) {
  minePagination.current = pager.current;
  minePagination.pageSize = pager.pageSize;
  loadMine();
}

// 加载待办审批任务：无 approval:approve 权限时直接清空列表且不发请求；有权限时按关键字分页查询。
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
// 待办任务查询（按钮或回车）：重置到第一页后按关键字加载。
function handleTaskSearch() {
  taskPagination.current = 1;
  loadTasks();
}
// 待办任务分页变化：同步页码/每页条数后重新查询。
function handleTaskTableChange(pager) {
  taskPagination.current = pager.current;
  taskPagination.pageSize = pager.pageSize;
  loadTasks();
}

// 发起申请弹窗状态：open 控制显隐，saving 控制确定按钮加载并防重复提交。
const startModal = reactive({ open: false, saving: false });
// 可发起的已启用审批流程下拉选项（value 为流程 ID，label 为流程名称）。
const flowOptions = ref([]);
// 发起申请表单：flowId 选中流程，title/content 为申请信息，variablesJson 为条件分支使用的变量 JSON 文本。
const startForm = reactive({ flowId: undefined, title: '', content: '', variablesJson: '' });
// 打开发起申请弹窗：先拉取已启用流程列表作为下拉选项，默认选中第一个流程并重置表单其余字段。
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
// 提交发起申请：校验流程与标题必填；若填写变量 JSON 必须能被解析为普通对象（非数组/null）；
// 校验通过后调用发起接口，成功后关闭弹窗、切回“我的申请”并刷新我的申请与待办列表。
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
      // 重新序列化去除格式化空白，确保传给后端的是紧凑合法 JSON。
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

// 通过/驳回弹窗状态：approved 区分通过与驳回，task 保存当前操作任务，comment 为审批意见。
const handleModal = reactive({ open: false, saving: false, approved: true, task: null, comment: '' });
// 打开审批处理弹窗：记录目标任务与通过/驳回方向，清空上次意见后展示。
function openHandle(task, approved) {
  handleModal.task = task;
  handleModal.approved = approved;
  handleModal.comment = '';
  handleModal.open = true;
}
// 提交通过或驳回：携带裁剪后的可选意见调用审批任务接口，成功后关闭弹窗并同时刷新待办与我的申请列表。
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

// 转交/加签弹窗状态：type 区分 transfer 转交与 add_sign 加签，userId 为目标用户，comment 为说明。
const taskAction = reactive({ open: false, saving: false, type: 'transfer', task: null, userId: undefined, comment: '' });
// 转交/加签目标用户下拉选项（用户 ID -> 姓名（账号）），首次打开弹窗时加载并缓存。
const taskUserOptions = ref([]);
// 加载转交/加签可选用户：已有缓存时直接返回避免重复请求；最多加载 200 个用户。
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
// 打开转交/加签弹窗：确保目标用户选项已加载，记录任务与动作类型，重置目标用户和说明。
async function openTaskAction(task, type) {
  await loadTaskUsers();
  taskAction.task = task;
  taskAction.type = type;
  taskAction.userId = undefined;
  taskAction.comment = '';
  taskAction.open = true;
}
// 提交转交或加签：校验目标用户必选，按 type 分别调用转交接口或加签接口，成功后关闭弹窗并刷新待办列表。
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

// 审批详情抽屉状态：open 控制抽屉，loading 控制 Spin，data 为详情接口返回的实例/记录/任务聚合数据。
const detail = reactive({ open: false, loading: false, data: null });
// 打开审批详情：立即打开抽屉并清空旧数据，异步拉取详情后渲染时间线与任务表，失败时 loading 结束展示空态。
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

// 撤回进行中的申请：危险操作二次确认后调用撤回接口，成功后刷新我的申请与待办列表。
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

// 业务关联详情弹窗状态：open 控制显隐，bizType/bizId 来自当前申请或任务所属实例关联的业务对象
const assoc = reactive({ open: false, bizType: '', bizId: null });
// 打开审批记录关联的来源业务对象详情：要求记录已携带 bizType/bizId，未关联时忽略
function openAssociation(record) {
  if (!record?.bizType || !record?.bizId) return;
  assoc.bizType = record.bizType;
  assoc.bizId = record.bizId;
  assoc.open = true;
}

onMounted(() => {
  // 首屏加载我的申请列表；loadTasks 内部会先判断是否具备审批权限。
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
