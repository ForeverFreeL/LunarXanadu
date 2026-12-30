<!--
  审批流程定义管理页（approval/flow/index.vue）
  业务定位：维护审批流程模板，支持按流程名称/编码与启用状态分页查询、新增、编辑与删除（均受权限码控制）。
  核心交互：新增/编辑弹窗内置可视化流程设计器——可添加、删除、上移/下移、拖拽排序审批节点，为每个节点配置名称、
  签核方式（或签 any / 会签 all / 比例通过 ratio 及比例值）、审批人、抄送人，以及基于申请变量的条件分支
  （变量字段、运算符、比较值，条件不满足时后端自动跳过该节点）。保存前逐节点校验名称/审批人/比例/条件，
  并将节点数组序列化为 nodesJson 提交，条件值会按运算符和字面量解析为数组、数字、布尔或字符串。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按名称/编码与状态下拉筛选；新增流程按钮位于表格工具栏左侧并按权限显示 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="流程名称 / 编码"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.status"
            placeholder="状态"
            allow-clear
            style="width: 120px"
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

      <!-- 流程列表表格：节点列解析 nodesJson 展示各节点名称与比例通过百分比，操作列按权限显示编辑/删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1000 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('approval:flow:create')" type="primary" data-testid="flow-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增流程
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'nodes'">
            <a-space :size="4" wrap>
              <a-tag v-for="(node, index) in parseNodes(record.nodesJson)" :key="index" color="blue">
                {{ node.name }}<span v-if="node.mode === 'ratio'"> {{ Math.round((node.approveRatio || 0.6) * 100) }}%</span>
              </a-tag>
            </a-space>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('approval:flow:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('approval:flow:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 流程新增/编辑弹窗：上半部分为流程基础信息，下半部分为左右分栏的可视化流程设计器 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增审批流程（可视化设计器）' : '编辑审批流程（可视化设计器）'"
      width="1160px"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <!-- 基础信息区：流程名称、编码、启停状态与说明 -->
        <a-row :gutter="16">
          <a-col :span="8">
            <a-form-item label="流程名称" name="name">
              <a-input v-model:value="form.name" :maxlength="128" data-testid="flow-name" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="流程编码" name="code">
              <a-input v-model:value="form.code" :maxlength="64" placeholder="字母、数字、下划线和短横线" data-testid="flow-code" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="状态" name="status">
              <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
            </a-form-item>
          </a-col>
        </a-row>
        <a-form-item label="流程说明" name="description">
          <a-input v-model:value="form.description" :maxlength="500" />
        </a-form-item>

        <!-- 可视化流程设计器：左侧画布展示“发起申请 → 审批节点 → 流程结束”链路，右侧面板编辑选中节点属性 -->
        <div class="designer" data-testid="flow-designer">
          <!-- 画布区：节点卡片支持点击选中、原生拖拽调整顺序，底部虚线按钮可追加节点 -->
          <div class="flow-canvas" data-testid="flow-canvas">
            <div class="flow-terminal">发起申请</div>
            <div class="flow-connector" />
            <template v-for="(node, index) in form.nodes" :key="node.uid">
              <div
                class="flow-node-card"
                :class="{ active: selectedIndex === index }"
                draggable="true"
                :data-testid="`flow-node-card-${index}`"
                @click="selectedIndex = index"
                @dragstart="dragIndex = index"
                @dragover.prevent
                @drop.prevent="dropNode(index)"
              >
                <div class="flow-node-head">
                  <span class="flow-node-title">{{ index + 1 }}. {{ node.name || '未命名节点' }}</span>
                  <a-tag :color="modeColor(node.mode)">{{ modeLabel(node) }}</a-tag>
                </div>
                <div class="flow-node-meta">
                  审批人：{{ approverNames(node.approvers) || '未选择' }}（{{ node.approvers.length }} 人）
                </div>
                <div v-if="node.cc.length" class="flow-node-meta">抄送：{{ approverNames(node.cc) }}</div>
                <div v-if="hasCondition(node)" class="flow-node-condition">
                  条件：{{ node.condition.field }} {{ operatorLabel(node.condition.operator) }} {{ node.condition.valueText }}
                </div>
              </div>
              <div class="flow-connector" />
            </template>
            <a-button type="dashed" block data-testid="flow-add-node" @click="addNode">+ 添加审批节点</a-button>
            <div class="flow-connector" />
            <div class="flow-terminal end">流程结束</div>
          </div>

          <!-- 节点属性面板：未选中节点时展示空状态引导，选中后可配置名称/签核方式/人员/条件并调整顺序 -->
          <div class="flow-panel" data-testid="flow-panel">
            <template v-if="selectedNode">
              <div class="panel-title">节点属性（第 {{ selectedIndex + 1 }} 节点）</div>
              <a-form layout="vertical">
                <a-form-item label="节点名称" required>
                  <a-input
                    v-model:value="selectedNode.name"
                    :maxlength="128"
                    placeholder="如：部门审批"
                    :data-testid="`flow-node-name-${selectedIndex}`"
                  />
                </a-form-item>
                <a-form-item label="签核方式">
                  <a-select v-model:value="selectedNode.mode" style="width: 100%">
                    <a-select-option value="any">或签（任一通过）</a-select-option>
                    <a-select-option value="all">会签（全部通过）</a-select-option>
                    <a-select-option value="ratio">比例通过（达到比例即通过）</a-select-option>
                  </a-select>
                </a-form-item>
                <a-form-item v-if="selectedNode.mode === 'ratio'" label="通过比例（0-1）" required>
                  <a-input-number
                    v-model:value="selectedNode.approveRatio"
                    :min="0.1"
                    :max="1"
                    :step="0.05"
                    :precision="2"
                    style="width: 100%"
                    data-testid="flow-node-ratio"
                  />
                  <div class="panel-tip">例如 0.6 表示至少 60% 的审批人通过即进入下一节点</div>
                </a-form-item>
                <a-form-item label="审批人" required>
                  <a-select
                    v-model:value="selectedNode.approvers"
                    mode="multiple"
                    placeholder="选择审批人（可多选）"
                    style="width: 100%"
                    :options="userOptions"
                    :filter-option="filterUser"
                    :data-testid="`flow-approvers-${selectedIndex}`"
                  />
                </a-form-item>
                <a-form-item label="抄送人">
                  <a-select
                    v-model:value="selectedNode.cc"
                    mode="multiple"
                    placeholder="选择抄送人（可选）"
                    style="width: 100%"
                    :options="userOptions"
                    :filter-option="filterUser"
                  />
                </a-form-item>
                <a-divider style="margin: 8px 0" />
                <a-form-item label="条件分支">
                  <a-switch
                    v-model:checked="selectedNode.conditionEnabled"
                    checked-children="启用"
                    un-checked-children="关闭"
                    data-testid="flow-condition-switch"
                  />
                  <div class="panel-tip">开启后仅当申请变量满足条件时才进入该节点，否则自动跳过</div>
                </a-form-item>
                <template v-if="selectedNode.conditionEnabled">
                  <a-form-item label="变量字段" required>
                    <a-input v-model:value="selectedNode.condition.field" placeholder="如：days" :maxlength="64" data-testid="flow-condition-field" />
                  </a-form-item>
                  <a-form-item label="运算符">
                    <a-select v-model:value="selectedNode.condition.operator" style="width: 100%" :options="operatorOptions" />
                  </a-form-item>
                  <a-form-item label="比较值（in 用逗号分隔多个值）" required>
                    <a-input v-model:value="selectedNode.condition.valueText" placeholder="如：3" data-testid="flow-condition-value" />
                  </a-form-item>
                </template>
                <div class="panel-actions">
                  <a-button size="small" :disabled="selectedIndex <= 0" @click="moveNode(selectedIndex, -1)">上移</a-button>
                  <a-button size="small" :disabled="selectedIndex >= form.nodes.length - 1" @click="moveNode(selectedIndex, 1)">下移</a-button>
                  <a-button size="small" danger @click="removeNode(selectedIndex)">删除节点</a-button>
                </div>
              </a-form>
            </template>
            <a-empty v-else description="点击左侧节点进行属性配置，拖动节点可调整顺序" />
          </div>
        </div>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createApprovalFlow,
  deleteApprovalFlow,
  getApprovalFlows,
  updateApprovalFlow,
} from '../../../api/approval';
import { getUsers } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

