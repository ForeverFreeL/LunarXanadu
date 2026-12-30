<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/email-template/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="模板编码 / 名称 / 主题"
            allow-clear
            style="width: 230px"
            @press-enter="handleSearch"
          />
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
          <a-button v-if="can('system:email-template:create')" type="primary" data-testid="template-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增模板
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
          <template v-if="column.key === 'isHtml'">
            <a-tag :color="record.isHtml ? 'purple' : 'blue'">{{ record.isHtml ? 'HTML' : '文本' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:email-template:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:email:send')" type="link" size="small" @click="openSend(record)">发送测试</a-button>
              <a-button v-if="can('system:email-template:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增邮件模板' : '编辑邮件模板'"
      :confirm-loading="modal.saving"
      :width="680"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="模板编码" name="code">
              <a-input v-model:value="form.code" :maxlength="64" placeholder="例如 welcome_user" data-testid="template-code" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="模板名称" name="name">
              <a-input v-model:value="form.name" :maxlength="128" placeholder="例如 用户欢迎邮件" data-testid="template-name" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="邮件主题" name="subject">
              <a-input v-model:value="form.subject" :maxlength="256" placeholder="支持 {{变量名}} 占位符" data-testid="template-subject" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="邮件正文" name="body">
              <a-textarea
                v-model:value="form.body"
                :rows="6"
                :maxlength="4000"
                show-count
                placeholder="支持 {{变量名}} 占位符"
                data-testid="template-body"
              />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="HTML 格式" name="isHtml">
              <a-switch v-model:checked="form.isHtml" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="8">
            <a-form-item label="备注" name="remark">
              <a-input v-model:value="form.remark" :maxlength="256" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <a-modal
      v-model:open="sendModal.open"
      title="发送测试邮件"
      :confirm-loading="sendModal.saving"
      :width="580"
      destroy-on-close
      @ok="handleSendTest"
    >
      <a-form layout="vertical">
        <a-form-item label="模板编码">
          <a-input :value="sendModal.code" disabled />
        </a-form-item>
        <a-form-item label="收件人邮箱">
          <a-input v-model:value="sendModal.to" placeholder="例如 user@example.com" data-testid="template-send-to" />
        </a-form-item>
        <a-form-item label="变量（JSON）">
          <a-textarea
            v-model:value="sendModal.variablesText"
            :rows="4"
            placeholder='{"name":"测试用户"}'
            data-testid="template-variables"
          />
        </a-form-item>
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
  createEmailTemplate,
  deleteEmailTemplate,
  getEmailTemplates,
  sendTemplateEmail,
  updateEmailTemplate,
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
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];
const columns = [
  { title: '模板编码', dataIndex: 'code', key: 'code', width: 170 },
  { title: '模板名称', dataIndex: 'name', key: 'name', width: 170 },
  { title: '邮件主题', dataIndex: 'subject', key: 'subject', width: 230, ellipsis: true },
  { title: '格式', dataIndex: 'isHtml', key: 'isHtml', width: 85 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 200, fixed: 'right' },
];

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 方法说明：emptyForm —— empty 表单数据
const emptyForm = () => ({ code: '', name: '', subject: '', body: '', isHtml: false, status: 1, remark: '' });
// 响应式状态/监听：form（表单数据）
const form = reactive(emptyForm());
const rules = {
  code: [
    { required: true, message: '请输入模板编码', trigger: 'blur' },
    { pattern: /^[a-zA-Z0-9_-]{2,64}$/, message: '仅支持字母、数字、下划线和中划线，长度 2-64', trigger: 'blur' },
  ],
  name: [{ required: true, message: '请输入模板名称', trigger: 'blur' }],
  subject: [{ required: true, message: '请输入邮件主题', trigger: 'blur' }],
  body: [{ required: true, message: '请输入邮件正文', trigger: 'blur' }],
};

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getEmailTemplates({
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
    code: record.code,
    name: record.name,
    subject: record.subject,
    body: record.body,
    isHtml: !!record.isHtml,
    status: record.status,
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
    code: form.code.trim(),
    name: form.name.trim(),
    subject: form.subject.trim(),
    body: form.body.trim(),
    isHtml: form.isHtml,
    status: form.status,
    remark: form.remark.trim() || undefined,
  };
  try {
    if (modal.mode === 'create') {
      await createEmailTemplate(payload);
      message.success('新增成功');
    } else {
      await updateEmailTemplate(modal.editingId, payload);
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
    title: `确认删除模板「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteEmailTemplate(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 响应式状态/监听：sendModal（发送弹窗状态）
const sendModal = reactive({ open: false, saving: false, code: '', to: '', variablesText: '{"name":"测试用户"}' });
// 方法说明：openSend —— 打开发送
function openSend(record) {
  sendModal.code = record.code;
  sendModal.to = '';
  sendModal.variablesText = '{"name":"测试用户"}';
  sendModal.open = true;
}

// 方法说明：handleSendTest —— 处理发送测试
async function handleSendTest() {
  if (!sendModal.to.trim()) {
    message.warning('请输入收件人邮箱');
    return;
  }
  let variables;
  try {
    variables = sendModal.variablesText.trim() ? JSON.parse(sendModal.variablesText) : {};
  } catch {
    message.error('变量不是合法的 JSON');
    return;
  }
  sendModal.saving = true;
  try {
    await sendTemplateEmail({
      templateCode: sendModal.code,
      to: sendModal.to.trim(),
      variables,
    });
    message.success('发送成功');
    sendModal.open = false;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    sendModal.saving = false;
  }
}

onMounted(loadData);
</script>
