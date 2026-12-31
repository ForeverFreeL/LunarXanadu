<!--
  页面说明：系统管理 - 职位管理页（src/LunarXanadu.Frontend/src/views/system/position/index.vue）
  对应后端：system API 的 /system/positions 系列接口（分页列表、创建、更新、删除）
  核心流程：按关键字与状态分页查询职位；新增/编辑弹窗维护名称、编码、排序、状态和备注；
           删除前二次确认，后端会拒绝删除已分配给用户的职位。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按职位名称/编码关键字与状态筛选；新增按钮位于表格工具栏左侧并受 system:position:create 权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="职位名称 / 编码"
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
            {{ t('common.search') }}
          </a-button>
          <a-button @click="handleReset">
            <template #icon><ReloadOutlined /></template>
            {{ t('common.reset') }}
          </a-button>
        </div>
      </div>

      <!-- 职位分页表格：展示职位名称、编码、排序、状态、备注与创建时间，操作列按权限显示编辑/删除 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:position:create')" type="primary" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增职位
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:position:update')" type="link" size="small" @click="openEdit(record)">{{ t('common.edit') }}</a-button>
              <a-button v-if="can('system:position:delete')" type="link" size="small" danger @click="handleDelete(record)">{{ t('common.delete') }}</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 职位编辑弹窗：宽度加宽至 1160px 并使用响应式栅格（宽屏 4 列/中屏 3 列），维护职位名称、编码、排序、启用状态与备注 -->
    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增职位' : '编辑职位'"
      :confirm-loading="modal.saving"
      :width="1160"
      destroy-on-close
      @ok="handleSave"
      wrap-class-name="lx-form-modal"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="职位名称" name="name">
              <a-input v-model:value="form.name" placeholder="例如 系统管理员" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="职位编码" name="code">
              <a-input v-model:value="form.code" placeholder="例如 admin" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="排序" name="sort">
              <a-input-number v-model:value="form.sort" :min="0" style="width: 100%" />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-textarea v-model:value="form.remark" :rows="3" :maxlength="512" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：职位分页查询与新增/编辑/删除维护 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createPosition,
  deletePosition,
  getPositions,
  updatePosition,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

import { useLocaleStore } from '../../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 职位列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页职位列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 列表筛选条件：keyword 模糊匹配职位名称/编码，status 为启用状态（undefined 表示不限）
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

// 状态选项与表格列定义：状态 1=启用、0=禁用；表格覆盖排序、备注、创建时间与操作列
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
], { valueType: 'number' });
const columns = [
  { title: '职位名称', dataIndex: 'name', key: 'name', width: 180 },
  { title: '职位编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 80 },
  { title: t('common.status'), dataIndex: 'status', key: 'status', width: 90 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: t('common.actions'), key: 'actions', width: 130, fixed: 'right' },
];

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 职位表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 生成默认职位表单：排序为 0、状态启用，供新增与复位使用
const emptyForm = () => ({ name: '', code: '', sort: 0, status: 1, remark: '' });
// 职位新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 校验规则：职位名称必填；职位编码必填且仅允许 2-64 位字母、数字、下划线、冒号或短横线
const rules = {
  name: [{ required: true, message: '请输入职位名称' }],
  code: [
    { required: true, message: '请输入职位编码' },
    { pattern: /^[a-zA-Z0-9_:-]{2,64}$/, message: '2-64 位字母、数字、下划线、冒号或短横线' },
  ],
};

// 分页加载职位列表：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getPositions({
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

// 点击查询或回车：回到第一页按当前条件重新加载
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字和状态筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 以默认空白表单打开新增职位弹窗，并清空编辑目标 ID
function openCreate() {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  modal.open = true;
}

// 将职位行数据回填到表单并切换编辑模式，空字段归一为默认值
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    name: record.name || '',
    code: record.code || '',
    sort: record.sort ?? 0,
    status: record.status ?? 1,
    remark: record.remark || '',
  });
  modal.open = true;
}

// 保存职位：校验通过后按创建/编辑模式提交，成功后关闭弹窗并刷新列表
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }
  modal.saving = true;
  // 组装提交数据：名称与编码 trim，备注为空转 null，排序缺省为 0
  const payload = {
    name: form.name.trim(),
    code: form.code.trim(),
    sort: form.sort || 0,
    status: form.status,
    remark: form.remark?.trim() || null,
  };
  try {
    // 按弹窗模式选择创建或更新接口，成功后关闭弹窗并刷新列表
    if (modal.mode === 'create') {
      await createPosition(payload);
      message.success('新增成功');
    } else {
      await updatePosition(modal.editingId, payload);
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

// 删除职位：二次确认并提示已分配给用户的职位不可删除，成功后刷新列表
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除职位「${record.name}」？`,
    content: '已分配给用户的职位不能删除。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deletePosition(record.id);
        message.success('删除成功');
        loadData();
      } catch {
        return Promise.reject(new Error('删除失败'));
      }
    },
  });
}

// 页面挂载后加载第一页职位数据
onMounted(loadData);
</script>