// 用户 store：用于校验新增/编辑/删除流程按钮的权限码。
const userStore = useUserStore();
// 权限判断辅助函数：传入权限码返回当前用户是否具备该操作权限。
const can = (code) => userStore.hasPermission(code);

// 流程列表查询中的加载标记，控制表格 loading。
const loading = ref(false);
// 当前页流程记录列表，nodesJson 字段保存节点定义 JSON 字符串。
const rows = ref([]);
// 流程列表筛选条件：keyword 匹配流程名称/编码，status 为启用状态（1 启用/0 停用）。
const query = reactive({ keyword: '', status: undefined });
// 流程列表分页配置：维护当前页、每页条数与总条数，支持切换每页条数。
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 流程启用状态选项：1 启用、0 停用，同时用于筛选下拉与弹窗单选按钮组。
// 选项由公共字典 approval_flow_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('approval_flow_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
], { valueType: 'number' });
// 条件分支运算符选项：等于/不等于/大于/大于等于/小于/小于等于/包含/属于。
const operatorOptions = [
  { value: 'eq', label: '等于 (eq)' },
  { value: 'ne', label: '不等于 (ne)' },
  { value: 'gt', label: '大于 (gt)' },
  { value: 'gte', label: '大于等于 (gte)' },
  { value: 'lt', label: '小于 (lt)' },
  { value: 'lte', label: '小于等于 (lte)' },
  { value: 'contains', label: '包含 (contains)' },
  { value: 'in', label: '属于 (in)' },
];
// 将条件运算符编码转为带中文说明的标签，未匹配时原样返回编码。
const operatorLabel = (op) => operatorOptions.find((item) => item.value === op)?.label || op;
// 生成节点的签核方式标签：会签、比例通过（按比例值换算百分比，默认 60%）或或签。
const modeLabel = (node) => {
  if (node.mode === 'all') return '会签';
  if (node.mode === 'ratio') return `比例 ${Math.round((Number(node.approveRatio) || 0.6) * 100)}%`;
  return '或签';
};
// 为签核方式分配标签颜色：会签紫色、比例通过橙色、或签蓝色，便于画布快速区分。
const modeColor = (mode) => (mode === 'all' ? 'purple' : mode === 'ratio' ? 'orange' : 'blue');

