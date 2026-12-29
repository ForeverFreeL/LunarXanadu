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
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', type: undefined, status: undefined });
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

function statusLabel(status) {
  return { 0: '草稿', 1: '已发布', 2: '已关闭' }[status] || '未知';
}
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

const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const formRef = ref();
const emptyForm = () => ({ title: '', type: 1, content: '', isPinned: false });
const form = reactive(emptyForm());
const rules = {
  title: [{ required: true, message: '请输入公告标题', trigger: 'blur' }],
  content: [{ required: true, message: '请输入公告内容', trigger: 'blur' }],
};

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
  query.type = undefined;
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  modal.open = true;
}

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

async function handlePublish(record) {
  try {
    await publishNotice(record.id);
    message.success('发布成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

async function handleClose(record) {
  try {
    await closeNotice(record.id);
    message.success('已关闭');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}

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
