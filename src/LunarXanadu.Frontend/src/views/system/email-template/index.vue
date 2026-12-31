<!--
  页面说明：邮件模板管理页（system/email-template）。
  对应后端：EmailTemplatesController（接口封装在 src/api/operations 的 getEmailTemplates/createEmailTemplate/updateEmailTemplate 等）。
  核心流程：按模板编码/名称/主题关键字与启用状态分页查询模板；支持新增、编辑（编码、名称、主题、正文、
  是否 HTML、状态、备注）、删除；支持对指定模板测试发送邮件，测试变量通过键值行表单填写，
  系统自动扫描模板主题与正文中的 {{占位符}} 预生成变量行，提交时自动组装为后端需要的变量对象。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按模板编码/名称/主题和状态筛选；新增模板按钮位于表格工具栏左侧并受权限控制 -->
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
      </div>

      <!-- 模板列表：格式列区分 HTML/文本，操作列按权限提供编辑、发送测试与删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1150 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:email-template:create')" type="primary" data-testid="template-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增模板
          </a-button>
        </template>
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
      </app-data-table>
    </a-card>

    <!-- 邮件模板新增/编辑弹窗：宽度加宽至 1160px 并使用响应式栅格，模板正文支持 {{变量名}} 占位符，由发送阶段替换 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增邮件模板' : '编辑邮件模板'"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="模板编码" name="code">
              <a-input v-model:value="form.code" :maxlength="64" placeholder="例如 welcome_user" data-testid="template-code" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="模板名称" name="name">
              <a-input v-model:value="form.name" :maxlength="128" placeholder="例如 用户欢迎邮件" data-testid="template-name" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="HTML 格式" name="isHtml">
              <a-switch v-model:checked="form.isHtml" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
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
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-input v-model:value="form.remark" :maxlength="256" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 发送测试弹窗：宽度加宽至 1160px 并使用响应式栅格，模板编码只读，填写收件邮箱与结构化模板变量后测试发送 -->
    <a-modal
      v-model:open="sendModal.open"
      title="发送测试邮件"
      :confirm-loading="sendModal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSendTest"
      wrap-class-name="lx-form-modal"
    >
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="模板编码">
              <a-input :value="sendModal.code" disabled />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="12" :lg="12">
            <a-form-item label="收件人邮箱">
              <a-input v-model:value="sendModal.to" placeholder="例如 user@example.com" data-testid="template-send-to" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="模板变量">
              <!-- 占位符识别说明：告诉用户变量行由模板内容自动识别生成，可按需调整 -->
              <div class="variable-send-tip" data-testid="template-variables-tip">
                已根据模板主题和正文中的占位符自动生成需要填写的变量，可修改示例值、补充或删除变量
              </div>
              <!-- 变量编辑器：逐行填写变量名与变量值，提交时自动组装为后端需要的变量对象 -->
              <key-value-editor
                ref="sendVariablesRef"
                v-model="sendModal.variables"
                testid="template-variables"
                key-placeholder="变量名，如 name"
                value-placeholder="变量值"
                add-label="添加变量"
                empty-text="模板中没有需要替换的变量，可直接发送"
                hint="提交时会按变量名替换邮件主题与正文中对应的占位符内容"
              />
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
  createEmailTemplate,
  deleteEmailTemplate,
  getEmailTemplates,
  sendTemplateEmail,
  updateEmailTemplate,
} from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
// 模板变量键值对编辑器：用逐行表单替代原始 JSON 变量文本域。
import KeyValueEditor from '../../../components/KeyValueEditor.vue';
import { formatTime } from '../../../utils/format';
import { buildVariablesFromPlaceholders } from '../../../utils/structuredJson';
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断工具：模板增删改校验 system:email-template:create/update/delete，发送测试校验 system:email:send
const can = (code) => userStore.hasPermission(code);

