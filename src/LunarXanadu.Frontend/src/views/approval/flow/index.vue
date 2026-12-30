<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/approval/flow/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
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
        <div>
          <a-button v-if="can('approval:flow:create')" type="primary" data-testid="flow-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增流程
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1000 }"
        @change="handleTableChange"
      >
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
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增审批流程（可视化设计器）' : '编辑审批流程（可视化设计器）'"
      width="1080px"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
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

        <div class="designer" data-testid="flow-designer">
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
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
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

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', status: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
];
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
// 方法说明：operatorLabel —— operator 标签
const operatorLabel = (op) => operatorOptions.find((item) => item.value === op)?.label || op;
// 方法说明：modeLabel —— 模式标签
const modeLabel = (node) => {
  if (node.mode === 'all') return '会签';
  if (node.mode === 'ratio') return `比例 ${Math.round((Number(node.approveRatio) || 0.6) * 100)}%`;
  return '或签';
};
// 方法说明：modeColor —— 模式颜色
const modeColor = (mode) => (mode === 'all' ? 'purple' : mode === 'ratio' ? 'orange' : 'blue');

const columns = [
  { title: '流程名称', dataIndex: 'name', key: 'name', width: 170 },
  { title: '流程编码', dataIndex: 'code', key: 'code', width: 140 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '节点', key: 'nodes', width: 260 },
  { title: '状态', key: 'status', width: 85 },
  { title: '创建时间', key: 'createTime', width: 160 },
  { title: '操作', key: 'actions', width: 130, fixed: 'right' },
];

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 响应式状态/监听：userOptions（用户选项列表）
const userOptions = ref([]);
// 响应式状态/监听：selectedIndex
const selectedIndex = ref(0);
// 响应式状态/监听：dragIndex
const dragIndex = ref(-1);
let uidSeed = 1;
// 方法说明：nextUid —— nextUid 的业务/交互处理
const nextUid = () => `node_${uidSeed++}`;
// 方法说明：emptyNode —— empty 节点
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
// 响应式状态/监听：form（表单数据）
const form = reactive({ name: '', code: '', description: '', status: 1, nodes: [emptyNode()] });
// 响应式状态/监听：selectedNode（selected 节点）
const selectedNode = computed(() => form.nodes[selectedIndex.value] || null);
const rules = {
  name: [{ required: true, message: '请输入流程名称', trigger: 'blur' }],
  code: [{ required: true, message: '请输入流程编码', trigger: 'blur' }],
};

// 方法说明：filterUser —— 过滤器用户
function filterUser(input, option) {
  return String(option?.label || '').toLowerCase().includes(String(input || '').toLowerCase());
}
// 方法说明：parseNodes —— 解析 Nodes
function parseNodes(json) {
  try {
    const nodes = JSON.parse(json || '[]');
    return Array.isArray(nodes) ? nodes : [];
  } catch {
    return [];
  }
}
// 方法说明：toDesignerNode —— 转 Designer 节点
function toDesignerNode(node) {
  let conditionEnabled = false;
  let field = '';
  let operator = 'eq';
  let valueText = '';
  if (node.condition && node.condition.field) {
    conditionEnabled = true;
    field = node.condition.field || '';
    operator = node.condition.operator || 'eq';
    const value = node.condition.value;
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
// 方法说明：hasCondition —— hasCondition 的业务/交互处理
function hasCondition(node) {
  return node.conditionEnabled && node.condition.field && node.condition.valueText !== '';
}
// 方法说明：approverNames —— approverNames 的业务/交互处理
function approverNames(ids) {
  return (ids || [])
    .map((id) => userOptions.value.find((item) => item.value === id)?.label || `用户#${id}`)
    .join('、');
}
// 方法说明：parseConditionValue —— 解析 Condition 值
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
// 方法说明：serializeNodes —— serializeNodes 的业务/交互处理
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
// 方法说明：loadUsers —— 加载用户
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
// 方法说明：loadData —— 加载数据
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
// 方法说明：openCreate —— 打开创建
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', code: '', description: '', status: 1, nodes: [emptyNode()] });
  selectedIndex.value = 0;
  modal.open = true;
}
// 方法说明：openEdit —— 打开编辑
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
// 方法说明：addNode —— 新增节点
function addNode() {
  form.nodes.push(emptyNode());
  selectedIndex.value = form.nodes.length - 1;
}
// 方法说明：removeNode —— 移除节点
function removeNode(index) {
  if (form.nodes.length <= 1) {
    message.warning('至少保留一个审批节点');
    return;
  }
  form.nodes.splice(index, 1);
  selectedIndex.value = Math.min(selectedIndex.value, form.nodes.length - 1);
}
// 方法说明：moveNode —— move 节点
function moveNode(index, offset) {
  const target = index + offset;
  if (target < 0 || target >= form.nodes.length) return;
  const [item] = form.nodes.splice(index, 1);
  form.nodes.splice(target, 0, item);
  selectedIndex.value = target;
}
// 方法说明：dropNode —— drop 节点
function dropNode(targetIndex) {
  if (dragIndex.value < 0 || dragIndex.value === targetIndex) return;
  const [item] = form.nodes.splice(dragIndex.value, 1);
  form.nodes.splice(targetIndex, 0, item);
  selectedIndex.value = targetIndex;
  dragIndex.value = -1;
}
// 方法说明：handleSave —— 处理保存
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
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
// 方法说明：handleDelete —— 处理删除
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
