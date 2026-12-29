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
          <template v-if="column.key === 'nodes'">{{ nodeCount(record.nodesJson) }} 个节点</template>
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
      :title="modal.mode === 'create' ? '新增审批流程' : '编辑审批流程'"
      width="860px"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="流程名称" name="name">
              <a-input v-model:value="form.name" :maxlength="128" data-testid="flow-name" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="流程编码" name="code">
              <a-input v-model:value="form.code" :maxlength="64" placeholder="仅字母、数字、下划线和短横线" data-testid="flow-code" />
            </a-form-item>
          </a-col>
        </a-row>
        <a-form-item label="流程说明" name="description">
          <a-input v-model:value="form.description" :maxlength="500" />
        </a-form-item>
        <a-form-item label="状态" name="status">
          <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
        </a-form-item>
        <a-form-item label="审批节点" required>
          <div v-for="(node, index) in form.nodes" :key="index" class="node-row">
            <div class="node-index">节点 {{ index + 1 }}</div>
            <a-row :gutter="12">
              <a-col :span="8">
                <a-input v-model:value="node.name" placeholder="节点名称" :maxlength="128" :data-testid="`flow-node-name-${index}`" />
              </a-col>
              <a-col :span="5">
                <a-select v-model:value="node.mode" style="width: 100%">
                  <a-select-option value="any">或签</a-select-option>
                  <a-select-option value="all">会签</a-select-option>
                </a-select>
              </a-col>
              <a-col :span="11">
                <a-select
                  v-model:value="node.approvers"
                  mode="multiple"
                  placeholder="选择审批人（可多选）"
                  style="width: 100%"
                  :options="userOptions"
                  :filter-option="filterUser"
                  :data-testid="`flow-approvers-${index}`"
                />
              </a-col>
              <a-col :span="24" style="margin-top: 8px">
                <a-select
                  v-model:value="node.cc"
                  mode="multiple"
                  placeholder="抄送人（可选）"
                  style="width: 100%"
                  :options="userOptions"
                  :filter-option="filterUser"
                />
              </a-col>
            </a-row>
            <a-button type="link" danger size="small" class="node-remove" @click="removeNode(index)">删除节点</a-button>
          </div>
          <a-button type="dashed" block @click="addNode">+ 添加审批节点</a-button>
        </a-form-item>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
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
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', status: undefined });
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
const columns = [
  { title: '流程名称', dataIndex: 'name', key: 'name', width: 180 },
  { title: '流程编码', dataIndex: 'code', key: 'code', width: 150 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '节点', key: 'nodes', width: 100 },
  { title: '状态', key: 'status', width: 90 },
  { title: '创建时间', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 150, fixed: 'right' },
];

const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const formRef = ref();
const userOptions = ref([]);
const emptyNode = () => ({ name: '', mode: 'any', approvers: [], cc: [] });
const form = reactive({ name: '', code: '', description: '', status: 1, nodes: [emptyNode()] });
const rules = {
  name: [{ required: true, message: '请输入流程名称', trigger: 'blur' }],
  code: [{ required: true, message: '请输入流程编码', trigger: 'blur' }],
};

function filterUser(input, option) {
  return String(option?.label || '').toLowerCase().includes(String(input || '').toLowerCase());
}
function nodeCount(json) {
  try {
    return (JSON.parse(json || '[]') || []).length;
  } catch {
    return 0;
  }
}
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
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
function handleSearch() {
  pagination.current = 1;
  loadData();
}
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}
function parseNodes(json) {
  try {
    const nodes = JSON.parse(json || '[]');
    if (!Array.isArray(nodes)) return [emptyNode()];
    const parsed = nodes.map((node) => ({
      name: node.name || '',
      mode: node.mode === 'all' ? 'all' : 'any',
      approvers: Array.isArray(node.approvers) ? node.approvers.map(Number) : [],
      cc: Array.isArray(node.cc) ? node.cc.map(Number) : [],
    }));
    return parsed.length ? parsed : [emptyNode()];
  } catch {
    return [emptyNode()];
  }
}
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', code: '', description: '', status: 1, nodes: [emptyNode()] });
  modal.open = true;
}
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    name: record.name,
    code: record.code,
    description: record.description || '',
    status: record.status,
    nodes: parseNodes(record.nodesJson),
  });
  modal.open = true;
}
function addNode() {
  form.nodes.push(emptyNode());
}
function removeNode(index) {
  if (form.nodes.length <= 1) {
    message.warning('至少保留一个审批节点');
    return;
  }
  form.nodes.splice(index, 1);
}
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
      message.warning('请填写节点名称');
      return;
    }
    if (!node.approvers?.length) {
      message.warning(`节点「${node.name}」至少选择一名审批人`);
      return;
    }
  }
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    description: form.description.trim() || undefined,
    status: form.status,
    nodesJson: JSON.stringify(
      form.nodes.map((node) => ({
        name: node.name.trim(),
        mode: node.mode,
        approvers: node.approvers,
        cc: node.cc || [],
      })),
    ),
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
.node-row {
  border: 1px solid var(--lx-border, #f0f0f0);
  border-radius: 8px;
  padding: 12px;
  margin-bottom: 12px;
  position: relative;
}
.node-index {
  font-weight: 600;
  margin-bottom: 8px;
}
.node-remove {
  padding-left: 0;
  margin-top: 4px;
}
</style>
