<!--
  页面说明：系统管理 - 菜单与权限码管理页（src/LunarXanadu.Frontend/src/views/system/menu/index.vue）
  对应后端：system API 的 /system/menus 系列接口（菜单树查询、创建、更新、删除）
  核心流程：树形表格展示目录/菜单/按钮三级结构；支持新增根菜单或指定父级的新增子项、编辑、删除；
           弹窗维护父级（仅目录/菜单可选）、类型、路由路径、组件路径、图标、权限码及显示/缓存/外链开关。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 页面工具栏：新增根菜单与刷新按钮，提示当前页用于配置目录、页面菜单和按钮权限码 -->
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

      <!-- 菜单树形表格：按层级展示名称（自动解析图标）、类型、路由、组件、权限码、显示与状态，操作列按权限控制 -->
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

    <!-- 菜单编辑弹窗：维护父菜单、类型（目录/菜单/按钮）、路由/组件/图标、权限码、排序、状态及显示/缓存/外链开关 -->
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
// ===== 脚本逻辑：树形菜单维护、父菜单树选择转换与权限码配置 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined } from '@ant-design/icons-vue';
import { createMenu, deleteMenu, getMenuTree, updateMenu } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { resolveIcon } from '../../../utils/icons';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制按钮和入口显隐
const can = (code) => userStore.hasPermission(code);

// 菜单树加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 菜单树形列表数据（目录 -> 菜单 -> 按钮的嵌套结构），直接作为表格 dataSource
const rows = ref([]);
// 表格当前展开的行 ID 集合，加载后默认全部展开，用户折叠/展开时由表格事件同步
const expandedKeys = ref([]);

// 菜单类型元数据：1=目录、2=菜单、3=按钮；标签/颜色用于表格展示，选项用于表单下拉
const typeLabels = { 1: '目录', 2: '菜单', 3: '按钮' };
const typeColors = { 1: 'blue', 2: 'green', 3: 'orange' };
const typeOptions = [
  { value: 1, label: '目录' },
  { value: 2, label: '菜单' },
  { value: 3, label: '按钮' },
];
// 状态选项：1=启用、0=禁用
const statusOptions = [
  { value: 1, label: '启用' },
  { value: 0, label: '禁用' },
];

// 表格列定义：名称（左侧固定）、类型、路由路径、组件路径、权限码、排序、显示、状态与右侧固定操作列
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

// 递归转换菜单树为 TreeSelect 数据：过滤按钮类型（按钮不能作为父级），仅保留目录/菜单并保留 children 层级
function mapParentNodes(nodes) {
  return (nodes || [])
    .filter((node) => node.type !== 3)
    .map((node) => ({
      title: node.name,
      value: node.id,
      ...(node.children?.length ? { children: mapParentNodes(node.children) } : {}),
    }));
}
// 父菜单树选择数据：顶层补充“根目录”（value=0），children 为过滤后的目录/菜单树
const menuTreeSelect = computed(() => [
  { title: '根目录', value: 0, children: mapParentNodes(rows.value) },
]);

// 深度优先收集树中全部菜单 ID，用于加载后默认展开所有层级
function collectAllKeys(nodes, result = []) {
  for (const node of nodes || []) {
    result.push(node.id);
    if (node.children?.length) {
      collectAllKeys(node.children, result);
    }
  }
  return result;
}

// 新增/编辑弹窗状态：open 控制显隐、saving 控制确定按钮 loading、mode 区分 create/edit、editingId 记录编辑目标 ID
const modal = reactive({ open: false, saving: false, mode: 'create', editingId: null });
// 菜单表单实例引用，提交前用于 validate 校验
const formRef = ref();
// 生成默认菜单表单：默认类型为菜单、父级为根目录(0)、显示且启用，供新增与复位使用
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
// 菜单新增/编辑弹窗的响应式表单数据
const form = reactive(emptyForm());
// 表单校验规则：菜单名称与类型必填
const rules = {
  name: [{ required: true, message: '请输入名称' }],
  type: [{ required: true, message: '请选择类型' }],
};

// 加载完整菜单树：更新表格数据后自动展开全部节点，失败时由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getMenuTree();
    rows.value = data || [];
    // 每次重新加载后展开整棵树，便于一次查看完整菜单层级
    expandedKeys.value = collectAllKeys(rows.value);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 打开新增菜单弹窗：从行内新增子项时继承父级并按父类型推导子类型，从工具栏新增时作为根目录
function openCreate(parent) {
  modal.mode = 'create';
  modal.editingId = null;
  Object.assign(form, emptyForm());
  // 指定父节点时新增子项：父级为目录默认创建菜单，父级为菜单默认创建按钮；否则默认创建根级目录
  if (parent) {
    form.parentId = parent.id;
    form.type = parent.type === 1 ? 2 : 3;
  } else {
    form.parentId = 0;
    form.type = 1;
  }
  modal.open = true;
}

// 将菜单行数据回填到表单并切换编辑模式，空字段归一为默认值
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

// 保存菜单：校验通过后按类型裁剪字段并按创建/编辑模式提交，成功后关闭弹窗并刷新菜单树
async function handleSave() {
  try {
    await formRef.value.validate();
  } catch {
    return;
  }

  modal.saving = true;
  // 按类型裁剪字段：按钮不需要路由/组件/图标，仅菜单类型保留组件路径，空值统一转 null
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
    // 按弹窗模式调用创建或更新接口，成功后关闭弹窗并刷新树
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

// 删除菜单：二次确认并提示存在子菜单不可删及角色关联会被清理，成功后刷新菜单树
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

// 页面挂载后加载菜单树
onMounted(loadData);
</script>
