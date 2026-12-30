<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/plugin-market/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div data-testid="plugin-market-page">
    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="插件名称 / 编码"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.category"
            placeholder="分类"
            allow-clear
            style="width: 150px"
            :options="categoryOptions"
          />
          <a-button type="primary" @click="handleSearch">
            <template #icon><SearchOutlined /></template>
            查询
          </a-button>
          <a-button @click="loadData">
            <template #icon><ReloadOutlined /></template>
            刷新
          </a-button>
        </div>
      </div>

      <a-table
        row-key="code"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1200 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'name'">
            <div class="plugin-name">{{ record.name }}</div>
            <div class="plugin-code">{{ record.code }}</div>
          </template>
          <template v-else-if="column.key === 'category'">
            <a-tag color="blue">{{ record.category }}</a-tag>
          </template>
          <template v-else-if="column.key === 'version'">
            <div>最新：{{ record.latestVersion }}</div>
            <div v-if="record.installed" class="plugin-code">已安装：{{ record.installedVersion }}</div>
          </template>
          <template v-else-if="column.key === 'status'">
            <a-tag v-if="!record.installed" color="default">未安装</a-tag>
            <a-tag v-else-if="record.updateAvailable" color="orange">可升级</a-tag>
            <a-tag v-else color="green">已安装</a-tag>
          </template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button
                v-if="!record.installed && can('system:plugin:update')"
                type="link"
                size="small"
                :data-testid="`market-install-${record.code}`"
                @click="handleInstall(record)"
              >
                安装
              </a-button>
              <a-button
                v-if="record.installed && record.updateAvailable && can('system:plugin:update')"
                type="link"
                size="small"
                :data-testid="`market-upgrade-${record.code}`"
                @click="handleUpgrade(record)"
              >
                升级
              </a-button>
              <a-button type="link" size="small" :data-testid="`market-versions-${record.code}`" @click="openVersions(record)">
                版本历史
              </a-button>
              <a-button
                v-if="record.installed && can('system:plugin:update')"
                type="link"
                size="small"
                danger
                :data-testid="`market-uninstall-${record.code}`"
                @click="handleUninstall(record)"
              >
                卸载
              </a-button>
            </div>
          </template>
        </template>
      </a-table>
    </a-card>

    <a-card class="page-card" :bordered="false" title="外部插件包（ZIP：plugin.json + DLL）">
      <div class="toolbar">
        <div class="toolbar-left">
          <input type="file" accept=".zip" data-testid="plugin-package-file" @change="onPackageFile" />
          <a-button
            v-if="can('system:plugin:update')"
            type="primary"
            :loading="packageInstalling"
            data-testid="plugin-package-install"
            @click="installPackage"
          >
            安装插件包
          </a-button>
          <span class="plugin-code">插件包安装后通过 AssemblyLoadContext 真实加载，可调用 /api/system/plugin-packages/{code}/invoke</span>
        </div>
      </div>
      <a-alert v-if="packageMessage" type="success" show-icon :message="packageMessage" style="margin-top: 12px" data-testid="plugin-package-result" />
    </a-card>

    <a-modal
      v-model:open="versions.open"
      :title="`版本历史：${versions.plugin?.name || ''}`"
      width="720px"
      :footer="null"
      destroy-on-close
    >
      <a-table
        row-key="id"
        size="small"
        :loading="versions.loading"
        :columns="versionColumns"
        :data-source="versions.rows"
        :pagination="false"
        data-testid="market-versions-table"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'isCurrent'">
            <a-tag :color="record.isCurrent ? 'green' : 'default'">{{ record.isCurrent ? '当前版本' : '历史版本' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
        </template>
      </a-table>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  getPluginMarket,
  getPluginVersions,
  installPlugin,
  installPluginPackage,
  uninstallPlugin,
  upgradePlugin,
} from '../../../api/ecosystem';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 方法说明：can —— 权限判断
const can = (code) => userStore.hasPermission(code);

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', category: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
const categoryOptions = [
  { value: '协同办公', label: '协同办公' },
  { value: '第三方集成', label: '第三方集成' },
  { value: '企业集成', label: '企业集成' },
  { value: '数据报表', label: '数据报表' },
  { value: '消息集成', label: '消息集成' },
  { value: '数据可视化', label: '数据可视化' },
];
const columns = [
  { title: '插件', key: 'name', width: 200 },
  { title: '分类', key: 'category', width: 110 },
  { title: '作者', dataIndex: 'author', key: 'author', width: 100 },
  { title: '描述', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '版本', key: 'version', width: 140 },
  { title: '状态', key: 'status', width: 90 },
  { title: '操作', key: 'actions', width: 230, fixed: 'right' },
];
// 响应式状态/监听：packageBase64（套餐 Base64）
const packageBase64 = ref('');
// 响应式状态/监听：packageInstalling（套餐 Installing）
const packageInstalling = ref(false);
// 响应式状态/监听：packageMessage（套餐消息）
const packageMessage = ref('');
// 方法说明：onPackageFile —— 事件套餐文件
function onPackageFile(event) {
  const file = event?.target?.files?.[0];
  packageBase64.value = '';
  packageMessage.value = '';
  if (!file) return;
  const reader = new FileReader();
  reader.onload = () => {
    const result = String(reader.result || '');
    packageBase64.value = result.includes(',') ? result.split(',')[1] : result;
  };
  reader.readAsDataURL(file);
}
// 方法说明：installPackage —— 安装套餐
async function installPackage() {
  if (!packageBase64.value) {
    message.warning('请先选择插件包 ZIP 文件');
    return;
  }
  packageInstalling.value = true;
  try {
    const data = await installPluginPackage({ packageBase64: packageBase64.value });
    packageMessage.value = `插件 ${data.code} v${data.version} 已安装并加载（入口：${data.entryType}）`;
    message.success('安装成功');
    loadData();
  } catch {
    packageMessage.value = '';
  } finally {
    packageInstalling.value = false;
  }
}

const versionColumns = [
  { title: '版本号', dataIndex: 'version', key: 'version', width: 110 },
  { title: '说明', dataIndex: 'changelog', key: 'changelog', ellipsis: true },
  { title: '状态', key: 'isCurrent', width: 100 },
  { title: '创建人', dataIndex: 'createBy', key: 'createBy', width: 90 },
  { title: '创建时间', key: 'createTime', width: 160 },
];

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getPluginMarket({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      category: query.category || undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}
// 方法说明：handleTableChange —— 处理表修改
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 方法说明：handleSearch —— 处理搜索
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 方法说明：handleInstall —— 处理安装
async function handleInstall(record) {
  try {
    await installPlugin(record.code);
    message.success('安装成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 方法说明：handleUpgrade —— 处理 Upgrade
async function handleUpgrade(record) {
  try {
    await upgradePlugin(record.code);
    message.success('升级成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 方法说明：handleUninstall —— 处理卸载
function handleUninstall(record) {
  Modal.confirm({
    title: `确认卸载插件「${record.name}」？`,
    okText: '卸载',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await uninstallPlugin(record.code);
        message.success('卸载成功');
        loadData();
      } catch {
        // 错误提示由拦截器处理。
      }
    },
  });
}
// 响应式状态/监听：versions
const versions = reactive({ open: false, loading: false, plugin: null, rows: [] });
// 方法说明：openVersions —— 打开 Versions
async function openVersions(record) {
  versions.plugin = record;
  versions.rows = [];
  versions.open = true;
  versions.loading = true;
  try {
    versions.rows = (await getPluginVersions(record.code)) || [];
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    versions.loading = false;
  }
}

onMounted(loadData);
</script>

<style scoped>
.plugin-name {
  font-weight: 600;
}
.plugin-code {
  color: var(--lx-text-secondary, #8c8c8c);
  font-size: 12px;
}
</style>
