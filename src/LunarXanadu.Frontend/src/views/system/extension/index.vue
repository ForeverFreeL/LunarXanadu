<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/extension/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div data-testid="extension-page">
    <a-card class="page-card" :bordered="false">
      <a-tabs v-model:activeKey="activeKey">
        <a-tab-pane key="tenant" tab="租户管理">
          <div class="toolbar">
            <div class="toolbar-left">
              <a-input v-model:value="tenantQuery.keyword" placeholder="租户名称 / 编码" allow-clear style="width: 220px" @press-enter="loadTenants" />
              <a-button type="primary" @click="loadTenants"><template #icon><SearchOutlined /></template>查询</a-button>
            </div>
            <a-button type="primary" data-testid="tenant-create" @click="openTenant()"><template #icon><PlusOutlined /></template>新增租户</a-button>
          </div>
          <a-table row-key="id" :data-source="tenants" :columns="tenantColumns" :loading="loading" size="small">
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'"><a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag></template>
              <template v-else-if="column.key === 'expireTime'">{{ formatTime(record.expireTime) }}</template>
              <template v-else-if="column.key === 'actions'">
                <a-button type="link" size="small" @click="openTenant(record)">编辑</a-button>
                <a-button type="link" size="small" danger @click="removeTenant(record)">删除</a-button>
              </template>
            </template>
          </a-table>
        </a-tab-pane>

        <a-tab-pane key="package" tab="租户套餐">
          <div class="toolbar">
            <span class="tip">套餐用于标记租户授权范围（当前提供管理基础，字段级隔离待后续）</span>
            <a-button type="primary" data-testid="package-create" @click="openPackage()"><template #icon><PlusOutlined /></template>新增套餐</a-button>
          </div>
          <a-table row-key="id" :data-source="packages" :columns="packageColumns" size="small">
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'"><a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag></template>
              <template v-else-if="column.key === 'actions'">
                <a-button type="link" size="small" @click="openPackage(record)">编辑</a-button>
                <a-button type="link" size="small" danger @click="removePackage(record)">删除</a-button>
              </template>
            </template>
          </a-table>
        </a-tab-pane>

        <a-tab-pane key="plugin" tab="插件管理">
          <a-table row-key="id" :data-source="plugins" :columns="pluginColumns" size="small">
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'enabled'">
                <a-switch :checked="record.enabled" @change="(checked) => handleTogglePlugin(record, checked)" />
              </template>
            </template>
          </a-table>
        </a-tab-pane>

        <a-tab-pane key="integration" tab="集成配置">
          <div class="toolbar">
            <div class="toolbar-left">
              <a-input v-model:value="integrationQuery.keyword" placeholder="名称 / Provider" allow-clear style="width: 220px" @press-enter="loadIntegrations" />
              <a-select v-model:value="integrationQuery.category" placeholder="分类" allow-clear style="width: 150px" :options="categoryOptions" />
              <a-button type="primary" @click="loadIntegrations"><template #icon><SearchOutlined /></template>查询</a-button>
            </div>
            <a-button type="primary" data-testid="integration-create" @click="openIntegration()"><template #icon><PlusOutlined /></template>新增配置</a-button>
          </div>
          <a-table row-key="id" :data-source="integrations" :columns="integrationColumns" :loading="loading" size="small">
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'category'"><a-tag>{{ categoryLabel(record.category) }}</a-tag></template>
              <template v-else-if="column.key === 'status'"><a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag></template>
              <template v-else-if="column.key === 'actions'">
                <a-button type="link" size="small" @click="openIntegration(record)">编辑</a-button>
                <a-button type="link" size="small" danger @click="removeIntegration(record)">删除</a-button>
              </template>
            </template>
          </a-table>
        </a-tab-pane>
      </a-tabs>
    </a-card>

    <a-modal v-model:open="tenantModal.open" :title="tenantModal.id ? '编辑租户' : '新增租户'" :confirm-loading="tenantModal.saving" destroy-on-close @ok="saveTenant">
      <a-form :model="tenantForm" layout="vertical">
        <a-form-item label="租户名称" required><a-input v-model:value="tenantForm.name" data-testid="tenant-name" /></a-form-item>
        <a-form-item label="租户编码" required><a-input v-model:value="tenantForm.code" data-testid="tenant-code" /></a-form-item>
        <a-form-item label="套餐"><a-select v-model:value="tenantForm.packageId" allow-clear :options="packages.map(p => ({ value: p.id, label: p.name }))" /></a-form-item>
        <a-form-item label="状态"><a-select v-model:value="tenantForm.status" :options="statusOptions" /></a-form-item>
        <a-form-item label="备注"><a-input v-model:value="tenantForm.remark" /></a-form-item>
      </a-form>
    </a-modal>

    <a-modal v-model:open="packageModal.open" :title="packageModal.id ? '编辑套餐' : '新增套餐'" :confirm-loading="packageModal.saving" destroy-on-close @ok="savePackage">
      <a-form :model="packageForm" layout="vertical">
        <a-form-item label="套餐名称" required><a-input v-model:value="packageForm.name" data-testid="package-name" /></a-form-item>
        <a-form-item label="套餐编码" required><a-input v-model:value="packageForm.code" data-testid="package-code" /></a-form-item>
        <a-form-item label="说明"><a-textarea v-model:value="packageForm.description" :rows="3" /></a-form-item>
        <a-form-item label="授权菜单">
          <a-tree-select
            v-model:value="packageForm.menuIds"
            :tree-data="menuTreeData"
            multiple
            tree-checkable
            allow-clear
            placeholder="选择套餐可访问的菜单"
            style="width: 100%"
          />
        </a-form-item>
        <a-form-item label="状态"><a-select v-model:value="packageForm.status" :options="statusOptions" /></a-form-item>
      </a-form>
    </a-modal>

    <a-modal v-model:open="integrationModal.open" :title="integrationModal.id ? '编辑集成配置' : '新增集成配置'" :confirm-loading="integrationModal.saving" :width="620" destroy-on-close @ok="saveIntegration">
      <a-form :model="integrationForm" layout="vertical">
        <a-form-item label="配置名称" required><a-input v-model:value="integrationForm.name" data-testid="integration-name" /></a-form-item>
        <a-form-item label="分类" required><a-select v-model:value="integrationForm.category" :options="categoryOptions" data-testid="integration-category" /></a-form-item>
        <a-form-item label="Provider" required>
          <a-select
            v-if="integrationForm.category === 'storage'"
            v-model:value="integrationForm.provider"
            :options="[{ value: 'local', label: 'Local 本地存储' }, { value: 'minio', label: 'MinIO' }, { value: 's3', label: 'S3 兼容' }, { value: 'oss', label: '阿里云 OSS（S3兼容端点）' }, { value: 'cos', label: '腾讯云 COS（S3兼容端点）' }]"
          />
          <a-select
            v-else-if="integrationForm.category === 'mq'"
            v-model:value="integrationForm.provider"
            :options="[{ value: 'rabbitmq', label: 'RabbitMQ' }]"
          />
          <a-select
            v-else
            v-model:value="integrationForm.provider"
            :options="[{ value: 'http', label: 'Elasticsearch HTTP REST' }]"
          />
        </a-form-item>
        <template v-if="integrationForm.category === 'storage'">
          <a-form-item v-if="integrationForm.provider !== 'local'" label="Endpoint"><a-input v-model:value="integrationForm.endpoint" placeholder="http://localhost:9000" /></a-form-item>
          <a-form-item v-if="integrationForm.provider !== 'local'" label="AccessKey"><a-input v-model:value="integrationForm.accessKey" /></a-form-item>
          <a-form-item v-if="integrationForm.provider !== 'local'" label="SecretKey"><a-input-password v-model:value="integrationForm.secretKey" /></a-form-item>
          <a-form-item v-if="integrationForm.provider !== 'local'" label="Bucket"><a-input v-model:value="integrationForm.bucket" /></a-form-item>
          <a-form-item v-if="integrationForm.provider !== 'local'" label="使用 SSL"><a-switch v-model:checked="integrationForm.useSsl" /></a-form-item>
        </template>
        <template v-else-if="integrationForm.category === 'mq'">
          <a-form-item label="Host"><a-input v-model:value="integrationForm.mqHost" placeholder="localhost" /></a-form-item>
          <a-form-item label="Port"><a-input-number v-model:value="integrationForm.mqPort" :min="1" :max="65535" style="width: 100%" /></a-form-item>
          <a-form-item label="用户名"><a-input v-model:value="integrationForm.mqUserName" /></a-form-item>
          <a-form-item label="密码"><a-input-password v-model:value="integrationForm.mqPassword" /></a-form-item>
          <a-form-item label="VirtualHost"><a-input v-model:value="integrationForm.mqVirtualHost" /></a-form-item>
          <a-form-item label="Exchange"><a-input v-model:value="integrationForm.mqExchange" /></a-form-item>
          <a-form-item label="Queue"><a-input v-model:value="integrationForm.mqQueue" /></a-form-item>
        </template>
        <template v-else>
          <a-form-item label="Elasticsearch URL"><a-input v-model:value="integrationForm.esUrl" placeholder="http://localhost:9200" /></a-form-item>
          <a-form-item label="索引"><a-input v-model:value="integrationForm.esIndex" /></a-form-item>
          <a-form-item label="用户名"><a-input v-model:value="integrationForm.esUserName" /></a-form-item>
          <a-form-item label="密码"><a-input-password v-model:value="integrationForm.esPassword" /></a-form-item>
          <a-form-item label="ApiKey"><a-input v-model:value="integrationForm.esApiKey" /></a-form-item>
        </template>
        <a-form-item label="状态"><a-select v-model:value="integrationForm.status" :options="statusOptions" /></a-form-item>
        <a-form-item label="备注"><a-input v-model:value="integrationForm.remark" /></a-form-item>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createIntegration, createTenant, createTenantPackage, deleteIntegration, deleteTenant,
  deleteTenantPackage, getIntegrations, getPlugins, getTenantPackages, getTenants,
  togglePlugin, updateIntegration, updateTenant, updateTenantPackage,
} from '../../../api/operations';
import { getMenuTree } from '../../../api/system';
import { formatTime } from '../../../utils/format';

