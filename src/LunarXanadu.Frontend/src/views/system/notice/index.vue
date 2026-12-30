<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/notice/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="公告标题 / 内容"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.type"
            placeholder="公告类型"
            allow-clear
            style="width: 130px"
            :options="typeOptions"
          />
          <a-select
            v-model:value="query.status"
            placeholder="发布状态"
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
        <div>
          <a-button
            v-if="can('system:notice:create')"
            type="primary"
            data-testid="notice-create"
            @click="openCreate"
          >
            <template #icon><PlusOutlined /></template>
            新增公告
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1150 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'title'">
            <span class="notice-title">{{ record.title }}</span>
            <a-tag v-if="record.isPinned" color="orange" style="margin-left: 6px">置顶</a-tag>
          </template>
          <template v-else-if="column.key === 'type'">
            <a-tag :color="record.type === 2 ? 'purple' : 'blue'">
              {{ record.type === 2 ? '公告' : '通知' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="statusColor(record.status)">{{ statusLabel(record.status) }}</a-tag>
          </template>
          <template v-else-if="column.key === 'publishTime'">
            {{ formatTime(record.publishTime) }}
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button
                v-if="can('system:notice:update') && record.status !== 1"
                type="link"
                size="small"
                @click="openEdit(record)"
              >
                编辑
              </a-button>
              <a-button
                v-if="can('system:notice:publish') && record.status !== 1"
                type="link"
                size="small"
                @click="handlePublish(record)"
              >
                发布
              </a-button>
              <a-button
                v-if="can('system:notice:publish') && record.status === 1"
                type="link"
                size="small"
                @click="handleClose(record)"
              >
                关闭
              </a-button>
              <a-button
                v-if="can('system:notice:delete')"
                type="link"
                size="small"
                danger
                @click="handleDelete(record)"
              >
                删除
              </a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增公告' : '编辑公告'"
      :confirm-loading="modal.saving"
      :width="640"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="16">
            <a-form-item label="公告标题" name="title">
              <a-input v-model:value="form.title" :maxlength="128" placeholder="请输入公告标题" data-testid="notice-title" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="类型" name="type">
              <a-select v-model:value="form.type" :options="typeOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="公告内容" name="content">
              <a-textarea
                v-model:value="form.content"
                :rows="6"
                :maxlength="4000"
                show-count
                placeholder="请输入公告内容"
                data-testid="notice-content"
              />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="是否置顶" name="isPinned">
              <a-switch v-model:checked="form.isPinned" />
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
  closeNotice,
  createNotice,
  deleteNotice,
  getNotices,
  publishNotice,
  updateNotice,
} from '../../../api/realtime';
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
const query = reactive({ keyword: '', type: undefined, status: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

const typeOptions = [
  { value: 1, label: '通知' },
  { value: 2, label: '公告' },
];
const statusOptions = [
  { value: 0, label: '草稿' },
  { value: 1, label: '已发布' },
  { value: 2, label: '已关闭' },
];

// 方法说明：statusLabel —— 状态标签
function statusLabel(status) {
  return { 0: '草稿', 1: '已发布', 2: '已关闭' }[status] || '未知';
}
// 方法说明：statusColor —— 状态颜色
function statusColor(status) {
  return { 0: 'default', 1: 'green', 2: 'red' }[status] || 'default';
}

const columns = [
  { title: '公告标题', dataIndex: 'title', key: 'title', width: 250, ellipsis: true },
  { title: '类型', dataIndex: 'type', key: 'type', width: 90 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 100 },
  { title: '内容', dataIndex: 'content', key: 'content', ellipsis: true },
  { title: '发布人', dataIndex: 'publishBy', key: 'publishBy', width: 110 },
  { title: '发布时间', dataIndex: 'publishTime', key: 'publishTime', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 210, fixed: 'right' },
];

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 方法说明：emptyForm —— empty 表单数据
const emptyForm = () => ({ title: '', type: 1, content: '', isPinned: false });
// 响应式状态/监听：form（表单数据）
const form = reactive(emptyForm());
const rules = {
  title: [{ required: true, message: '请输入公告标题', trigger: 'blur' }],
  content: [{ required: true, message: '请输入公告内容', trigger: 'blur' }],
};

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getNotices({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      type: query.type ?? undefined,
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
  query.type = undefined;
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
    title: record.title,
    type: record.type,
    content: record.content || '',
    isPinned: !!record.isPinned,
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
    title: form.title.trim(),
    type: form.type,
    content: form.content.trim(),
    isPinned: form.isPinned,
  };
  try {
    if (modal.mode === 'create') {
      await createNotice(payload);
      message.success('新增成功');
    } else {
      await updateNotice(modal.editingId, payload);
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

// 方法说明：handlePublish —— 处理发布
async function handlePublish(record) {
  try {
    await publishNotice(record.id);
    message.success('发布成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 方法说明：handleClose —— 处理关闭
async function handleClose(record) {
  try {
    await closeNotice(record.id);
    message.success('已关闭');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 方法说明：handleDelete —— 处理删除
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除公告「${record.title}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteNotice(record.id);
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

<style scoped>
.notice-title {
  font-weight: 500;
}
</style>
