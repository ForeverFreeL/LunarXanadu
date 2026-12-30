<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/org/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <span style="font-weight: 600">机构管理</span>
          <span style="color: rgba(0, 0, 0, 0.45)">维护树形组织架构</span>
        </div>
        <div>
          <a-button v-if="can('system:org:create')" type="primary" @click="openCreate(null)">
            <template #icon><PlusOutlined /></template>
            新增机构
          </a-button>
          <a-button style="margin-left: 8px" @click="loadData">
            <template #icon><ReloadOutlined /></template>
            刷新
          </a-button>
        </div>
      </div>

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="false"
        :expanded-row-keys="expandedKeys"
        @expanded-rows-change="(keys) => (expandedKeys = keys)"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button v-if="can('system:org:create')" type="link" size="small" @click="openCreate(record)">新增子机构</a-button>
              <a-button v-if="can('system:org:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:org:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增机构' : '编辑机构'"
      :confirm-loading="modal.saving"
      :width="600"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-form-item label="上级机构" name="parentId">
          <a-tree-select
            v-model:value="form.parentId"
            :tree-data="orgTreeSelect"
            placeholder="不选则为根机构"
            tree-default-expand-all
            allow-clear
          />
        </a-form-item>
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="机构名称" name="name">
              <a-input v-model:value="form.name" placeholder="请输入机构名称" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="机构编码" name="code">
              <a-input v-model:value="form.code" placeholder="例如 HQ" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="排序" name="sort">
              <a-input-number v-model:value="form.sort" :min="0" style="width: 100%" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="状态" name="status">
              <a-select v-model:value="form.status" :options="statusOptions" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="负责人" name="leader">
              <a-input v-model:value="form.leader" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="联系电话" name="phone">
              <a-input v-model:value="form.phone" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="邮箱" name="email">
              <a-input v-model:value="form.email" placeholder="选填" />
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注" name="remark">
              <a-textarea v-model:value="form.remark" :rows="2" :maxlength="512" placeholder="选填" />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined } from '@ant-design/icons-vue';
import { createOrg, deleteOrg, getOrgTree, updateOrg } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：expandedKeys（expanded 密钥）
const expandedKeys = ref([]);

const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];
const columns = [
  { title: '机构名称', dataIndex: 'name', key: 'name', width: 240 },
  { title: '机构编码', dataIndex: 'code', key: 'code', width: 140 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 80 },
  { title: '负责人', dataIndex: 'leader', key: 'leader', width: 110 },
  { title: '联系电话', dataIndex: 'phone', key: 'phone', width: 140 },
  { title: '邮箱', dataIndex: 'email', key: 'email', width: 180 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 90 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 230, fixed: 'right' },
];

// 方法说明：mapNodes —— 映射 Nodes
function mapNodes(nodes) {
  return (nodes || []).map((node) => ({
    title: node.name,
    value: node.id,
    ...(node.children?.length ? { children: mapNodes(node.children) } : {}),
  }));
}
// 响应式状态/监听：orgTreeSelect（机构树 Select）
const orgTreeSelect = computed(() => [
  { title: '根机构', value: 0, children: mapNodes(rows.value) },
]);

// 方法说明：collectAllKeys —— collect 全部密钥
function collectAllKeys(nodes, result = []) {
  for (const node of nodes || []) {
    result.push(node.id);
    if (node.children?.length) {
      collectAllKeys(node.children, result);
    }
  }
  return result;
}

// 响应式状态/监听：modal（弹窗状态）
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 响应式状态/监听：formRef（表单数据 Ref）
const formRef = ref();
// 方法说明：emptyForm —— empty 表单数据
const emptyForm = () => ({
  parentId: 0,
  name: '',
  code: '',
  sort: 0,
  leader: '',
  phone: '',
  email: '',
  status: 1,
  remark: '',
});
// 响应式状态/监听：form（表单数据）
const form = reactive(emptyForm());
const rules = {
  name: [{ required: true, message: '请输入机构名称' }],
  code: [
    { required: true, message: '请输入机构编码' },
    { pattern: /^[a-zA-Z0-9_:-]{2,64}$/, message: '2-64 位字母、数字、下划线、冒号或短横线' },
  ],
};

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getOrgTree();
    rows.value = data || [];
    expandedKeys.value = collectAllKeys(rows.value);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 方法说明：openCreate —— 打开创建
function openCreate(parent) {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  form.parentId = parent?.id ?? 0;
  modal.open = true;
}

// 方法说明：openEdit —— 打开编辑
function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    parentId: record.parentId ?? 0,
    name: record.name || '',
    code: record.code || '',
    sort: record.sort ?? 0,
    leader: record.leader || '',
    phone: record.phone || '',
    email: record.email || '',
    status: record.status ?? 1,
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
    parentId: form.parentId ?? 0,
    name: form.name.trim(),
    code: form.code.trim(),
    sort: form.sort || 0,
    leader: form.leader?.trim() || null,
    phone: form.phone?.trim() || null,
    email: form.email?.trim() || null,
    status: form.status,
    remark: form.remark?.trim() || null,
  };
  try {
    if (modal.mode === 'create') {
      await createOrg(payload);
      message.success('新增成功');
    } else {
      await updateOrg(modal.editingId, payload);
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
    title: `确认删除机构「${record.name}」？`,
    content: '存在下级机构或用户时不能删除。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteOrg(record.id);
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
