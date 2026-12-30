<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/dict/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <a-row :gutter="16">
    <a-col :xs="24" :xl="10">
      <a-card :bordered="false">
        <template #title>字典类型</template>
        <template #extra>
          <a-button v-if="can('system:dict:create')" type="primary" size="small" @click="openCreateType">
            <template #icon><PlusOutlined /></template>
            新增类型
          </a-button>
        </template>

        <div class="toolbar">
          <div class="toolbar-left">
            <a-input
              v-model:value="typeQuery.keyword"
              placeholder="名称 / 编码"
              allow-clear
              style="width: 180px"
              @press-enter="handleTypeSearch"
            />
            <a-select
              v-model:value="typeQuery.status"
              placeholder="状态"
              allow-clear
              style="width: 100px"
              :options="statusOptions"
            />
            <a-button type="primary" @click="handleTypeSearch">查询</a-button>
            <a-button @click="handleTypeReset">重置</a-button>
          </div>
        </div>

        <a-table
          row-key="id"
          size="small"
          :columns="typeColumns"
          :data-source="types"
          :loading="typeLoading"
          :pagination="typePagination"
          :custom-row="(record) => ({ onClick: () => selectType(record), style: { cursor: 'pointer' } })"
          :row-class-name="(record) => (selectedType?.id === record.id ? 'selected-row' : '')"
          @change="handleTypeTableChange"
        >
          <template #bodyCell="{ column, record }">
            <template v-if="column.key === 'status'">
              <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
            </template>
            <template v-else-if="column.key === 'actions'">
              <a-button v-if="can('system:dict:update')" type="link" size="small" @click.stop="openEditType(record)">编辑</a-button>
              <a-button v-if="can('system:dict:delete')" type="link" size="small" danger @click.stop="handleDeleteType(record)">删除</a-button>
            </template>
          </template>
        </a-table>
      </a-card>
    </a-col>

    <a-col :xs="24" :xl="14">
      <a-card :bordered="false">
        <template #title>
          字典数据
          <span v-if="selectedType" style="font-weight: 400; color: rgba(0, 0, 0, 0.45)">
            - {{ selectedType.name }}（{{ selectedType.code }}）
          </span>
        </template>
        <template #extra>
          <a-button
            v-if="can('system:dict:create')"
            type="primary"
            size="small"
            :disabled="!selectedType"
            @click="openCreateData"
          >
            <template #icon><PlusOutlined /></template>
            新增数据
          </a-button>
        </template>

        <div class="toolbar">
          <div class="toolbar-left">
            <a-input
              v-model:value="dataKeyword"
              placeholder="标签 / 值"
              allow-clear
              style="width: 200px"
              @press-enter="loadDataList"
            />
            <a-button type="primary" @click="loadDataList">查询</a-button>
          </div>
        </div>

        <a-table
          row-key="id"
          size="small"
          :columns="dataColumns"
          :data-source="dataList"
          :loading="dataLoading"
          :pagination="false"
          :locale="{ emptyText: selectedType ? '暂无字典数据' : '请先选择左侧字典类型' }"
        >
          <template #bodyCell="{ column, record }">
            <template v-if="column.key === 'isDefault'">
              <a-tag v-if="record.isDefault" color="blue">默认</a-tag>
              <span v-else>-</span>
            </template>
            <template v-else-if="column.key === 'status'">
              <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
            </template>
            <template v-else-if="column.key === 'actions'">
              <a-button v-if="can('system:dict:update')" type="link" size="small" @click="openEditData(record)">编辑</a-button>
              <a-button v-if="can('system:dict:delete')" type="link" size="small" danger @click="handleDeleteData(record)">删除</a-button>
            </template>
          </template>
        </a-table>
      </a-card>
    </a-col>
  </a-row>

  <a-modal
    v-model:open="typeModal.open"
    :title="typeModal.mode === 'create' ? '新增字典类型' : '编辑字典类型'"
    :confirm-loading="typeModal.saving"
    destroy-on-close
    @ok="handleSaveType"
  >
    <a-form ref="typeFormRef" :model="typeForm" :rules="typeRules" layout="vertical">
      <a-form-item label="字典名称" name="name">
        <a-input v-model:value="typeForm.name" placeholder="例如 用户状态" />
      </a-form-item>
      <a-form-item label="字典编码" name="code">
        <a-input v-model:value="typeForm.code" placeholder="例如 user_status" />
      </a-form-item>
      <a-form-item label="状态" name="status">
        <a-select v-model:value="typeForm.status" :options="statusOptions" />
      </a-form-item>
      <a-form-item label="备注" name="remark">
        <a-textarea v-model:value="typeForm.remark" :rows="2" :maxlength="512" />
      </a-form-item>
    </a-form>
  </a-modal>

  <a-modal
    v-model:open="dataModal.open"
    :title="dataModal.mode === 'create' ? '新增字典数据' : '编辑字典数据'"
    :confirm-loading="dataModal.saving"
    destroy-on-close
    @ok="handleSaveData"
  >
    <a-form ref="dataFormRef" :model="dataForm" :rules="dataRules" layout="vertical">
      <a-form-item label="字典类型">
        <a-input :value="selectedType?.name || ''" disabled />
      </a-form-item>
      <a-row :gutter="16">
        <a-col :span="12">
          <a-form-item label="标签" name="label">
            <a-input v-model:value="dataForm.label" placeholder="展示名称" />
          </a-form-item>
        </a-col>
        <a-col :span="12">
          <a-form-item label="值" name="value">
            <a-input v-model:value="dataForm.value" placeholder="实际存储值" />
          </a-form-item>
        </a-col>
        <a-col :span="12">
          <a-form-item label="排序" name="sort">
            <a-input-number v-model:value="dataForm.sort" :min="0" style="width: 100%" />
          </a-form-item>
        </a-col>
        <a-col :span="12">
          <a-form-item label="状态" name="status">
            <a-select v-model:value="dataForm.status" :options="statusOptions" />
          </a-form-item>
        </a-col>
        <a-col :span="12">
          <a-form-item label="是否默认">
            <a-switch v-model:checked="dataForm.isDefault" />
          </a-form-item>
        </a-col>
        <a-col :span="12">
          <a-form-item label="样式类名" name="cssClass">
            <a-input v-model:value="dataForm.cssClass" placeholder="选填" />
          </a-form-item>
        </a-col>
        <a-col :span="24">
          <a-form-item label="备注" name="remark">
            <a-textarea v-model:value="dataForm.remark" :rows="2" :maxlength="512" />
          </a-form-item>
        </a-col>
      </a-row>
    </a-form>
  </a-modal>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined } from '@ant-design/icons-vue';
