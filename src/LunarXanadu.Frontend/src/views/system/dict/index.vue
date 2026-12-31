<!--
  页面说明：数据字典管理页（system/dict）。
  对应后端：DictsController（接口封装在 src/api/system 的 getDictTypes/getDictDataList/createDictType 等）。
  核心流程：左侧维护字典类型（按名称/编码与状态分页查询、新增、编辑、删除，删除类型会级联删除其下字典数据），
  点击某类型行后在右侧加载该类型的字典数据（按标签/值本地关键字筛选）；右侧可新增、编辑、删除字典项，
  维护标签、值、排序、是否默认、启用状态与样式类名。页面采用左右联动的主从布局。
-->
<template>
  <a-row :gutter="16">
    <a-col :xs="24" :xl="10">
      <!-- 左侧字典类型面板：工具栏按名称/编码与状态筛选，新增类型按钮位于表格工具栏左侧 -->
      <a-card :bordered="false">
        <template #title>字典类型</template>

        <!-- 类型查询条件区：名称/编码关键字与启用状态，支持回车查询 -->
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
            <a-button type="primary" @click="handleTypeSearch">{{ t('common.search') }}</a-button>
            <a-button @click="handleTypeReset">{{ t('common.reset') }}</a-button>
          </div>
        </div>

        <!-- 字典类型表格：点击任意行切换选中类型并联动右侧数据；操作列按钮使用 @click.stop 阻止触发行选中 -->
        <app-data-table @refresh="loadTypes"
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
          <template #toolbar-buttons>
            <a-button v-if="can('system:dict:create')" type="primary" size="small" @click="openCreateType">
              <template #icon><PlusOutlined /></template>
              新增类型
            </a-button>
          </template>
          <template #bodyCell="{ column, record }">
            <template v-if="column.key === 'status'">
              <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
            </template>
            <template v-else-if="column.key === 'actions'">
              <a-button v-if="can('system:dict:update')" type="link" size="small" @click.stop="openEditType(record)">{{ t('common.edit') }}</a-button>
              <a-button v-if="can('system:dict:delete')" type="link" size="small" danger @click.stop="handleDeleteType(record)">{{ t('common.delete') }}</a-button>
            </template>
          </template>
        </app-data-table>
      </a-card>
    </a-col>

    <a-col :xs="24" :xl="14">
      <!-- 右侧字典数据面板：标题显示当前选中类型名称与编码，表格工具栏左侧提供新增数据按钮 -->
      <a-card :bordered="false">
        <template #title>
          字典数据
          <span v-if="selectedType" style="font-weight: 400; color: rgba(0, 0, 0, 0.45)">
            - {{ selectedType.name }}（{{ selectedType.code }}）
          </span>
        </template>

        <!-- 字典数据筛选区：按标签或值关键字过滤当前选中类型的字典项 -->
        <div class="toolbar">
          <div class="toolbar-left">
            <a-input
              v-model:value="dataKeyword"
              placeholder="标签 / 值"
              allow-clear
              style="width: 200px"
              @press-enter="loadDataList"
            />
            <a-button type="primary" @click="loadDataList">{{ t('common.search') }}</a-button>
          </div>
        </div>

        <!-- 字典数据表格：不分页展示，空数据时提示先选择左侧字典类型 -->
        <app-data-table @refresh="loadDataList"
          row-key="id"
          size="small"
          :columns="dataColumns"
          :data-source="dataList"
          :loading="dataLoading"
          :pagination="false"
          :locale="{ emptyText: selectedType ? '暂无字典数据' : '请先选择左侧字典类型' }"
        >
          <template #toolbar-buttons>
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
          <template #bodyCell="{ column, record }">
            <template v-if="column.key === 'isDefault'">
              <a-tag v-if="record.isDefault" color="blue">默认</a-tag>
              <span v-else>-</span>
            </template>
            <template v-else-if="column.key === 'status'">
              <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
            </template>
            <template v-else-if="column.key === 'actions'">
              <a-button v-if="can('system:dict:update')" type="link" size="small" @click="openEditData(record)">{{ t('common.edit') }}</a-button>
              <a-button v-if="can('system:dict:delete')" type="link" size="small" danger @click="handleDeleteData(record)">{{ t('common.delete') }}</a-button>
            </template>
          </template>
        </app-data-table>
      </a-card>
    </a-col>
  </a-row>

  <!-- 字典类型新增/编辑弹窗：宽度加宽至 1160px 并使用响应式栅格，包含字典名称、编码、状态与备注校验 -->
  <a-modal
    v-model:open="typeModal.open"
    :title="typeModal.mode === 'create' ? '新增字典类型' : '编辑字典类型'"
    :confirm-loading="typeModal.saving"
    :width="1160"
    destroy-on-close
    @ok="handleSaveType"
      wrap-class-name="lx-form-modal"
    >
    <a-form ref="typeFormRef" :model="typeForm" :rules="typeRules" layout="vertical">
      <a-row :gutter="[16, 0]">
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="字典名称" name="name">
            <a-input v-model:value="typeForm.name" placeholder="例如 用户状态" />
          </a-form-item>
        </a-col>
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="字典编码" name="code">
            <a-input v-model:value="typeForm.code" placeholder="例如 user_status" />
          </a-form-item>
        </a-col>
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="状态" name="status">
            <a-select v-model:value="typeForm.status" :options="statusOptions" />
          </a-form-item>
        </a-col>
        <a-col :span="24">
          <a-form-item label="备注" name="remark">
            <a-textarea v-model:value="typeForm.remark" :rows="2" :maxlength="512" />
          </a-form-item>
        </a-col>
      </a-row>
    </a-form>
  </a-modal>

  <!-- 字典数据新增/编辑弹窗：宽度加宽至 1160px 并使用响应式栅格，所属字典类型只读展示，可配置标签、值、排序、状态、默认标记、样式类与备注 -->
  <a-modal
    v-model:open="dataModal.open"
    :title="dataModal.mode === 'create' ? '新增字典数据' : '编辑字典数据'"
    :confirm-loading="dataModal.saving"
    :width="1160"
    destroy-on-close
    @ok="handleSaveData"
      wrap-class-name="lx-form-modal"
    >
    <a-form ref="dataFormRef" :model="dataForm" :rules="dataRules" layout="vertical">
      <a-row :gutter="[16, 0]">
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="字典类型">
            <a-input :value="selectedType?.name || ''" disabled />
          </a-form-item>
        </a-col>
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="标签" name="label">
            <a-input v-model:value="dataForm.label" placeholder="展示名称" />
          </a-form-item>
        </a-col>
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="值" name="value">
            <a-input v-model:value="dataForm.value" placeholder="实际存储值" />
          </a-form-item>
        </a-col>
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="排序" name="sort">
            <a-input-number v-model:value="dataForm.sort" :min="0" style="width: 100%" />
          </a-form-item>
        </a-col>
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="状态" name="status">
            <a-select v-model:value="dataForm.status" :options="statusOptions" />
          </a-form-item>
        </a-col>
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
          <a-form-item label="是否默认">
            <a-switch v-model:checked="dataForm.isDefault" />
          </a-form-item>
        </a-col>
        <a-col :xs="24" :sm="12" :md="8" :lg="6">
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
import { invalidateDictOptions, useDictOptions } from '../../../composables/useDictOptions.js';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const userStore = useUserStore();
// 权限判断工具：字典类型/数据的增删改分别校验 system:dict:create/update/delete 权限
const can = (code) => userStore.hasPermission(code);

