<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="配置名称 / 配置键"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-input
            v-model:value="query.groupName"
            placeholder="分组"
            allow-clear
            style="width: 140px"
            @press-enter="handleSearch"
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
          <a-button v-if="can('system:config:create')" type="primary" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增配置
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
          <template v-if="column.key === 'isBuiltIn'">
            <a-tag :color="record.isBuiltIn ? 'blue' : 'default'">{{ record.isBuiltIn ? '内置' : '自定义' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:config:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button
                v-if="can('system:config:delete')"
                type="link"
                size="small"
                danger
                :disabled="record.isBuiltIn"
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
      :title="modal.mode === 'create' ? '新增配置' : '编辑配置'"
      :confirm-loading="modal.saving"
      :width="600"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="配置名称" name="name">
              <a-input v-model:value="form.name" placeholder="请输入配置名称" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="配置键" name="configKey">
              <a-input v-model:value="form.configKey" placeholder="例如 system.name" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="分组" name="groupName">
              <a-input v-model:value="form.groupName" placeholder="例如 system" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="配置值" name="configValue">
              <a-textarea v-model:value="form.configValue" :rows="3" :maxlength="2048" placeholder="请输入配置值" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-input v-model:value="form.remark" :maxlength="512" placeholder="选填" />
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
  createConfig,
  deleteConfig,
  getConfigs,
  updateConfig,
} from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', groupName: '' });
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

const columns = [
  { title: '配置名称', dataIndex: 'name', key: 'name', width: 170 },
  { title: '配置键', dataIndex: 'configKey', key: 'configKey', width: 210 },
  { title: '配置值', dataIndex: 'configValue', key: 'configValue', ellipsis: true },
  { title: '分组', dataIndex: 'groupName', key: 'groupName', width: 110 },
  { title: '来源', dataIndex: 'isBuiltIn', key: 'isBuiltIn', width: 90 },
  { title: '备注', dataIndex: 'remark', key: 'remark', width: 180, ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 140, fixed: 'right' },
];

const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const formRef = ref();
const emptyForm = () => ({ name: '', configKey: '', configValue: '', groupName: 'default', remark: '' });
const form = reactive(emptyForm());
const rules = {
  name: [{ required: true, message: '请输入配置名称' }],
  configKey: [
    { required: true, message: '请输入配置键' },
    { pattern: /^[a-zA-Z0-9_.-]{2,128}$/, message: '2-128 位字母、数字、下划线、点或短横线' },
  ],
  groupName: [{ required: true, message: '请输入分组' }],
};

async function loadData() {
  loading.value = true;
  try {
    const data = await getConfigs({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      groupName: query.groupName || undefined,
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
  query.groupName = '';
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
    name: record.name,
    configKey: record.configKey,
    configValue: record.configValue || '',
    groupName: record.groupName || 'default',
    remark: record.remark || '',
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
    name: form.name.trim(),
    configKey: form.configKey.trim(),
    configValue: form.configValue ?? '',
    groupName: form.groupName.trim(),
    remark: form.remark?.trim() || null,
  };
  try {
    if (modal.mode === 'create') {
      await createConfig(payload);
      message.success('新增成功');
    } else {
      await updateConfig(modal.editingId, payload);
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

function handleDelete(record) {
  Modal.confirm({
    title: `确认删除配置「${record.name}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteConfig(record.id);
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
