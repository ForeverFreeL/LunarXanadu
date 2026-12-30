<!--
  页面说明：系统管理 - 敏感词管理与文本检测页（src/LunarXanadu.Frontend/src/views/system/sensitive/index.vue）
  对应后端：Operations API 的敏感词接口（分页列表、创建、更新、删除）与文本检测接口
  核心流程：按关键字与状态分页维护敏感词（词、分类、状态、备注），支持新增、编辑、删除；
           具备 system:sensitive:check 权限时展示敏感词检测区，输入文本调用后端检测是否命中并展示命中词与过滤后文本。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 敏感词查询栏：按敏感词/分类/备注关键字与状态筛选；新增按钮位于表格工具栏左侧并受 system:sensitive:create 权限控制 -->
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
      </div>

      <!-- 敏感词分页表格：展示敏感词、分类、状态、备注与创建时间，操作列按权限显示编辑/删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:sensitive:create')" type="primary" data-testid="sensitive-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增敏感词
          </a-button>
        </template>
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
      </app-data-table>
    </a-card>

    <!-- 敏感词检测区：仅具备 system:sensitive:check 权限时展示，用于在线检测文本并查看过滤结果 -->
    <a-card v-if="can('system:sensitive:check')" title="敏感词检测" class="page-card" :bordered="false">
      <!-- 待检测文本输入与检测按钮：提交后展示是否命中、命中词列表及替换后的过滤文本 -->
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
      <!-- 检测结果区：命中时警告展示命中词并附过滤后文本，未命中时成功提示 -->
      <div v-if="checkResult" class="check-result" data-testid="sensitive-check-result">
        <a-alert
          :type="checkResult.hit ? 'warning' : 'success'"
          :message="checkResult.hit ? `命中敏感词：${checkResult.matchedWords.join('、')}` : '未命中敏感词'"
          show-icon
        />
        <div v-if="checkResult.hit" class="check-filtered">过滤结果：{{ checkResult.filteredText }}</div>
      </div>
    </a-card>

    <!-- 敏感词编辑弹窗：宽度加宽至 1160px 并使用响应式栅格，维护敏感词、分类、启用状态与备注 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增敏感词' : '编辑敏感词'"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="敏感词" name="word">
              <a-input v-model:value="form.word" :maxlength="64" placeholder="请输入敏感词" data-testid="sensitive-word" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="分类" name="category">
              <a-input v-model:value="form.category" :maxlength="64" placeholder="选填，例如 广告" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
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
// ===== 脚本逻辑：敏感词分页维护与在线文本敏感词检测 =====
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
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮与检测区显隐
const can = (code) => userStore.hasPermission(code);

// 敏感词列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页敏感词列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 列表筛选条件：keyword 模糊匹配敏感词/分类/备注，status 为启用状态（undefined 表示不限）
const query = reactive({ keyword: '', status: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 状态选项与表格列定义：1=启用、0=禁用；表格展示敏感词、分类、状态、备注、创建时间与操作列
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });
const columns = [
  { title: '敏感词', dataIndex: 'word', key: 'word', width: 180 },
  { title: '分类', dataIndex: 'category', key: 'category', width: 130 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 90 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 170 },
  { title: '操作', key: 'actions', width: 150, fixed: 'right' },
];

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 敏感词表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 生成默认敏感词表单：状态默认启用，供新增和复位使用
const emptyForm = () => ({ word: '', category: '', status: 1, remark: '' });
// 敏感词新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 表单校验规则：敏感词必填，失焦触发
const rules = {
  word: [{ required: true, message: '请输入敏感词', trigger: 'blur' }],
};

// 分页加载敏感词：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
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

// 表格分页变化时同步页码与每页条数并重新加载
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按当前条件重新加载敏感词列表
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字与状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 以默认空白表单打开新增敏感词弹窗，并清空编辑目标 ID
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 将敏感词行数据回填到表单并切换编辑模式，空字段归一为空字符串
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

// 保存敏感词：校验通过后按创建/编辑模式提交，成功后关闭弹窗并刷新列表
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  modal.saving = true;
  // 组装提交数据：敏感词 trim，分类与备注为空传 undefined
  const payload = {
    word: form.word.trim(),
    category: form.category.trim() || undefined,
    status: form.status,
    remark: form.remark.trim() || undefined,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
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

// 删除敏感词：二次确认后调用删除接口并刷新列表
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

// 敏感词检测区输入的待检测文本
const checkText = ref('');
// 最近一次敏感词检测结果：包含 hit 是否命中、matchedWords 命中词列表与 filteredText 过滤后文本
const checkResult = ref(null);
// 执行敏感词检测：校验文本非空后调用后端检测接口，保存命中结果与过滤文本供结果区展示
async function handleCheck() {
  // 空文本直接提示，避免无意义检测请求
  if (!checkText.value.trim()) {
    message.warning('请输入需要检测的文本');
    return;
  }
  try {
    // 提交原始文本调用后端检测（不做 trim，保持与业务内容一致）
    checkResult.value = await checkSensitiveText({ text: checkText.value });
  } catch {
    checkResult.value = null;
  }
}

// 页面挂载后加载第一页敏感词列表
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