// 字典状态选项：1 启用、0 禁用，用于类型/数据筛选及弹窗下拉
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });

// 左侧字典类型列表加载中标志（兼作右侧数据表格 loading 由 loadDataList 单独控制）
const typeLoading = ref(false);
// 字典类型列表数据
const types = ref([]);
// 当前选中的字典类型记录，用于联动右侧字典数据及新增数据时的 typeCode
const selectedType = ref(null);
// 字典类型筛选条件：keyword 匹配名称/编码，status 为启用状态
const typeQuery = reactive({ keyword: '', status: undefined });
// 字典类型分页配置：当前页、每页条数、总条数
const typePagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 字典类型表格列：名称、编码、状态、操作
const typeColumns = [
  { title: '名称', dataIndex: 'name', key: 'name' },
  { title: '编码', dataIndex: 'code', key: 'code' },
  { title: t('common.status'), dataIndex: 'status', key: 'status', width: 80 },
  { title: t('common.actions'), key: 'actions', width: 120 },
];

// 右侧字典数据列表加载中标志
const dataLoading = ref(false);
// 当前选中字典类型下的字典项列表
const dataList = ref([]);
// 字典数据本地筛选关键字，按标签或值过滤（传给 getDictDataList 的 keyword 参数）
const dataKeyword = ref('');
// 字典数据表格列：标签、值、排序、默认标记、状态、备注、操作
const dataColumns = [
  { title: '标签', dataIndex: 'label', key: 'label', width: 120 },
  { title: '值', dataIndex: 'value', key: 'value', width: 100 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 70 },
  { title: '默认', dataIndex: 'isDefault', key: 'isDefault', width: 80 },
  { title: t('common.status'), dataIndex: 'status', key: 'status', width: 80 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: t('common.actions'), key: 'actions', width: 130 },
];