// 流程列表表格列定义：名称、编码、说明、节点标签、状态、创建时间与固定操作列。
const columns = [
  { title: '流程名称', dataIndex: 'name', key: 'name', width: 170 },
  { title: '流程编码', dataIndex: 'code', key: 'code', width: 140 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '节点', key: 'nodes', width: 260 },
  { title: '状态', key: 'status', width: 85 },
  { title: '创建时间', key: 'createTime', width: 160 },
  { title: '操作', key: 'actions', width: 130, fixed: 'right' },
];

// 新增/编辑流程弹窗状态：open 控制显隐，saving 控制确定按钮加载，mode 区分 create/edit，editingId 记录正在编辑的流程 ID。
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 流程基础信息表单实例引用，提交前用于校验流程名称与编码。
const formRef = ref();
// 可选用户列表（最多加载 200 人），用于审批人/抄送人多选框及名称回显。
const userOptions = ref([]);
// 当前在画布中选中的节点下标，右侧属性面板编辑 form.nodes[selectedIndex]。
const selectedIndex = ref(0);
// 拖拽排序时记录起始节点下标；-1 表示当前没有正在拖拽的节点。
const dragIndex = ref(-1);
// 节点临时唯一标识自增种子，仅用于 vue v-for key 与拖拽识别，不提交给后端。
let uidSeed = 1;
// 生成设计器内部使用的节点唯一标识。
const nextUid = () => `node_${uidSeed++}`;
// 创建一个空白审批节点默认值：或签、默认比例 0.6、无审批人/抄送人、关闭条件分支。
const emptyNode = () => ({
  uid: nextUid(),
  name: '',
  mode: 'any',
  approveRatio: 0.6,
  approvers: [],
  cc: [],
  conditionEnabled: false,
  condition: { field: '', operator: 'eq', valueText: '' },
});
// 流程设计器表单：包含基础字段与节点数组，默认初始化一个空节点用于编辑。
const form = reactive({ name: '', code: '', description: '', status: 1, nodes: [emptyNode()] });
// 根据当前选中下标计算选中的节点对象；下标失效时返回 null 让右侧面板展示空状态。
const selectedNode = computed(() => form.nodes[selectedIndex.value] || null);
// 流程基础表单校验规则：名称与编码必填。
const rules = {
  name: [{ required: true, message: '请输入流程名称', trigger: 'blur' }],
  code: [{ required: true, message: '请输入流程编码', trigger: 'blur' }],
};

