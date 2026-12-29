<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <span style="font-weight: 600">菜单管理</span>
          <span style="color: rgba(0, 0, 0, 0.45)">配置目录、页面菜单和按钮权限码</span>
        </div>
        <div>
          <a-button v-if="can('system:menu:create')" type="primary" @click="openCreate(null)">
            <template #icon><PlusOutlined /></template>
            新增菜单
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
        :scroll="{ x: 1250 }"
        @expanded-rows-change="(keys) => (expandedKeys = keys)"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'name'">
            <span style="margin-right: 6px">
              <component :is="resolveIcon(record.icon)" v-if="record.icon" />
            </span>
            {{ record.name }}
          </template>
          <template v-else-if="column.key === 'type'">
            <a-tag :color="typeColors[record.type] || 'default'">{{ typeLabels[record.type] || '未知' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'visible'">
            <a-tag :color="record.visible ? 'green' : 'default'">{{ record.visible ? '显示' : '隐藏' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button
                v-if="can('system:menu:create') && record.type !== 3"
                type="link"
                size="small"
                @click="openCreate(record)"
              >
                新增子项
              </a-button>
              <a-button v-if="can('system:menu:update')" type="link" size="small" @click="openEdit(record)">编辑</a-button>
              <a-button v-if="can('system:menu:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-modal
      v-model:open="modal.open"
      :title="modal.mode === 'create' ? '新增菜单' : '编辑菜单'"
      :confirm-loading="modal.saving"
      :width="640"
      destroy-on-close
      @ok="handleSave"
    >
      <a-form ref="formRef" :model="form" :rules="rules" layout="vertical">
        <a-form-item label="父菜单" name="parentId">
          <a-tree-select
            v-model:value="form.parentId"
            :tree-data="menuTreeSelect"
            placeholder="不选则为根目录"
            tree-default-expand-all
            allow-clear
          />
        </a-form-item>
        <a-row :gutter="16">
          <a-col :span="12">
            <a-form-item label="名称" name="name">
              <a-input v-model:value="form.name" placeholder="菜单/按钮名称" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="类型" name="type">
              <a-select v-model:value="form.type" :options="typeOptions" />
            </a-form-item>
          </a-col>
          <a-col v-if="form.type !== 3" :span="12">
            <a-form-item label="路由路径" name="path">
              <a-input v-model:value="form.path" placeholder="例如 /system/user" />
            </a-form-item>
          </a-col>
          <a-col v-if="form.type === 2" :span="12">
            <a-form-item label="组件路径" name="component">
              <a-input v-model:value="form.component" placeholder="例如 system/user/index" />
            </a-form-item>
          </a-col>
          <a-col v-if="form.type !== 3" :span="12">
            <a-form-item label="图标" name="icon">
              <a-input v-model:value="form.icon" placeholder="例如 UserOutlined" />
            </a-form-item>
          </a-col>
          <a-col :span="12">
            <a-form-item label="权限码" name="permissionCode">
              <a-input v-model:value="form.permissionCode" placeholder="例如 system:user:list" />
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
          <a-col v-if="form.type !== 3" :span="8">
            <a-form-item label="是否显示">
              <a-switch v-model:checked="form.visible" />
            </a-form-item>
          </a-col>
          <a-col v-if="form.type !== 3" :span="8">
            <a-form-item label="页面缓存">
              <a-switch v-model:checked="form.keepAlive" />
            </a-form-item>
          </a-col>
          <a-col v-if="form.type !== 3" :span="8">
            <a-form-item label="外部链接">
              <a-switch v-model:checked="form.isExternal" />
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
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined } from '@ant-design/icons-vue';
import { createMenu, deleteMenu, getMenuTree, updateMenu } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { resolveIcon } from '../../../utils/icons';

const userStore = useUserStore();
const can = (code) => userStore.hasPermission(code);

const loading = ref(false);
const rows = ref([]);
const expandedKeys = ref([]);

const typeLabels = { 1: '目录', 2: '菜单', 3: '按钮' };
const typeColors = { 1: 'blue', 2: 'green', 3: 'orange' };
const typeOptions = [
  { value: 1, label: '目录' },
  { value: 2, label: '菜单' },
  { value: 3, label: '按钮' },
];
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];

const columns = [
  { title: '名称', dataIndex: 'name', key: 'name', width: 220, fixed: 'left' },
  { title: '类型', dataIndex: 'type', key: 'type', width: 80 },
  { title: '路由路径', dataIndex: 'path', key: 'path', width: 170 },
  { title: '组件路径', dataIndex: 'component', key: 'component', width: 190 },
  { title: '权限码', dataIndex: 'permissionCode', key: 'permissionCode', width: 200 },
  { title: '排序', dataIndex: 'sort', key: 'sort', width: 70 },
  { title: '显示', dataIndex: 'visible', key: 'visible', width: 80 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '操作', key: 'actions', width: 210, fixed: 'right' },
];

function mapParentNodes(nodes) {
  return (nodes || [])
    .filter((node) => node.type !== 3)
    .map((node) => ({
      title: node.name,
      value: node.id,
      ...(node.children?.length ? { children: mapParentNodes(node.children) } : {}),
    }));
}
const menuTreeSelect = computed(() => [
  { title: '根目录', value: 0, children: mapParentNodes(rows.value) },
]);

function collectAllKeys(nodes, result = []) {
  for (const node of nodes || []) {
    result.push(node.id);
    if (node.children?.length) {
      collectAllKeys(node.children, result);
    }
  }
  return result;
}

const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
const formRef = ref();
const emptyForm = () => ({
  parentId: 0,
  name: '',
  type: 2,
  path: '',
  component: '',
  permissionCode: '',
  icon: '',
  sort: 0,
  visible: true,
  keepAlive: false,
  isExternal: false,
  status: 1,
  remark: '',
});
const form = reactive(emptyForm());
const rules = {
  name: [{ required: true, message: '请输入名称' }],
  type: [{ required: true, message: '请选择类型' }],
};

async function loadData() {
  loading.value = true;
  try {
    const data = await getMenuTree();
    rows.value = data || [];
    expandedKeys.value = collectAllKeys(rows.value);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

function openCreate(parent) {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  if (parent) {
    form.parentId = parent.id;
    form.type = parent.type === 1 ? 2 : 3;
  } else {
    form.parentId = 0;
    form.type = 1;
  }
  modal.open = true;
}

function openEdit(record) {
  modal.mode = 'edit';
  modal.editingId = record.id;
  Object.assign(form, {
    parentId: record.parentId ?? 0,
    name: record.name || '',
    type: record.type,
    path: record.path || '',
    component: record.component || '',
    permissionCode: record.permissionCode || '',
    icon: record.icon || '',
    sort: record.sort ?? 0,
    visible: !!record.visible,
    keepAlive: !!record.keepAlive,
    isExternal: !!record.isExternal,
    status: record.status ?? 1,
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
  const isButton = form.type === 3;
  const payload = {
    parentId: form.parentId ?? 0,
    name: form.name.trim(),
    type: form.type,
    path: isButton ? null : form.path?.trim() || null,
    component: form.type === 2 ? form.component?.trim() || null : null,
    permissionCode: form.permissionCode?.trim() || null,
    icon: isButton ? null : form.icon?.trim() || null,
    sort: form.sort || 0,
    visible: form.visible,
    keepAlive: form.keepAlive,
    isExternal: form.isExternal,
    status: form.status,
    remark: form.remark?.trim() || null,
  };
  try {
    if (modal.mode === 'create') {
      await createMenu(payload);
      message.success('新增成功');
    } else {
      await updateMenu(modal.editingId, payload);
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
    title: `确认删除「${record.name}」？`,
    content: '存在子菜单时不能删除，删除后角色关联会被清理。',
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteMenu(record.id);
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
