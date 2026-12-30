<!--
  页面说明：数据库视图管理页（system/db-view）。
  对应后端：DbViewsController（接口封装在 src/api/operations 的 getDbViews/createDbView/updateDbView/deleteDbView/previewDbView）。
  核心流程：维护以单条 SELECT / WITH 查询定义的数据库视图，支持按名称/编码与状态分页筛选、新增视图（后端校验 SQL
  并同步创建数据库视图）、编辑、删除（同时移除数据库视图），以及按视图 id 预览最多 100 条查询结果。
-->
<template>
  <div data-testid="dbview-page">
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按视图名称/编码与状态筛选；新增视图按钮位于表格工具栏左侧并受 system:dbview:manage 权限控制 -->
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
      </div>

      <!-- 视图列表：展示视图名称/编码/SQL 定义/说明/状态/创建时间，操作列按权限提供预览、编辑、删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:dbview:manage')" type="primary" data-testid="dbview-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增视图
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <!-- 状态列：1 启用、0 停用 -->
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'sqlDefinition'">
            <code class="sql-cell">{{ record.sqlDefinition }}</code>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <!-- 操作列：预览需执行权限 system:dbview:execute，编辑/删除需管理权限 system:dbview:manage -->
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:dbview:execute')" type="link" size="small" data-testid="dbview-preview-btn" @click="handlePreview(record)">预览</a-button>
              <a-button v-if="can('system:dbview:manage')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:dbview:manage')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 新增/编辑数据库视图弹窗：宽度加宽至 1160px 并使用响应式栅格，填写视图名称、编码、状态、说明与单条 SELECT/WITH 查询 SQL -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增数据库视图' : '编辑数据库视图'"
      :width="1160"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="视图名称" required>
              <a-input v-model:value="form.name" :maxlength="128" data-testid="dbview-name" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="视图编码" required>
              <a-input v-model:value="form.code" :maxlength="48" placeholder="字母开头，字母/数字/下划线" data-testid="dbview-code" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态">
              <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="说明">
              <a-input v-model:value="form.description" :maxlength="500" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="查询 SQL（仅支持单条 SELECT / WITH 查询）" required>
              <a-textarea v-model:value="form.sqlDefinition" :rows="8" :maxlength="5000" placeholder="SELECT id, account, name FROM sys_user WHERE is_deleted = 0" data-testid="dbview-sql" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 视图预览弹窗：宽度加宽至 1160px，动态列渲染后端返回的查询结果，最多展示 100 条 -->
    <a-modal v-model:open="preview.open" :title="`视图预览：${preview.viewName || ''}`" width="1160px" :footer="null" destroy-on-close
      wrap-class-name="lx-form-modal"
    >
      <a-alert v-if="preview.data" type="info" show-icon :message="`共返回 ${preview.data.returnedCount} 条（最多 100 条）`" style="margin-bottom: 12px" />
      <app-data-table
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
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断工具：按权限码判断当前用户能否新增/编辑/删除（manage）或预览执行（execute）
const can = (code) => userStore.hasPermission(code);

// 视图列表加载中标志
const loading = ref(false);
// 当前页数据库视图列表数据
const rows = ref([]);
// 视图筛选条件：keyword 匹配视图名称/编码，status 为 1 启用 / 0 停用
const query = reactive({ keyword: '', status: undefined });
// 视图列表分页配置：页码、每页条数与后端返回总数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 视图启用状态选项，对应后端 status 字段
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
], { valueType: 'number' });
// 视图列表表头定义：SQL 定义列以等宽代码样式省略展示
const columns = [
  { title: '视图名称', dataIndex: 'name', key: 'name', width: 160 },
  { title: '视图编码', dataIndex: 'code', key: 'code', width: 150 },
  { title: '查询 SQL', key: 'sqlDefinition', ellipsis: true },
  { title: '说明', dataIndex: 'description', key: 'description', width: 160, ellipsis: true },
  { title: '状态', key: 'status', width: 80 },
  { title: '创建时间', key: 'createTime', width: 160 },
  { title: '操作', key: 'actions', width: 180, fixed: 'right' },
];
// 新增/编辑弹窗状态：open 控制显隐，saving 控制确定按钮 loading，mode 区分 create/edit，editingId 为编辑目标 id
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 视图表单数据：name 名称、code 编码、sqlDefinition 查询 SQL、description 说明、status 状态
const form = reactive({ name: '', code: '', sqlDefinition: '', description: '', status: 1 });

// 分页加载数据库视图列表，携带当前筛选条件并更新总条数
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
// 表格分页变化回调：同步页码/每页条数并重新加载列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 点击查询或回车触发：回到第一页按筛选条件查询
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 重置筛选条件：清空名称/编码关键字与状态，回到第一页重新查询
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}
// 打开新增视图弹窗：重置表单为默认启用状态
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', code: '', sqlDefinition: '', description: '', status: 1 });
  modal.open = true;
}
// 打开编辑视图弹窗：回填当前视图的名称、编码、SQL、说明与状态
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
// 保存视图定义：前端先做必填校验，后端负责校验 SQL 仅为单条 SELECT/WITH 并创建或更新数据库中的视图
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
// 删除数据库视图：确认后调用删除接口（后端会同步 DROP 数据库视图）并刷新列表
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
// 预览弹窗状态：viewName 为数据库视图名，data 为接口原始响应，columns/rows 为表格渲染数据
const preview = reactive({ open: false, loading: false, viewName: '', data: null, columns: [], rows: [] });
// 打开预览弹窗并请求视图数据：先清空上次结果，再按后端返回的列名动态生成表格列，行数据补充 __rowKey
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

// 页面首次挂载时加载第一页视图列表
onMounted(loadData);
</script>

<style scoped>
.sql-cell {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
}
</style>