import {
  createDictData,
  createDictType,
  deleteDictData,
  deleteDictType,
  getDictDataList,
  getDictTypes,
  updateDictData,
  updateDictType,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];

// Types
const typeLoading = ref(false);
// 响应式状态/监听：types（类型）
const types = ref([]);
// 响应式状态/监听：selectedType（selected 类型）
const selectedType = ref(null);
// 响应式状态/监听：typeQuery（类型查询）
const typeQuery = reactive({ keyword: '', status: undefined });
// 响应式状态/监听：typePagination（类型分页参数）
const typePagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
const typeColumns = [
  { title: '名称', dataIndex: 'name', key: 'name' },
  { title: '编码', dataIndex: 'code', key: 'code' },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '操作', key: 'actions', width: 120 },
];

// Data
const dataLoading = ref(false);
// 响应式状态/监听：dataList（数据列表）
const dataList = ref([]);
// 响应式状态/监听：dataKeyword（数据关键字）
const dataKeyword = ref('');
const dataColumns = [
  { title: '标签', dataIndex: 'label', key: 'label', width: 120 },
  { title: '值', dataIndex: 'value', key: 'value', width: 100 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 70 },
  { title: '默认', dataIndex: 'isDefault', key: 'isDefault', width: 80 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '操作', key: 'actions', width: 130 },
];

// Type modal
const typeModal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：typeFormRef（类型表单数据 Ref）
const typeFormRef = ref();
// 方法说明：emptyTypeForm —— empty 类型表单数据
const emptyTypeForm = () => ({ name: '', code: '', status: 1, remark: '' });
// 响应式状态/监听：typeForm（类型表单数据）
const typeForm = reactive(emptyTypeForm());
const typeRules = {
  name: [{ required: true, message: '请输入字典名称' }],
  code: [
    { required: true, message: '请输入字典编码' },
    { pattern: /^[a-zA-Z0-9_:-]{2,64}$/, message: '2-64 位字母、数字、下划线、冒号或短横线' },
  ],
};

// Data modal
const dataModal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：dataFormRef（数据表单数据 Ref）
const dataFormRef = ref();
// 方法说明：emptyDataForm —— empty 数据表单数据
const emptyDataForm = () => ({
  label: '',
  value: '',
  sort: 0,
  status: 1,
  isDefault: false,
  cssClass: '',
  remark: '',
});
// 响应式状态/监听：dataForm（数据表单数据）
const dataForm = reactive(emptyDataForm());
const dataRules = {
  label: [{ required: true, message: '请输入标签' }],
  value: [{ required: true, message: '请输入值' }],
};

// 方法说明：loadTypes —— 加载类型
async function loadTypes() {
  typeLoading.value = true;
  try {
    const data = await getDictTypes({
      pageIndex: typePagination.current,
      pageSize: typePagination.pageSize,
      keyword: typeQuery.keyword || undefined,
      status: typeQuery.status ?? undefined,
    });
    types.value = data.items || [];
    typePagination.total = data.total || 0;

    const current = selectedType.value
      ? types.value.find((item) => item.id === selectedType.value.id)
      : null;
    selectedType.value = current || types.value[0] || null;
    await loadDataList();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    typeLoading.value = false;
  }
}

