<!--
  页面说明：系统管理 - 插件市场与外部插件包安装页（src/LunarXanadu.Frontend/src/views/system/plugin-market/index.vue）
  对应后端：Ecosystem API 的插件市场接口（市场列表、版本历史、安装、升级、卸载）与 /system/plugin-packages/install 外部插件包安装接口
  核心流程：按名称/编码与分类分页浏览插件市场，展示最新版本/已安装版本及未安装/可升级/已安装状态；
           支持安装、升级、卸载（二次确认）、查看版本历史弹窗；下方可选择 ZIP 插件包（plugin.json + DLL）转 Base64 上传安装并展示安装结果。
-->
<template>
  <div data-testid="plugin-market-page">
  <!-- 页面内容：插件市场表格、外部插件包安装区与版本历史弹窗 -->
    <a-card class="page-card" :bordered="false">
      <!-- 插件市场查询栏：名称/编码关键字与分类筛选，支持刷新列表 -->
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

      <!-- 插件市场分页表格：展示插件名称与编码、分类、作者、描述、版本状态（未安装/可升级/已安装）及操作列 -->
      <app-data-table @refresh="loadData"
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
      </app-data-table>
    </a-card>

    <!-- 外部插件包安装区：选择本地 ZIP 插件包上传安装，由后端真实加载程序集并提供调用入口 -->
    <a-card class="page-card" :bordered="false" title="外部插件包（ZIP：plugin.json + DLL）">
      <div class="toolbar">
        <div class="toolbar-left">
          <!-- 本地 ZIP 文件选择器：仅接受 .zip，选中后在浏览器端读取为 Base64 供上传 -->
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

    <!-- 已加载外部插件包：列出当前进程加载的插件，支持调用动作与卸载 -->
    <a-card class="page-card" :bordered="false" title="已加载外部插件包">
      <app-data-table
        row-key="code"
        size="small"
        :loading="loadedLoading"
        :columns="loadedColumns"
        :data-source="loadedPlugins"
        :pagination="false"
        data-testid="plugin-loaded-table"
      >
        <template #toolbar-buttons>
          <a-button size="small" :loading="loadedLoading" @click="loadLoadedPlugins">刷新已加载插件</a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'actions'">
            <a-button type="link" size="small" @click="openInvoke(record)">调用动作</a-button>
            <a-button
              v-if="can('system:plugin:update')"
              type="link"
              size="small"
              danger
              :data-testid="`loaded-plugin-uninstall-${record.code}`"
              @click="handleUninstallPackage(record)"
            >
              卸载
            </a-button>
          </template>
        </template>
      </app-data-table>
    </a-card>

    <!-- 插件动作调用弹窗：选择动作名并填写结构化参数键值对，调用成功后显示返回消息 -->
    <a-modal
      v-model:open="invokeModal.open"
      :title="`调用插件动作：${invokeModal.code}`"
      :confirm-loading="invokeModal.loading"
      width="680px"
      destroy-on-close
      @ok="handleInvoke"
    >
      <a-form layout="vertical">
        <a-form-item label="动作名称" required>
          <a-input v-model:value="invokeModal.action" :maxlength="64" placeholder="例如 echo" data-testid="plugin-invoke-action" />
        </a-form-item>
        <a-form-item label="调用参数">
          <key-value-editor
            v-model="invokeModal.payloadMap"
            :typed="true"
            key-placeholder="参数名"
            value-placeholder="参数值"
            add-label="添加参数"
            data-testid="plugin-invoke-payload"
          />
        </a-form-item>
      </a-form>
      <a-alert v-if="invokeModal.result" type="success" show-icon :message="invokeModal.result" style="margin-top: 12px" data-testid="plugin-invoke-result" />
    </a-modal>

    <!-- 版本历史弹窗：展示指定插件的全部版本、更新说明、当前版本标记与创建信息 -->
    <a-modal
      v-model:open="versions.open"
      :title="`版本历史：${versions.plugin?.name || ''}`"
      width="1160px"
      :footer="null"
      destroy-on-close
      wrap-class-name="lx-form-modal"
    >
      <app-data-table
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
      </app-data-table>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：插件市场浏览、安装/升级/卸载、版本历史与 ZIP 插件包上传 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  getLoadedPlugins,
  getPluginMarket,
  getPluginVersions,
  installPlugin,
  installPluginPackage,
  invokePluginPackage,
  uninstallPlugin,
  uninstallPluginPackage,
  upgradePlugin,
} from '../../../api/ecosystem';
import KeyValueEditor from '../../../components/KeyValueEditor.vue';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制安装/升级/卸载按钮显隐
const can = (code) => userStore.hasPermission(code);