// 方法说明：toTreeOptions —— 转树选项列表
function toTreeOptions(nodes) {
  return (nodes || []).map((item) => ({
    value: item.id,
    title: item.name,
    children: item.children?.length ? toTreeOptions(item.children) : undefined,
  }));
}

// 响应式状态/监听：activeKey（激活状态密钥）
const activeKey = ref('tenant');
// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
const statusOptions = [{ value: 1, label: '启用' }, { value: 0, label: '禁用' }];
const categoryOptions = [
  { value: 'storage', label: '对象存储' },
  { value: 'mq', label: '消息队列' },
  { value: 'elasticsearch', label: 'Elasticsearch 日志' },
];
// 方法说明：categoryLabel —— 分类标签
const categoryLabel = (value) => categoryOptions.find((x) => x.value === value)?.label || value;

// 响应式状态/监听：tenants（租户）
const tenants = ref([]);
// 响应式状态/监听：tenantQuery（租户查询）
const tenantQuery = reactive({ keyword: '' });
const tenantColumns = [
  { title: '租户名称', dataIndex: 'name', key: 'name' },
  { title: '编码', dataIndex: 'code', key: 'code', width: 130 },
  { title: '套餐', dataIndex: 'packageName', key: 'packageName', width: 130 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '到期时间', dataIndex: 'expireTime', key: 'expireTime', width: 165 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '操作', key: 'actions', width: 130 },
];
// 响应式状态/监听：packages（套餐）
const packages = ref([]);
const packageColumns = [
  { title: '套餐名称', dataIndex: 'name', key: 'name' },
  { title: '编码', dataIndex: 'code', key: 'code', width: 130 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '操作', key: 'actions', width: 130 },
];
// 响应式状态/监听：plugins（插件）
const plugins = ref([]);
const pluginColumns = [
  { title: '插件编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '名称', dataIndex: 'name', key: 'name', width: 150 },
  { title: '版本', dataIndex: 'version', key: 'version', width: 90 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '启用', dataIndex: 'enabled', key: 'enabled', width: 90 },
];
// 响应式状态/监听：integrations（集成）
const integrations = ref([]);
// 响应式状态/监听：integrationQuery（集成查询）
const integrationQuery = reactive({ keyword: '', category: undefined });
const integrationColumns = [
  { title: '配置名称', dataIndex: 'name', key: 'name' },
  { title: '分类', dataIndex: 'category', key: 'category', width: 130 },
  { title: 'Provider', dataIndex: 'provider', key: 'provider', width: 140 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '操作', key: 'actions', width: 130 },
];

// 响应式状态/监听：tenantModal（租户弹窗状态）
const tenantModal = reactive({ open: false, saving: false, id: null });
// 响应式状态/监听：tenantForm（租户表单数据）
const tenantForm = reactive({ name: '', code: '', packageId: null, status: 1, remark: '' });
// 响应式状态/监听：packageModal（套餐弹窗状态）
const packageModal = reactive({ open: false, saving: false, id: null });
// 响应式状态/监听：packageForm（套餐表单数据）
const packageForm = reactive({ name: '', code: '', description: '', menuIds: [], status: 1 });
// 响应式状态/监听：menuTreeData（菜单树数据）
const menuTreeData = ref([]);
// 方法说明：loadMenuTree —— 加载菜单树
async function loadMenuTree() {
  try { menuTreeData.value = toTreeOptions(await getMenuTree()); } catch { menuTreeData.value = []; }
}
// 响应式状态/监听：integrationModal（集成弹窗状态）
const integrationModal = reactive({ open: false, saving: false, id: null });
// 方法说明：emptyIntegrationForm —— empty 集成表单数据
const emptyIntegrationForm = () => ({
  name: '', category: 'storage', provider: 'local', status: 1, remark: '',
  endpoint: '', accessKey: '', secretKey: '', bucket: 'lunarxanadu', useSsl: false,
  mqHost: 'localhost', mqPort: 5672, mqUserName: 'guest', mqPassword: 'guest', mqVirtualHost: '/', mqExchange: 'lunarxanadu.events', mqQueue: 'lunarxanadu.events',
  esUrl: 'http://localhost:9200', esIndex: 'lunarxanadu-logs', esUserName: '', esPassword: '', esApiKey: '',
});
// 响应式状态/监听：integrationForm（集成表单数据）
const integrationForm = reactive(emptyIntegrationForm());

// 方法说明：loadTenants —— 加载租户
async function loadTenants() {
  loading.value = true;
  try {
    const data = await getTenants({ pageIndex: 1, pageSize: 100, keyword: tenantQuery.keyword || undefined });
    tenants.value = data.items || [];
  } catch {} finally { loading.value = false; }
}
// 方法说明：loadPackages —— 加载套餐
async function loadPackages() {
  try { packages.value = (await getTenantPackages()) || []; } catch { packages.value = []; }
}
// 方法说明：loadPlugins —— 加载插件
async function loadPlugins() {
  try { plugins.value = (await getPlugins())?.items || []; } catch { plugins.value = []; }
}
// 方法说明：loadIntegrations —— 加载集成
async function loadIntegrations() {
  loading.value = true;
  try {
    const data = await getIntegrations({ pageIndex: 1, pageSize: 100, keyword: integrationQuery.keyword || undefined, category: integrationQuery.category || undefined });
    integrations.value = data.items || [];
  } catch {} finally { loading.value = false; }
}

// 方法说明：openTenant —— 打开租户
function openTenant(record) {
  tenantModal.id = record?.id || null;
  Object.assign(tenantForm, record ? { name: record.name, code: record.code, packageId: record.packageId, status: record.status, remark: record.remark || '' } : { name: '', code: '', packageId: null, status: 1, remark: '' });
  tenantModal.open = true;
}
// 方法说明：saveTenant —— 保存租户
async function saveTenant() {
  if (!tenantForm.name.trim() || !tenantForm.code.trim()) { message.warning('请填写租户名称和编码'); return; }
  tenantModal.saving = true;
  try {
    if (tenantModal.id) await updateTenant(tenantModal.id, tenantForm); else await createTenant(tenantForm);
    message.success('保存成功'); tenantModal.open = false; loadTenants();
  } catch {} finally { tenantModal.saving = false; }
}
// 方法说明：removeTenant —— 移除租户
function removeTenant(record) {
  Modal.confirm({ title: `确认删除租户「${record.name}」？`, okType: 'danger', onOk: async () => { await deleteTenant(record.id); message.success('删除成功'); loadTenants(); } });
}
// 方法说明：openPackage —— 打开套餐
function openPackage(record) {
  packageModal.id = record?.id || null;
  Object.assign(packageForm, record ? { name: record.name, code: record.code, description: record.description || '', menuIds: record.menuIds || [], status: record.status } : { name: '', code: '', description: '', menuIds: [], status: 1 });
  packageModal.open = true;
}
// 方法说明：savePackage —— 保存套餐
async function savePackage() {
  if (!packageForm.name.trim() || !packageForm.code.trim()) { message.warning('请填写套餐名称和编码'); return; }
  packageModal.saving = true;
  try {
    if (packageModal.id) await updateTenantPackage(packageModal.id, packageForm); else await createTenantPackage(packageForm);
    message.success('保存成功'); packageModal.open = false; loadPackages();
  } catch {} finally { packageModal.saving = false; }
}
// 方法说明：removePackage —— 移除套餐
function removePackage(record) {
  Modal.confirm({ title: `确认删除套餐「${record.name}」？`, okType: 'danger', onOk: async () => { await deleteTenantPackage(record.id); message.success('删除成功'); loadPackages(); } });
}
// 方法说明：handleTogglePlugin —— 处理切换插件
async function handleTogglePlugin(record, checked) {
  try { await togglePlugin(record.id, checked); record.enabled = checked; message.success('操作成功'); } catch {}
}
// 方法说明：openIntegration —— 打开集成
function openIntegration(record) {
  integrationModal.id = record?.id || null;
  Object.assign(integrationForm, emptyIntegrationForm());
  if (record) {
    Object.assign(integrationForm, { name: record.name, category: record.category, provider: record.provider, status: record.status, remark: record.remark || '' });
    try {
      const cfg = JSON.parse(record.configJson || '{}');
      if (record.category === 'storage') {
        Object.assign(integrationForm, { endpoint: cfg.endpoint || '', accessKey: cfg.accessKey || '', secretKey: cfg.secretKey || '', bucket: cfg.bucket || 'lunarxanadu', useSsl: !!cfg.useSsl });
      } else if (record.category === 'mq') {
        Object.assign(integrationForm, { mqHost: cfg.host || 'localhost', mqPort: Number(cfg.port) || 5672, mqUserName: cfg.userName || 'guest', mqPassword: cfg.password || '', mqVirtualHost: cfg.virtualHost || '/', mqExchange: cfg.exchange || 'lunarxanadu.events', mqQueue: cfg.queue || 'lunarxanadu.events' });
      } else {
        Object.assign(integrationForm, { esUrl: cfg.url || 'http://localhost:9200', esIndex: cfg.index || 'lunarxanadu-logs', esUserName: cfg.userName || '', esPassword: cfg.password || '', esApiKey: cfg.apiKey || '' });
      }
    } catch {}
  }
  integrationModal.open = true;
}
// 方法说明：buildIntegrationConfigJson —— 构建集成配置 json
function buildIntegrationConfigJson() {
  if (integrationForm.category === 'storage') {
    return JSON.stringify({
      provider: integrationForm.provider, endpoint: integrationForm.endpoint, accessKey: integrationForm.accessKey,
      secretKey: integrationForm.secretKey, bucket: integrationForm.bucket, useSsl: integrationForm.useSsl,
    });
  }
  if (integrationForm.category === 'mq') {
    return JSON.stringify({
      enabled: integrationForm.status === 1, host: integrationForm.mqHost, port: integrationForm.mqPort,
      userName: integrationForm.mqUserName, password: integrationForm.mqPassword, virtualHost: integrationForm.mqVirtualHost,
      exchange: integrationForm.mqExchange, queue: integrationForm.mqQueue,
    });
  }
  return JSON.stringify({
    enabled: integrationForm.status === 1, url: integrationForm.esUrl, index: integrationForm.esIndex,
    userName: integrationForm.esUserName, password: integrationForm.esPassword, apiKey: integrationForm.esApiKey,
  });
}
// 方法说明：saveIntegration —— 保存集成
async function saveIntegration() {
  if (!integrationForm.name.trim() || !integrationForm.provider.trim()) { message.warning('请填写配置名称和 Provider'); return; }
  integrationModal.saving = true;
  const payload = {
    name: integrationForm.name.trim(),
    category: integrationForm.category,
    provider: integrationForm.provider,
    configJson: buildIntegrationConfigJson(),
    status: integrationForm.status,
    remark: integrationForm.remark,
  };
  try {
    if (integrationModal.id) await updateIntegration(integrationModal.id, payload); else await createIntegration(payload);
    message.success('保存成功'); integrationModal.open = false; loadIntegrations();
  } catch {} finally { integrationModal.saving = false; }
}
// 方法说明：removeIntegration —— 移除集成
function removeIntegration(record) {
  Modal.confirm({ title: `确认删除配置「${record.name}」？`, okType: 'danger', onOk: async () => { await deleteIntegration(record.id); message.success('删除成功'); loadIntegrations(); } });
}

onMounted(async () => {
  await Promise.all([loadTenants(), loadPackages(), loadPlugins(), loadIntegrations(), loadMenuTree()]);
});
</script>

<style scoped>
.tip {
  color: var(--lx-text-secondary);
  font-size: 12px;
}
</style>
