<template>
  <div>
    <a-card class="page-card" :bordered="false" title="IP 归属地查询">
      <div class="lookup-row">
        <a-input
          v-model:value="lookupIp"
          placeholder="输入 IPv4 地址，例如 192.168.1.10"
          allow-clear
          style="width: 280px"
          data-testid="ip-location-lookup-input"
          @press-enter="handleLookup"
        />
        <a-button type="primary" :loading="lookupLoading" data-testid="ip-location-lookup-btn" @click="handleLookup">
          查询
        </a-button>
      </div>
      <div v-if="lookupResult" class="lookup-result" data-testid="ip-location-lookup-result">
        <a-alert
          :type="lookupResult.found ? 'success' : 'warning'"
          show-icon
          :message="lookupResult.found ? `归属地：${lookupResult.location}${lookupResult.isp ? `（${lookupResult.isp}）` : ''}` : '未找到匹配的 IP 段'"
          :description="lookupResult.found ? `IP：${lookupResult.ip}，匹配网段：${lookupResult.cidr}` : `IP：${lookupResult.ip}`"
        />
      </div>
    </a-card>

    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="CIDR / 归属地 / 运营商 / 备注"
            allow-clear
            style="width: 240px"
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
          <a-button v-if="can('system:ip-location:create')" type="primary" data-testid="ip-location-create" @click="openCreate">
            <template #icon><PlusOutlined /></template>
            新增 IP 段
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:ip-location:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:ip-location:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增 IP 段' : '编辑 IP 段'"
      :confirm-loading="modal.saving"
      :width="540"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="CIDR 网段" name="cidr">
              <a-input v-model:value="form.cidr" placeholder="例如 203.0.113.0/24" data-testid="ip-location-cidr" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="归属地" name="location">
              <a-input v-model:value="form.location" :maxlength="128" placeholder="例如 浙江杭州" data-testid="ip-location-name" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="运营商" name="isp">
              <a-input v-model:value="form.isp" :maxlength="64" placeholder="选填，例如 电信" />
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
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createIpLocation,
  deleteIpLocation,
  getIpLocations,
  lookupIpLocation,
  updateIpLocation,
} from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const query = reactive({ keyword: '', status: undefined });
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
  { title: 'CIDR 网段', dataIndex: 'cidr', key: 'cidr', width: 180 },
  { title: '归属地', dataIndex: 'location', key: 'location', width: 180 },
  { title: '运营商', dataIndex: 'isp', key: 'isp', width: 120 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 85 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 150, fixed: 'right' },
];

async function loadData() {
  loading.value = true;
  try {
    const data = await getIpLocations({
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
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

const lookupIp = ref('');
const lookupLoading = ref(false);
const lookupResult = ref(null);
async function handleLookup() {
  if (!lookupIp.value.trim()) {
    message.warning('请输入 IP 地址');
    return;
  }
  lookupLoading.value = true;
  try {
    lookupResult.value = await lookupIpLocation(lookupIp.value.trim());
  } catch {
    lookupResult.value = null;
  } finally {
    lookupLoading.value = false;
  }
}

const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const formRef = ref();
const emptyForm = () => ({ cidr: '', location: '', isp: '', status: 1, remark: '' });
const form = reactive(emptyForm());
const rules = {
  cidr: [{ required: true, message: '请输入 CIDR 网段', trigger: 'blur' }],
  location: [{ required: true, message: '请输入归属地', trigger: 'blur' }],
};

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
    cidr: record.cidr,
    location: record.location,
    isp: record.isp || '',
    status: record.status,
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
    cidr: form.cidr.trim(),
    location: form.location.trim(),
    isp: form.isp.trim() || undefined,
    status: form.status,
    remark: form.remark.trim() || undefined,
  };
  try {
    if (modal.mode === 'create') {
      await createIpLocation(payload);
      message.success('新增成功');
    } else {
      await updateIpLocation(modal.editingId, payload);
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
    title: `确认删除 IP 段「${record.cidr}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteIpLocation(record.id);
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

<style scoped>
.lookup-row {
  display: flex;
  gap: 8px;
  align-items: center;
}
.lookup-result {
  margin-top: 12px;
}
</style>
