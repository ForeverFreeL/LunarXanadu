<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/api-key/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false" title="开放平台 API Key" data-testid="apikey-page">
      <a-alert
        type="info"
        show-icon
        message="开放接口通过 API Key + HMAC-SHA256 签名鉴权，可调用 /api/open/* 接口（如 /api/open/ping、/api/open/summary、/api/open/notices）。"
      >
        <template #description>
          <div class="sign-tip">
            请求头：X-Api-Key、X-Timestamp（Unix 秒，±300 秒内有效）、X-Nonce（防重放）、X-Signature<br />
            待签名串（换行分隔）：METHOD + "\n" + pathAndQuery + "\n" + timestamp + "\n" + nonce + "\n" +
            sha256Hex(body)；使用 SecretKey 做 HMAC-SHA256 并输出小写十六进制。
          </div>
        </template>
      </a-alert>

      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="名称 / AccessKey"
            allow-clear
            style="width: 220px"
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
          <a-button v-if="can('system:apikey:manage')" type="primary" data-testid="apikey-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增 API Key
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1100 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'expireTime'">{{ record.expireTime ? formatTime(record.expireTime) : '永不' }}</template>
          <template v-else-if="column.key === 'lastUsedTime'">{{ formatTime(record.lastUsedTime) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:apikey:manage')" type="link" size="small" @click="handleResetSecret(record)">重置密钥</a-button>
              <a-button v-if="can('system:apikey:manage')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:apikey:manage')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增 API Key' : '编辑 API Key'"
      :confirm-loading="modal.saving"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form layout="vertical">
        <a-form-item label="名称" required>
          <a-input v-model:value="form.name" :maxlength="64" data-testid="apikey-name" />
        </a-form-item>
        <a-form-item label="过期时间（可选，格式 2027-12-31T23:59:59）">
          <a-input v-model:value="form.expireTime" placeholder="留空表示永不过期" />
        </a-form-item>
        <a-form-item v-if="modal.mode === 'edit'" label="状态">
          <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
        </a-form-item>
        <a-form-item label="备注">
          <a-textarea v-model:value="form.remark" :rows="2" :maxlength="256" />
        </a-form-item>
      </a-form>
    </a-modal>

    <a-modal v-model:open="secretModal.open" title="API Key 密钥（仅展示一次）" :footer="null" destroy-on-close>
      <div data-testid="apikey-secret-modal">
        <a-alert type="warning" show-icon :message="secretModal.data?.message || '请妥善保存密钥'" style="margin-bottom: 12px" />
        <a-descriptions :column="1" bordered size="small">
          <a-descriptions-item label="名称">{{ secretModal.data?.name }}</a-descriptions-item>
          <a-descriptions-item label="AccessKey">
            <code data-testid="apikey-access-key">{{ secretModal.data?.accessKey }}</code>
          </a-descriptions-item>
          <a-descriptions-item label="SecretKey">
            <code data-testid="apikey-secret-key">{{ secretModal.data?.secretKey }}</code>
          </a-descriptions-item>
        </a-descriptions>
        <div style="margin-top: 16px; text-align: right">
          <a-button type="primary" data-testid="apikey-secret-close" @click="secretModal.open = false">我已保存</a-button>
        </div>
      </div>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createApiKey,
  deleteApiKey,
  getApiKeys,
  resetApiKeySecret,
  updateApiKey,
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
  { title: '名称', dataIndex: 'name', key: 'name', width: 150 },
  { title: 'AccessKey', dataIndex: 'accessKey', key: 'accessKey', width: 210 },
  { title: 'SecretKey', dataIndex: 'secretKeyMasked', key: 'secretKeyMasked', width: 140 },
  { title: '状态', key: 'status', width: 80 },
  { title: '过期时间', key: 'expireTime', width: 160 },
  { title: '最近使用', key: 'lastUsedTime', width: 160 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', key: 'createTime', width: 160 },
  { title: '操作', key: 'actions', width: 200, fixed: 'right' },
];

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：form（表单数据）
const form = reactive({ name: '', expireTime: '', status: 1, remark: '' });
// 响应式状态/监听：secretModal（凭证弹窗状态）
const secretModal = reactive({ open: false, data: null });

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getApiKeys({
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
  Object.assign(form, { name: '', expireTime: '', status: 1, remark: '' });
  modal.open = true;
}
// 方法说明：openEdit —— 打开编辑
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    name: record.name,
    expireTime: record.expireTime || '',
    status: record.status,
    remark: record.remark || '',
  });
  modal.open = true;
}
// 方法说明：handleSave —— 处理保存
async function handleSave() {
  if (!form.name.trim()) {
    message.warning('请输入名称');
    return;
  }
  let expireTime = form.expireTime.trim() || undefined;
  if (expireTime && Number.isNaN(Date.parse(expireTime))) {
    message.warning('过期时间格式不正确');
    return;
  }
  modal.saving = true;
  try {
    if (modal.mode === 'create') {
      const data = await createApiKey({ name: form.name.trim(), expireTime, remark: form.remark.trim() || undefined });
      message.success('创建成功');
      modal.open = false;
      secretModal.data = data;
      secretModal.open = true;
    } else {
      await updateApiKey(modal.editingId, {
        name: form.name.trim(),
        status: form.status,
        expireTime,
        remark: form.remark.trim() || undefined,
      });
      message.success('修改成功');
      modal.open = false;
    }
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    modal.saving = false;
  }
}
// 方法说明：handleResetSecret —— 处理重置凭证
function handleResetSecret(record) {
  Modal.confirm({
    title: `确认重置「${record.name}」的 SecretKey？旧密钥将立即失效。`,
    okText: '重置',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        const data = await resetApiKeySecret(record.id);
        message.success('密钥已重置');
        secretModal.data = data;
        secretModal.open = true;
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}
// 方法说明：handleDelete —— 处理删除
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除 API Key「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await deleteApiKey(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}

onMounted(loadData);
</script>

<style scoped>
.sign-tip {
  font-size: 12px;
  line-height: 1.8;
  word-break: break-all;
}
</style>