// 模板列表加载中标志
const loading = ref(false);
// 当前页邮件模板列表
const rows = ref([]);
// 模板筛选条件：keyword 匹配编码/名称/主题，status 为启用状态
const query = reactive({ keyword: '', status: undefined });
// 模板列表分页参数：当前页、每页条数、总条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 邮件模板启用状态选项：1 启用、0 禁用
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });
// 模板列表表头定义：操作列包含编辑、发送测试、删除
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

// 新增/编辑模板弹窗状态：open 显隐、saving 提交 loading、mode 新增/编辑、editingId 编辑目标 id
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 模板表单实例引用，保存前执行 validate()
const formRef = ref();
// 返回空白模板表单：默认非 HTML、启用状态
const emptyForm = () => ({ code: '', name: '', subject: '', body: '', isHtml: false, status: 1, remark: '' });
// 模板表单数据：code 模板编码、name 名称、subject 主题、body 正文、isHtml 格式标记、status 状态、remark 备注
const form = reactive(emptyForm());
// 模板表单校验规则：编码需 2-64 位字母/数字/下划线/中划线且唯一标识模板，名称、主题、正文必填
const rules = {
  code: [
    { required: true, message: '请输入模板编码', trigger: 'blur' },
    { pattern: /^[a-zA-Z0-9_-]{2,64}$/, message: '仅支持字母、数字、下划线和中划线，长度 2-64', trigger: 'blur' },
  ],
  name: [{ required: true, message: '请输入模板名称', trigger: 'blur' }],
  subject: [{ required: true, message: '请输入邮件主题', trigger: 'blur' }],
  body: [{ required: true, message: '请输入邮件正文', trigger: 'blur' }],
};

// 分页加载邮件模板列表，携带关键字与状态条件并同步总条数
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

// 表格分页变化回调：同步页码与每页条数后重新加载模板列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按筛选条件查询模板
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置模板筛选条件：清空关键字与状态并刷新列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 打开新增模板弹窗：清空表单并使用默认值
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 打开编辑模板弹窗：回填模板编码、名称、主题、正文、格式、状态与备注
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

// 保存模板：表单校验通过后整理 payload（去空白、空备注转 undefined）并按新增/编辑提交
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

// 删除模板：二次确认后调用删除接口并刷新列表，失败时拒绝 Promise 保持弹窗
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

// 测试发送弹窗状态：code 为当前模板编码，to 为测试收件人，variables 为结构化模板变量对象（变量名 -> 文本值）
const sendModal = reactive({ open: false, saving: false, code: '', to: '', variables: {} });
// 模板变量编辑器引用：提交前调用 validate() 校验行级错误，并通过 getValue() 取得最终变量对象。
const sendVariablesRef = ref(null);
// 打开测试发送弹窗：带入模板编码并重置收件人，扫描模板主题与正文中的占位符自动生成变量行，
// 常用占位符 name 预填示例值“测试用户”，其余占位符预填空值等待用户填写。
function openSend(record) {
  sendModal.code = record.code;
  sendModal.to = '';
  const templateText = `${record.subject || ''}\n${record.body || ''}`;
  sendModal.variables = buildVariablesFromPlaceholders(templateText, { name: '测试用户' });
  sendModal.open = true;
}

// 发送测试邮件：校验收件人非空与变量行合法性后，把变量对象直接传给模板发送接口，
// 由后端按变量名替换模板占位符并记录发送日志。
async function handleSendTest() {
  if (!sendModal.to.trim()) {
    message.warning('请输入收件人邮箱');
    return;
  }
  const variableError = sendVariablesRef.value?.validate?.();
  if (variableError) {
    message.warning(`模板变量：${variableError}`);
    return;
  }
  const variables = sendVariablesRef.value?.getValue?.() || {};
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

// 页面首次挂载时加载第一页模板列表
onMounted(loadData);
</script>

<style scoped>
/* 发送测试弹窗变量说明：浅色小字说明变量行自动生成来源 */
.variable-send-tip {
  margin-bottom: 8px;
  font-size: 12px;
  line-height: 1.5;
  color: var(--lx-text-secondary, #8c8c8c);
}
</style>