// 插件市场列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页插件市场列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 市场筛选条件：keyword 模糊匹配插件名称/编码，category 为插件分类
const query = reactive({ keyword: '', category: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 插件分类选项：协同办公、第三方集成、企业集成、数据报表、消息集成与数据可视化
const categoryOptions = [
  { value: '协同办公', label: '协同办公' },
  { value: '第三方集成', label: '第三方集成' },
  { value: '企业集成', label: '企业集成' },
  { value: '数据报表', label: '数据报表' },
  { value: '消息集成', label: '消息集成' },
  { value: '数据可视化', label: '数据可视化' },
];
// 插件列表列定义：插件名称与编码、分类、作者、描述、最新/已安装版本、安装状态与固定右侧操作列
const columns = [
  { title: '插件', key: 'name', width: 200 },
  { title: '分类', key: 'category', width: 110 },
  { title: '作者', dataIndex: 'author', key: 'author', width: 100 },
  { title: '描述', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '版本', key: 'version', width: 140 },
  { title: '状态', key: 'status', width: 90 },
  { title: '操作', key: 'actions', width: 230, fixed: 'right' },
];
// 所选 ZIP 插件包读取得到的 Base64 字符串（已去掉 DataURL 前缀），为空表示未选择或读取失败
const packageBase64 = ref('');
// 插件包上传安装中标记：控制“安装插件包”按钮 loading
const packageInstalling = ref(false);
// 插件包安装成功后的结果提示文本（包含插件编码、版本与入口类型），安装失败时清空
const packageMessage = ref('');
// 选择插件包文件：重置旧状态并用 FileReader 把 ZIP 读取为 DataURL，截取 base64 载荷部分保存
function onPackageFile(event) {
  const file = event?.target?.files?.[0];
  packageBase64.value = '';
  packageMessage.value = '';
  if (!file) return;
  const reader = new FileReader();
  reader.onload = () => {
    // FileReader 读取结果是 DataURL 格式（data:...;base64,xxxx），只保留逗号后的 Base64 内容
    const result = String(reader.result || '');
    packageBase64.value = result.includes(',') ? result.split(',')[1] : result;
  };
  reader.readAsDataURL(file);
}
// 上传安装插件包：校验已读取到 Base64 后调用后端安装接口，成功后展示插件编码、版本与入口类型并刷新市场列表
async function installPackage() {
  if (!packageBase64.value) {
    message.warning('请先选择插件包 ZIP 文件');
    return;
  }
  packageInstalling.value = true;
  try {
    // 将 Base64 插件包提交后端校验并真实加载程序集
    const data = await installPluginPackage({ packageBase64: packageBase64.value });
    packageMessage.value = `插件 ${data.code} v${data.version} 已安装并加载（入口：${data.entryType}）`;
    message.success('安装成功');
    loadData();
    loadLoadedPlugins();
  } catch {
    packageMessage.value = '';
  } finally {
    packageInstalling.value = false;
  }
}

// 已加载外部插件包列表与动作调用状态：loadedPlugins 展示当前进程加载的插件，invokeModal 维护调用弹窗
const loadedPlugins = ref([]);
const loadedLoading = ref(false);
const loadedColumns = [
  { title: '插件编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '版本', dataIndex: 'version', key: 'version', width: 100 },
  { title: '入口类型', dataIndex: 'entryType', key: 'entryType', ellipsis: true },
  { title: '操作', key: 'actions', width: 180, fixed: 'right' },
];
const invokeModal = reactive({ open: false, loading: false, code: '', action: 'echo', payloadMap: {}, result: '' });

// 加载当前进程已加载的外部插件包列表
async function loadLoadedPlugins() {
  loadedLoading.value = true;
  try {
    loadedPlugins.value = (await getLoadedPlugins()) || [];
  } catch {
    loadedPlugins.value = [];
  } finally {
    loadedLoading.value = false;
  }
}

// 打开动作调用弹窗：重置动作名、参数键值对与上次结果
function openInvoke(record) {
  invokeModal.code = record.code;
  invokeModal.action = 'echo';
  invokeModal.payloadMap = {};
  invokeModal.result = '';
  invokeModal.open = true;
}

// 调用插件动作：把结构化参数序列化为字符串传给后端插件实例，成功后展示返回消息
async function handleInvoke() {
  if (!invokeModal.action.trim()) {
    message.warning('请填写动作名称');
    return;
  }
  invokeModal.loading = true;
  try {
    const payload = JSON.stringify(invokeModal.payloadMap || {});
    const data = await invokePluginPackage(invokeModal.code, { action: invokeModal.action.trim(), payload });
    invokeModal.result = data?.message || '调用成功';
    message.success('调用成功');
  } catch {
    // 错误提示由响应拦截器统一处理
  } finally {
    invokeModal.loading = false;
  }
}

// 卸载已加载外部插件包：二次确认后调用后端卸载并刷新已加载列表与市场列表
function handleUninstallPackage(record) {
  Modal.confirm({
    title: `确认卸载外部插件包「${record.code}」？`,
    okText: '卸载',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      await uninstallPluginPackage(record.code);
      message.success('卸载成功');
      loadLoadedPlugins();
      loadData();
    },
  });
}

const versionColumns = [
  { title: '版本号', dataIndex: 'version', key: 'version', width: 110 },
  { title: '说明', dataIndex: 'changelog', key: 'changelog', ellipsis: true },
  { title: '状态', key: 'isCurrent', width: 100 },
  { title: '创建人', dataIndex: 'createBy', key: 'createBy', width: 90 },
  { title: '创建时间', key: 'createTime', width: 160 },
];

// 分页加载插件市场：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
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
// 表格分页变化时同步页码与每页条数并重新加载插件列表
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}
// 点击查询或回车：回到第一页按当前条件重新加载插件市场
function handleSearch() {
  pagination.current = 1;
  loadData();
}
// 安装插件：按插件编码调用安装接口，成功后提示并刷新列表以更新安装状态
async function handleInstall(record) {
  try {
    await installPlugin(record.code);
    message.success('安装成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 升级插件：按插件编码调用升级接口到最新版本，成功后提示并刷新列表
async function handleUpgrade(record) {
  try {
    await upgradePlugin(record.code);
    message.success('升级成功');
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  }
}
// 卸载插件：二次确认后按插件编码调用卸载接口，成功后刷新市场列表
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
// 版本历史弹窗状态：open 控制显隐、loading 列表加载中、plugin 当前查看的插件、rows 历史版本记录
const versions = reactive({ open: false, loading: false, plugin: null, rows: [] });
// 打开版本历史弹窗：记录目标插件并清空旧列表，打开后请求该插件的全部历史版本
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

// 页面挂载后加载第一页插件市场数据与已加载外部插件包列表
onMounted(() => {
  loadData();
  loadLoadedPlugins();
});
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