// 审批人/抄送人下拉框本地搜索过滤：按选项 label（姓名+账号）忽略大小写包含匹配输入关键字。
function filterUser(input, option) {
  return String(option?.label || '').toLowerCase().includes(String(input || '').toLowerCase());
}
// 解析后端返回的 nodesJson 字符串为节点数组；空值、非法 JSON 或非数组统一回退为空数组避免渲染报错。
function parseNodes(json) {
  try {
    const nodes = JSON.parse(json || '[]');
    return Array.isArray(nodes) ? nodes : [];
  } catch {
    return [];
  }
}
// 将后端存储的节点结构转换为设计器编辑结构：补充临时 uid，规范化签核方式/比例/人员 ID，
// 并把 condition.value（数组/数字/布尔/字符串）还原为输入框使用的 valueText 文本。
function toDesignerNode(node) {
  let conditionEnabled = false;
  let field = '';
  let operator = 'eq';
  let valueText = '';
  // 仅当节点配置了条件字段时视为开启条件分支，避免把空条件误判为启用。
  if (node.condition && node.condition.field) {
    conditionEnabled = true;
    field = node.condition.field || '';
    operator = node.condition.operator || 'eq';
    const value = node.condition.value;
    // in 运算符的值是数组，编辑时用英文逗号拼接；其余标量值转为字符串，空值保持空串。
    if (Array.isArray(value)) valueText = value.join(',');
    else if (value === null || value === undefined) valueText = '';
    else valueText = String(value);
  }
  return {
    uid: nextUid(),
    name: node.name || '',
    mode: ['any', 'all', 'ratio'].includes(node.mode) ? node.mode : 'any',
    approveRatio: Number(node.approveRatio) || 0.6,
    approvers: Array.isArray(node.approvers) ? node.approvers.map(Number) : [],
    cc: Array.isArray(node.cc) ? node.cc.map(Number) : [],
    conditionEnabled,
    condition: { field, operator, valueText },
  };
}
// 判断节点是否配置了有效条件分支（开关开启、字段非空且比较值非空），决定画布是否展示条件摘要。
function hasCondition(node) {
  return node.conditionEnabled && node.condition.field && node.condition.valueText !== '';
}
// 将审批人/抄送人 ID 数组转换为“姓名（账号）”展示文本；用户列表未命中时回退为 “用户#ID”，多人用顿号连接。
function approverNames(ids) {
  return (ids || [])
    .map((id) => userOptions.value.find((item) => item.value === id)?.label || `用户#${id}`)
    .join('、');
}
// 将条件比较值输入文本按运算符解析为后端需要的类型：in 拆分为数组（支持中英文逗号），
// 数字字符串转 Number，true/false 转布尔，其余保持字符串。
function parseConditionValue(operator, valueText) {
  const text = String(valueText || '').trim();
  if (operator === 'in') {
    return text
      .split(/[,，]/)
      .map((item) => item.trim())
      .filter(Boolean);
  }

  if (/^-?\d+(\.\d+)?$/.test(text)) return Number(text);
  if (text === 'true') return true;
  if (text === 'false') return false;
  return text;
}
// 将设计器节点数组序列化为提交给后端的简洁结构：裁剪名称、仅比例通过节点携带 approveRatio，
// 仅在条件开启时附带解析后的 condition 对象。
function serializeNodes() {
  return form.nodes.map((node) => {
    const item = {
      name: node.name.trim(),
      mode: node.mode,
      approvers: node.approvers,
      cc: node.cc || [],
    };
    if (node.mode === 'ratio') item.approveRatio = Number(node.approveRatio) || 0.6;
    if (node.conditionEnabled) {
      item.condition = {
        field: node.condition.field.trim(),
        operator: node.condition.operator,
        value: parseConditionValue(node.condition.operator, node.condition.valueText),
      };
    }

    return item;
  });
}
// 加载可选审批人/抄送人（首屏 200 条用户）并映射为下拉选项；请求失败时置空列表避免下拉异常。
async function loadUsers() {
  try {
    const data = await getUsers({ pageIndex: 1, pageSize: 200 });
    userOptions.value = (data.items || []).map((item) => ({
      value: item.id,
      label: `${item.name}（${item.account}）`,
    }));
  } catch {
    userOptions.value = [];
  }
}
// 按筛选条件与分页参数加载审批流程列表，同步表格数据与总条数。
async function loadData() {
  loading.value = true;
  try {
    const data = await getApprovalFlows({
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
// 流程表格分页变化时更新分页参数并重新加载。
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 执行流程查询（按钮或输入框回车）：重置到第一页后加载。
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 重置流程查询条件：清空关键字与状态筛选，回到第一页重新加载。
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}
// 打开新增流程弹窗：重置为 create 模式、清空基础字段并初始化单个空节点，选中第一个节点。
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', code: '', description: '', status: 1, nodes: [emptyNode()] });
  selectedIndex.value = 0;
  modal.open = true;
}
// 打开编辑流程弹窗：解析已有 nodesJson 并还原为设计器节点；若历史数据没有节点则补一个空节点，
// 回填基础信息后默认选中第一个节点。
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  const nodes = parseNodes(record.nodesJson).map(toDesignerNode);
  Object.assign(form, {
    name: record.name,
    code: record.code,
    description: record.description || '',
    status: record.status,
    nodes: nodes.length ? nodes : [emptyNode()],
  });
  selectedIndex.value = 0;
  modal.open = true;
}
// 在节点列表末尾追加一个空审批节点，并自动选中新节点方便立即填写属性。
function addNode() {
  form.nodes.push(emptyNode());
  selectedIndex.value = form.nodes.length - 1;
}
// 删除指定节点：至少保留一个审批节点，删除后把选中下标收敛到有效范围避免越界。
function removeNode(index) {
  if (form.nodes.length <= 1) {
    message.warning('至少保留一个审批节点');
    return;
  }
  form.nodes.splice(index, 1);
  selectedIndex.value = Math.min(selectedIndex.value, form.nodes.length - 1);
}
// 将节点上移/下移一位（offset 为 -1 或 1）：越界直接忽略，移动后选中跟随该节点。
function moveNode(index, offset) {
  const target = index + offset;
  if (target < 0 || target >= form.nodes.length) return;
  const [item] = form.nodes.splice(index, 1);
  form.nodes.splice(target, 0, item);
  selectedIndex.value = target;
}
// 处理画布节点拖拽放置：把 dragstart 记录的源节点移动到目标下标位置，选中目标节点并重置拖拽状态。
function dropNode(targetIndex) {
  if (dragIndex.value < 0 || dragIndex.value === targetIndex) return;
  const [item] = form.nodes.splice(dragIndex.value, 1);
  form.nodes.splice(targetIndex, 0, item);
  selectedIndex.value = targetIndex;
  dragIndex.value = -1;
}
// 保存流程定义：先校验基础表单，再逐节点校验名称、审批人、比例通过范围及条件分支完整性；
// 通过后将节点序列化为 nodesJson，按 create/edit 模式分别调用新增或更新接口并刷新列表。
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    // 基础表单校验失败由表单自身提示，终止提交。
    return;
  }
  if (!form.nodes.length) {
    message.warning('至少添加一个审批节点');
    return;
  }
  for (const node of form.nodes) {
    if (!String(node.name || '').trim()) {
      message.warning('请填写每个节点的名称');
      return;
    }
    if (!node.approvers?.length) {
      message.warning(`节点「${node.name}」至少选择一名审批人`);
      return;
    }
    // 比例通过模式必须配置 (0, 1] 区间内的通过比例。
    if (node.mode === 'ratio' && (!(node.approveRatio > 0) || node.approveRatio > 1)) {
      message.warning(`节点「${node.name}」通过比例必须在 0 到 1 之间`);
      return;
    }
    if (node.conditionEnabled) {
      if (!String(node.condition.field || '').trim()) {
        message.warning(`节点「${node.name}」条件分支缺少变量字段`);
        return;
      }
      if (!String(node.condition.valueText || '').trim()) {
        message.warning(`节点「${node.name}」条件分支缺少比较值`);
        return;
      }
    }
  }
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    description: form.description.trim() || undefined,
    status: form.status,
    nodesJson: JSON.stringify(serializeNodes()),
  };
  modal.saving = true;
  try {
    if (modal.mode === 'create') {
      await createApprovalFlow(payload);
      message.success('新增成功');
    } else {
      await updateApprovalFlow(modal.editingId, payload);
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
// 删除审批流程：二次确认后调用删除接口并刷新流程列表。
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除审批流程「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await deleteApprovalFlow(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}

onMounted(() => {
  // 首屏并行加载流程列表与可选用户，保证画布能正确回显审批人/抄送人姓名。
  loadData();
  loadUsers();
});
</script>

<style scoped>
.designer {
  display: flex;
  gap: 16px;
  align-items: flex-start;
}
.flow-canvas {
  width: 46%;
  max-height: 460px;
  overflow: auto;
  padding: 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  background: var(--lx-canvas-bg, #fafafa);
}
.flow-panel {
  flex: 1;
  min-width: 0;
  max-height: 460px;
  overflow: auto;
  padding: 12px;
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
}
.panel-title {
  font-weight: 600;
  margin-bottom: 12px;
}
.panel-tip {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
  margin-top: 4px;
}
.panel-actions {
  display: flex;
  gap: 8px;
}
.flow-terminal {
  text-align: center;
  padding: 8px;
  border-radius: 18px;
  background: #e6f4ff;
  color: #1677ff;
  font-weight: 600;
}
.flow-terminal.end {
  background: #f6ffed;
  color: #389e0d;
}
.flow-connector {
  width: 2px;
  height: 16px;
  background: var(--lx-border, #d9d9d9);
  margin: 0 auto;
}
.flow-node-card {
  border: 1px solid var(--lx-border, #d9d9d9);
  border-radius: 8px;
  padding: 10px 12px;
  background: var(--lx-card-bg, #fff);
  cursor: pointer;
  transition: border-color 0.2s, box-shadow 0.2s;
}
.flow-node-card.active {
  border-color: var(--lx-primary, #1677ff);
  box-shadow: 0 0 0 2px rgba(22, 119, 255, 0.12);
}
.flow-node-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}
.flow-node-title {
  font-weight: 600;
}
.flow-node-meta,
.flow-node-condition {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
  margin-top: 4px;
}
.flow-node-condition {
  color: #d46b08;
}
</style>