// 字典类型弹窗状态：open 显隐、saving 提交 loading、mode 新增/编辑、editingId 被编辑类型 id
const typeModal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 字典类型表单实例引用，用于保存前执行 validate()
const typeFormRef = ref();
// 返回一份空白字典类型表单，默认启用
const emptyTypeForm = () => ({ name: '', code: '', status: 1, remark: '' });
// 字典类型表单数据：名称、编码、状态、备注
const typeForm = reactive(emptyTypeForm());
// 字典类型校验规则：名称必填，编码需 2-64 位字母、数字、下划线、冒号或短横线
const typeRules = {
  name: [{ required: true, message: '请输入字典名称' }],
  code: [
    { required: true, message: '请输入字典编码' },
    { pattern: /^[a-zA-Z0-9_:-]{2,64}$/, message: '2-64 位字母、数字、下划线、冒号或短横线' },
  ],
};

// 字典数据弹窗状态：open 显隐、saving 提交 loading、mode 新增/编辑、editingId 被编辑字典项 id
const dataModal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 字典数据表单实例引用，用于保存前执行 validate()
const dataFormRef = ref();
// 返回一份空白字典数据表单：排序默认 0、启用、非默认
const emptyDataForm = () => ({
  label: '',
  value: '',
  sort: 0,
  status: 1,
  isDefault: false,
  cssClass: '',
  remark: '',
});
// 字典数据表单数据：标签、值、排序、状态、是否默认、样式类名、备注
const dataForm = reactive(emptyDataForm());
// 字典数据校验规则：标签和值必填
const dataRules = {
  label: [{ required: true, message: '请输入标签' }],
  value: [{ required: true, message: '请输入值' }],
};

// 加载字典类型列表并保持主从联动：重新拉取后优先保留原选中类型，若已不在当前页则选中第一条，随后刷新右侧数据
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
    // 若原选中类型因筛选/翻页不在当前结果中，则回退选中当前页第一条
    selectedType.value = current || types.value[0] || null;
    await loadDataList();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    typeLoading.value = false;
  }
}

// 加载当前选中字典类型下的字典数据：未选类型时清空列表；onlyEnabled=false 表示管理端同时查看启用与禁用项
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

// 点击左侧字典类型行：切换选中类型并立即加载其字典数据
function selectType(record) {
  selectedType.value = record;
  loadDataList();
}

// 字典类型表格分页变化：同步页码/每页条数后重新加载类型及右侧数据
function handleTypeTableChange(pager) {
  typePagination.current = pager.current;
  typePagination.pageSize = pager.pageSize;
  loadTypes();
}

// 字典类型查询：回到第一页并按关键字/状态重新加载类型
function handleTypeSearch() {
  typePagination.current = 1;
  loadTypes();
}

// 字典类型重置：清空筛选条件，回到第一页重新加载
function handleTypeReset() {
  typeQuery.keyword = '';
  typeQuery.status = undefined;
  typePagination.current = 1;
  loadTypes();
}

// 打开新增字典类型弹窗：清空校验数据并填入默认启用表单
function openCreateType() {
  typeModal.mode = 'create';
  typeModal.editingId = null;
  Object.assign(typeForm, emptyTypeForm());
  typeModal.open = true;
}

// 打开编辑字典类型弹窗：将所选类型字段回填到表单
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

// 保存字典类型：表单校验通过后按新增/编辑调用接口，成功关闭弹窗并刷新类型列表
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
    // 字典类型新增/编辑可能影响公共下拉字典名称、编码或启停状态，清空前端字典缓存并刷新订阅页面
    invalidateDictOptions();
    loadTypes();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    typeModal.saving = false;
  }
}

// 删除字典类型：二次确认（提示会级联删除字典数据），删除后若删除的是当前选中类型则先清空选中再重载列表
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
        // 字典类型删除会级联删除字典数据，必须同步失效公共下拉缓存，避免继续展示已删除选项
        invalidateDictOptions();
        loadTypes();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 打开新增字典数据弹窗：必须先选中左侧字典类型，新增时自动归属该类型的 typeCode
function openCreateData() {
  if (!selectedType.value) {
    return;
  }
  dataModal.mode = 'create';
  dataModal.editingId = null;
  Object.assign(dataForm, emptyDataForm());
  dataModal.open = true;
}

// 打开编辑字典数据弹窗：将当前字典项回填表单，isDefault 转为布尔值避免出现 undefined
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

// 保存字典数据：校验表单后组装包含所属类型编码的 payload，新增/编辑后刷新右侧数据列表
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
    // 字典项变更后立即失效公共下拉缓存并重新拉取当前仍订阅的字典，保证其他页面选项与字典管理一致
    invalidateDictOptions();
    loadDataList();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    dataModal.saving = false;
  }
}

// 删除字典数据：确认后调用删除接口并刷新当前类型的字典项列表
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
        // 删除字典项后刷新公共下拉缓存，防止页面继续展示已删除的选项
        invalidateDictOptions();
        loadDataList();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 页面首次挂载时加载字典类型，并联动加载默认选中类型的数据
onMounted(loadTypes);
</script>

<style scoped>
:deep(.selected-row) td {
  background: #e6f4ff !important;
}
</style>
