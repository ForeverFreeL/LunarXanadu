<!--
  页面说明：开放平台 API Key 管理页（system/api-key）。
  对应后端：ApiKeysController 与 OpenApiController，前端调用封装在 src/api/operations。
  核心流程：按名称/AccessKey 关键字和启用状态分页查询密钥；新增 API Key 时为租户生成 AccessKey/SecretKey，
  创建成功后通过“仅展示一次”弹窗展示明文 SecretKey；支持编辑名称、过期时间、状态、备注，
  重置 SecretKey（旧密钥立即失效并重新展示新密钥）以及删除密钥。
  页面上方说明开放接口 /api/open/* 的 HMAC-SHA256 签名规则，供调用方对照生成请求头。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false" title="开放平台 API Key" data-testid="apikey-page">
      <!-- 签名鉴权说明：展示开放接口请求头与待签名串拼接规则，便于接入方自查签名失败原因 -->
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

      <!-- 查询条件栏：按名称/AccessKey 与状态筛选；“新增 API Key”按钮位于表格工具栏左侧并按权限显示 -->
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
      </div>

      <!-- API Key 列表：展示脱敏 SecretKey、启用状态、过期/最近使用时间；操作列含重置密钥、编辑、删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1100 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:apikey:manage')" type="primary" data-testid="apikey-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增 API Key
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <!-- 状态列：1 为启用（绿色标签），0 为停用（灰色标签） -->
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '启用' : '停用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'expireTime'">{{ record.expireTime ? formatTime(record.expireTime) : '永不' }}</template>
          <template v-else-if="column.key === 'lastUsedTime'">{{ formatTime(record.lastUsedTime) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <!-- 操作列：均需 system:apikey:manage 权限；重置密钥会二次确认并使旧 SecretKey 立即失效 -->
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:apikey:manage')" type="link" size="small" @click="handleResetSecret(record)">重置密钥</a-button>
              <a-button v-if="can('system:apikey:manage')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:apikey:manage')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 新增/编辑弹窗：宽度加宽至 1160px 并使用响应式栅格，新增仅填写名称、过期时间、备注；编辑时可额外切换启用/停用状态 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增 API Key' : '编辑 API Key'"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="名称" required>
              <a-input v-model:value="form.name" :maxlength="64" data-testid="apikey-name" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="过期时间（可选，格式 2027-12-31T23:59:59）">
              <a-input v-model:value="form.expireTime" placeholder="留空表示永不过期" />
            </a-form-item>
          </a-col>
          <a-col v-if="modal.mode === 'edit'" :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态">
              <a-radio-group v-model:value="form.status" :options="statusOptions" option-type="button" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注">
              <a-textarea v-model:value="form.remark" :rows="2" :maxlength="256" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 密钥展示弹窗：仅在新增成功或重置密钥后弹出一次，不得再次查询明文 SecretKey -->
    <a-modal v-model:open="secretModal.open" title="API Key 密钥（仅展示一次）" :width="760" :footer="null" destroy-on-close>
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
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断工具：按权限码检查当前登录用户是否拥有操作资格（新增/编辑/重置密钥/删除均用 system:apikey:manage）
const can = (code) => userStore.hasPermission(code);

// 表格数据加载中标志，请求期间显示表格 loading 遮罩
const loading = ref(false);
// 当前页 API Key 列表数据，来自 getApiKeys 返回的 items
const rows = ref([]);
// 列表筛选条件：keyword 匹配名称或 AccessKey，status 为 1 启用 / 0 停用 / undefined 全部
const query = reactive({ keyword: '', status: undefined });
// 列表分页配置：current 当前页码、pageSize 每页条数、total 后端返回总条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 启用状态下拉/单选选项，与后端 status 字段枚举（1 启用、0 停用）对应
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '停用' },
], { valueType: 'number' });
// 列表表头定义：SecretKey 列仅展示后端返回的脱敏值 secretKeyMasked，不展示明文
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

// 新增/编辑弹窗状态：open 控制显隐，saving 控制确定按钮 loading，mode 区分 create/edit，editingId 保存编辑目标 id
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 新增/编辑表单数据：name 密钥名称、expireTime 过期时间字符串（留空表示永不过期）、status 启用状态、remark 备注
const form = reactive({ name: '', expireTime: '', status: 1, remark: '' });
// 密钥展示弹窗状态：data 为创建/重置接口返回的 name、accessKey、secretKey、message
const secretModal = reactive({ open: false, data: null });

// 分页加载 API Key 列表：把当前筛选条件与分页参数传给后端，并同步总条数；错误提示统一由请求拦截器弹出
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
// 表格分页/排序变化回调：同步新的页码与每页条数后重新拉取列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 点击查询或回车触发：筛选条件变化后回到第一页，避免停留在越界页码
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 重置筛选：清空关键字与状态条件，回到第一页重新查询
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}
// 打开新增弹窗：重置表单为默认值（启用状态、无过期时间），清空编辑目标 id
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, { name: '', expireTime: '', status: 1, remark: '' });
  modal.open = true;
}
// 打开编辑弹窗：把当前行数据回填到表单，保留 id 供更新接口使用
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
// 保存密钥配置：先校验名称非空与过期时间可解析，再按新增/编辑分别调用接口
async function handleSave() {
  if (!form.name.trim()) {
    message.warning('请输入名称');
    return;
  }
  let expireTime = form.expireTime.trim() || undefined;
  // 过期时间允许留空；非空时用 Date.parse 校验是否为合法时间字符串（如 2027-12-31T23:59:59）
  if (expireTime && Number.isNaN(Date.parse(expireTime))) {
    message.warning('过期时间格式不正确');
    return;
  }
  modal.saving = true;
  try {
    if (modal.mode === 'create') {
      // 新增由后端生成 AK/SK，返回后立即弹出一次性密钥展示弹窗
      const data = await createApiKey({ name: form.name.trim(), expireTime, remark: form.remark.trim() || undefined });
      message.success('创建成功');
      modal.open = false;
      secretModal.data = data;
      secretModal.open = true;
    } else {
      // 编辑只更新名称、状态、过期时间与备注，不允许修改 AccessKey/SecretKey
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
// 重置 SecretKey：二次确认后调用 resetApiKeySecret，旧密钥立即失效，新密钥通过弹窗仅展示一次并刷新列表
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
// 删除 API Key：确认后调用删除接口并刷新当前页列表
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

// 页面首次挂载时拉取第一页 API Key 列表
onMounted(loadData);
</script>

<style scoped>
.sign-tip {
  font-size: 12px;
  line-height: 1.8;
  word-break: break-all;
}
</style>
