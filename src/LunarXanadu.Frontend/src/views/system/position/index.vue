<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/position/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="职位名称 / 编码"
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
          <a-button v-if="can('system:position:create')" type="primary" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增职位
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:position:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:position:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增职位' : '编辑职位'"
      :confirm-loading="modal.saving"
      :width="520"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="职位名称" name="name">
              <a-input v-model:value="form.name" placeholder="例如 系统管理员" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="职位编码" name="code">
              <a-input v-model:value="form.code" placeholder="例如 admin" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="排序" name="sort">
              <a-input-number v-model:value="form.sort" :min="0" style="width: 100%" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-textarea v-model:value="form.remark" :rows="3" :maxlength="512" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createPosition,
  deletePosition,
  getPositions,
  updatePosition,
} from '../../../api/system';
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
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];
const columns = [
  { title: '职位名称', dataIndex: 'name', key: 'name', width: 180 },
  { title: '职位编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 80 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 90 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 130, fixed: 'right' },
];

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 方法说明：emptyForm —— empty 表单数据
const emptyForm = () => ({ name: '', code: '', sort: 0, status: 1, remark: '' });
// 响应式状态/监听：form（表单数据）
const form = reactive(emptyForm());
const rules = {
  name: [{ required: true, message: '请输入职位名称' }],
  code: [
    { required: true, message: '请输入职位编码' },
    { pattern: /^[a-zA-Z0-9_:-]{2,64}$/, message: '2-64 位字母、数字、下划线、冒号或短横线' },
  ],
};

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getPositions({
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
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 方法说明：openEdit —— 打开编辑
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    name: record.name || '',
    code: record.code || '',
    sort: record.sort ?? 0,
    status: record.status ?? 1,
    remark: record.remark || '',
  });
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
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    sort: form.sort || 0,
    status: form.status,
    remark: form.remark?.trim() || null,
  };
  try {
    if (modal.mode === 'create') {
      await createPosition(payload);
      message.success('新增成功');
    } else {
      await updatePosition(modal.editingId, payload);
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
    title: `确认删除职位「${record.name}」？`,
    content: '已分配给用户的职位不能删除。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deletePosition(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

onMounted(loadData);
</script>
