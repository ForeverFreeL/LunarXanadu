<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/sensitive/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="敏感词 / 分类 / 备注"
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
          <a-button v-if="can('system:sensitive:create')" type="primary" data-testid="sensitive-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增敏感词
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
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:sensitive:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:sensitive:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-card v-if="can('system:sensitive:check')" title="敏感词检测" class="page-card" :bordered="false">
      <a-textarea
        v-model:value="checkText"
        :rows="3"
        :maxlength="10000"
        placeholder="输入需要检测的文本"
        data-testid="sensitive-check-text"
      />
      <div class="check-actions">
        <a-button type="primary" data-testid="sensitive-check-btn" @click="handleCheck">检测</a-button>
      </div>
      <div v-if="checkResult" class="check-result" data-testid="sensitive-check-result">
        <a-alert
          :type="checkResult.hit ? 'warning' : 'success'"
          :message="checkResult.hit ? `命中敏感词：${checkResult.matchedWords.join('、')}` : '未命中敏感词'"
          show-icon
        />
        <div v-if="checkResult.hit" class="check-filtered">过滤结果：{{ checkResult.filteredText }}</div>
      </div>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增敏感词' : '编辑敏感词'"
      :confirm-loading="modal.saving"
      :width="520"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="敏感词" name="word">
              <a-input v-model:value="form.word" :maxlength="64" placeholder="请输入敏感词" data-testid="sensitive-word" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="分类" name="category">
              <a-input v-model:value="form.category" :maxlength="64" placeholder="选填，例如 广告" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-textarea v-model:value="form.remark" :rows="3" :maxlength="256" placeholder="选填" />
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
  checkSensitiveText,
  createSensitiveWord,
  deleteSensitiveWord,
  getSensitiveWords,
  updateSensitiveWord,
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
  { title: '敏感词', dataIndex: 'word', key: 'word', width: 180 },
  { title: '分类', dataIndex: 'category', key: 'category', width: 130 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 90 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 170 },
  { title: '操作', key: 'actions', width: 150, fixed: 'right' },
];

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 方法说明：emptyForm —— empty 表单数据
const emptyForm = () => ({ word: '', category: '', status: 1, remark: '' });
// 响应式状态/监听：form（表单数据）
const form = reactive(emptyForm());
const rules = {
  word: [{ required: true, message: '请输入敏感词', trigger: 'blur' }],
};

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getSensitiveWords({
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
    word: record.word,
    category: record.category || '',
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
    word: form.word.trim(),
    category: form.category.trim() || undefined,
    status: form.status,
    remark: form.remark.trim() || undefined,
  };
  try {
    if (modal.mode === 'create') {
      await createSensitiveWord(payload);
      message.success('新增成功');
    } else {
      await updateSensitiveWord(modal.editingId, payload);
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
    title: `确认删除敏感词「${record.word}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteSensitiveWord(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 响应式状态/监听：checkText（检查 Text）
const checkText = ref('');
// 响应式状态/监听：checkResult（检查结果）
const checkResult = ref(null);
// 方法说明：handleCheck —— 处理检查
async function handleCheck() {
  if (!checkText.value.trim()) {
    message.warning('请输入需要检测的文本');
    return;
  }
  try {
    checkResult.value = await checkSensitiveText({ text: checkText.value });
  } catch {
    checkResult.value = null;
  }
}

onMounted(loadData);
</script>

<style scoped>
.check-actions {
  margin-top: 12px;
}
.check-result {
  margin-top: 12px;
}
.check-filtered {
  margin-top: 8px;
  color: var(--lx-text-secondary);
  white-space: pre-wrap;
  word-break: break-word;
}
</style>