// 方法说明：loadDataList —— 加载数据列表
async function loadDataList() {
  if (!selectedType.value) {
    dataList.value = [];
    return;
  }
  dataLoading.value = true;
  try {
    dataList.value = await getDictDataList({
      typeCode: selectedType.value.code,
      onlyEnabled: false,
      keyword: dataKeyword.value || undefined,
    });
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    dataLoading.value = false;
  }
}

// 方法说明：selectType —— select 类型
function selectType(record) {
  selectedType.value = record;
  loadDataList();
}

// 方法说明：handleTypeTableChange —— 处理类型表修改
function handleTypeTableChange(pager) {
  typePagination.current = pager.current;
  typePagination.pageSize = pager.pageSize;
  loadTypes();
}

// 方法说明：handleTypeSearch —— 处理类型搜索
function handleTypeSearch() {
  typePagination.current = 1;
  loadTypes();
}

// 方法说明：handleTypeReset —— 处理类型重置
function handleTypeReset() {
  typeQuery.keyword = '';
  typeQuery.status = undefined;
  typePagination.current = 1;
  loadTypes();
}

// 方法说明：openCreateType —— 打开创建类型
function openCreateType() {
  typeModal.mode = 'create';
  typeModal.editingId = null;
  Object.assign(typeForm, emptyTypeForm());
  typeModal.open = true;
}

// 方法说明：openEditType —— 打开编辑类型
function openEditType(record) {
  typeModal.mode = 'edit';
  typeModal.editingId = record.id;
  Object.assign(typeForm, {
    name: record.name,
    code: record.code,
    status: record.status,
    remark: record.remark || '',
  });
  typeModal.open = true;
}

// 方法说明：handleSaveType —— 处理保存类型
async function handleSaveType() {
  try {
    await typeFormRef.value.validate();
  } catch {
    return;
  }
  typeModal.saving = true;
  const payload = {
    name: typeForm.name.trim(),
    code: typeForm.code.trim(),
    status: typeForm.status,
    remark: typeForm.remark?.trim() || null,
  };
  try {
    if (typeModal.mode === 'create') {
      await createDictType(payload);
      message.success('新增成功');
    } else {
      await updateDictType(typeModal.editingId, payload);
      message.success('修改成功');
    }
    typeModal.open = false;
    loadTypes();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    typeModal.saving = false;
  }
}

// 方法说明：handleDeleteType —— 处理删除类型
function handleDeleteType(record) {
  Modal.confirm({
    title: `确认删除字典类型「${record.name}」？`,
    content: '对应字典数据会一并删除。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteDictType(record.id);
        message.success('删除成功');
        if (selectedType.value?.id === record.id) {
          selectedType.value = null;
        }
        loadTypes();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 方法说明：openCreateData —— 打开创建数据
function openCreateData() {
  if (!selectedType.value) {
    return;
  }
  dataModal.mode = 'create';
  dataModal.editingId = null;
  Object.assign(dataForm, emptyDataForm());
  dataModal.open = true;
}

// 方法说明：openEditData —— 打开编辑数据
function openEditData(record) {
  dataModal.mode = 'edit';
  dataModal.editingId = record.id;
  Object.assign(dataForm, {
    label: record.label,
    value: record.value,
    sort: record.sort,
    status: record.status,
    isDefault: !!record.isDefault,
    cssClass: record.cssClass || '',
    remark: record.remark || '',
  });
  dataModal.open = true;
}

// 方法说明：handleSaveData —— 处理保存数据
async function handleSaveData() {
  if (!selectedType.value) {
    return;
  }
  try {
    await dataFormRef.value.validate();
  } catch {
    return;
  }
  dataModal.saving = true;
  const payload = {
    typeCode: selectedType.value.code,
    label: dataForm.label.trim(),
    value: dataForm.value.trim(),
    sort: dataForm.sort || 0,
    status: dataForm.status,
    isDefault: dataForm.isDefault,
    cssClass: dataForm.cssClass?.trim() || null,
    remark: dataForm.remark?.trim() || null,
  };
  try {
    if (dataModal.mode === 'create') {
      await createDictData(payload);
      message.success('新增成功');
    } else {
      await updateDictData(dataModal.editingId, payload);
      message.success('修改成功');
    }
    dataModal.open = false;
    loadDataList();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    dataModal.saving = false;
  }
}

// 方法说明：handleDeleteData —— 处理删除数据
function handleDeleteData(record) {
  Modal.confirm({
    title: `确认删除字典数据「${record.label}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteDictData(record.id);
        message.success('删除成功');
        loadDataList();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

onMounted(loadTypes);
</script>

<style scoped>
:deep(.selected-row) td {
  background: #e6f4ff !important;
}
</style>
