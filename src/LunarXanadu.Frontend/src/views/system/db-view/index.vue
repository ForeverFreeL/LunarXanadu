<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/db-view/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div data-testid="dbview-page">
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input v-model:value="query.keyword" placeholder="视图名称 / 编码" allow-clear style="width: 220px" @press-enter="handleSearch" />
          <a-select v-model:value="query.status" placeholder="状态" allow-clear style="width: 120px" :options="statusOptions" />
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
          <a-button v-if="can('system:dbview:manage')" type="primary" data-testid="dbview-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增视图
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'sqlDefinition'">
            <code class="sql-cell">{{ record.sqlDefinition }}</code>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:dbview:execute')" type="link" size="small" data-testid="dbview-preview-btn" @click="handlePreview(record)">预览</a-button>
              <a-button v-if="can('system:dbview:manage')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:dbview:manage')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增数据库视图' : '编辑数据库视图'"
      width="760px"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="视图名称" required>
              <a-input v-model:value="form.name" :maxlength="128" data-testid="dbview-name" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="视图编码" required>
              <a-input v-model:value="form.code" :maxlength="48" placeholder="字母开头，字母/数字/下划线" data-testid="dbview-code" />
            </a-form-item>
          </a-col>
        </a-row>
        <a-form-item label="查询 SQL（仅支持单条 SELECT / WITH 查询）" required>
          <a-textarea v-model:value="form.sqlDefinition" :rows="8" :maxlength="5000" placeholder="SELECT id, account, name FROM sys_user WHERE is_deleted = 0" data-testid="dbview-sql" />
        </a-form-item>
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="状态">
              <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="说明">
              <a-input v-model:value="form.description" :maxlength="500" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <a-modal v-model:open="preview.open" :title="`视图预览：${preview.viewName || ''}`" width="860px" :footer="null" destroy-on-close>
      <a-alert v-if="preview.data" type="info" show-icon :message="`共返回 ${preview.data.returnedCount} 条（最多 100 条）`" style="margin-bottom: 12px" />
      <a-table
        row-key="__rowKey"
        size="small"
        :loading="preview.loading"
        :columns="preview.columns"
        :data-source="preview.rows"
        :pagination="false"
        :scroll="{ x: 800 }"
        data-testid="dbview-preview-table"
      />
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createDbView,
  deleteDbView,
  getDbViews,
  previewDbView,
  updateDbView,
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
const columns = [
  { title: '视图名称', dataIndex: 'name', key: 'name', width: 160 },
  { title: '视图编码', dataIndex: 'code', key: 'code', width: 150 },
  { title: '查询 SQL', key: 'sqlDefinition', ellipsis: true },
  { title: '说明', dataIndex: 'description', key: 'description', width: 160, ellipsis: true },
  { title: '状态', key: 'status', width: 80 },
  { title: '创建时间', key: 'createTime', width: 160 },
  { title: '操作', key: 'actions', width: 180, fixed: 'right' },
];
// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：form（表单数据）
const form = reactive({ name: '', code: '', sqlDefinition: '', description: '', status: 1 });

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getDbViews({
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
  Object.assign(form, { name: '', code: '', sqlDefinition: '', description: '', status: 1 });
  modal.open = true;
}
// 方法说明：openEdit —— 打开编辑
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    name: record.name,
    code: record.code,
    sqlDefinition: record.sqlDefinition,
    description: record.description || '',
    status: record.status,
  });
  modal.open = true;
}
// 方法说明：handleSave —— 处理保存
async function handleSave() {
  if (!form.name.trim() || !form.code.trim() || !form.sqlDefinition.trim()) {
    message.warning('请填写视图名称、编码和查询 SQL');
    return;
  }
  modal.saving = true;
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    sqlDefinition: form.sqlDefinition.trim(),
    description: form.description.trim() || undefined,
    status: form.status,
  };
  try {
    if (modal.mode === 'create') {
      await createDbView(payload);
      message.success('新增成功');
    } else {
      await updateDbView(modal.editingId, payload);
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
    title: `确认删除数据库视图「${record.name}」？删除后将同时移除数据库中的视图。`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await deleteDbView(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}
// 响应式状态/监听：preview（预览）
const preview = reactive({ open: false, loading: false, viewName: '', data: null, columns: [], rows: [] });
// 方法说明：handlePreview —— 处理预览
async function handlePreview(record) {
  preview.open = true;
  preview.loading = true;
  preview.viewName = `view_${record.code}`;
  preview.data = null;
  preview.columns = [];
  preview.rows = [];
  try {
    const data = await previewDbView(record.id);
    preview.data = data;
    preview.viewName = data.viewName;
    preview.columns = (data.columns || []).map((name) => ({ title: name, dataIndex: name, key: name }));
    preview.rows = (data.rows || []).map((row, index) => ({ ...row, __rowKey: index }));
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    preview.loading = false;
  }
}

onMounted(loadData);
</script>

<style scoped>
.sql-cell {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
}
</style>
