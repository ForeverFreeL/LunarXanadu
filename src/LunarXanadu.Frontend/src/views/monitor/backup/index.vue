<!--
  数据库备份管理页（monitor/backup/index.vue）
  业务定位：管理 SQLite 在线备份文件，支持按文件名/备注/创建人关键字分页查询、手动创建备份、
  下载备份文件到本地、将数据库恢复到指定备份点以及删除旧备份。
  交互流程：页面加载时查询备份列表；创建备份后回到第一页刷新；恢复与删除均需危险操作二次确认；
  下载通过接口获取 Blob 后借助临时 a 标签触发浏览器保存并释放对象 URL。
-->
<template>
  <div data-testid="backup-page">
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按关键字筛选；创建备份按钮位于表格工具栏左侧并按 monitor:backup:create 权限显示 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="文件名 / 备注 / 创建人"
            allow-clear
            style="width: 240px"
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
      </div>

      <!-- 备份文件列表：展示文件大小/备注/创建人，并提供下载、恢复、删除操作入口 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1050 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('monitor:backup:create')" type="primary" :loading="creating" data-testid="backup-create" @click="handleCreate">
            <template #icon><PlusOutlined /></template>
            创建备份
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'sizeBytes'">{{ formatSize(record.sizeBytes) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <div class="table-actions">
              <a-button type="link" size="small" @click="handleDownload(record)">下载</a-button>
              <a-button v-if="can('monitor:backup:restore')" type="link" size="small" @click="handleRestore(record)">恢复</a-button>
              <a-button v-if="can('monitor:backup:delete')" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
            </div>
          </template>
        </template>
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createDbBackup,
  deleteDbBackup,
  downloadDbBackup,
  getDbBackups,
  restoreDbBackup,
} from '../../../api/operations';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';

// 用户 store：用于校验创建、恢复、删除备份等按钮的权限码。
const userStore = useUserStore();
// 权限判断辅助函数，传入权限码返回当前用户是否具备该操作权限。
const can = (code) => userStore.hasPermission(code);

// 备份列表查询中的加载标记，控制表格 loading 状态。
const loading = ref(false);
// 创建备份请求进行中的按钮加载标记，防止重复点击触发多次备份。
const creating = ref(false);
// 当前页备份记录列表，字段包含 fileName、sizeBytes、remark、createBy 等。
const rows = ref([]);
// 列表查询条件：keyword 可匹配文件名、备注或创建人。
const query = reactive({ keyword: '' });
// 备份列表分页配置：记录当前页、每页条数与总条数，支持切换每页条数及快速跳页。
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 备份表格列定义：文件名称、格式化大小、备注、创建人、创建时间与固定操作列。
const columns = [
  { title: '备份文件', dataIndex: 'fileName', key: 'fileName', width: 280, ellipsis: true },
  { title: '大小', dataIndex: 'sizeBytes', key: 'sizeBytes', width: 110 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '创建人', dataIndex: 'createBy', key: 'createBy', width: 100 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 190, fixed: 'right' },
];

// 将后端返回的字节数格式化为易读的 B/KB/MB 文本，非法值按 0 处理。
function formatSize(bytes) {
  const value = Number(bytes) || 0;
  // 达到 1 MB 以上按两位小数展示 MB，达到 1 KB 以上按一位小数展示 KB，其余展示字节。
  if (value >= 1024 * 1024) {
    return `${(value / 1024 / 1024).toFixed(2)} MB`;
  }
  if (value >= 1024) {
    return `${(value / 1024).toFixed(1)} KB`;
  }
  return `${value} B`;
}

// 按当前筛选条件与分页参数查询备份列表，并同步分页总数。
async function loadData() {
  loading.value = true;
  try {
    const data = await getDbBackups({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 表格页码或每页条数变化时更新分页参数并重新查询。
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 关键字查询（按钮或回车触发）：回到第一页后加载结果。
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 重置查询条件：清空关键字并回到第一页重新加载。
function handleReset() {
  query.keyword = '';
  pagination.current = 1;
  loadData();
}

// 立即创建一次数据库在线备份：成功后回到第一页查看最新备份记录。
async function handleCreate() {
  creating.value = true;
  try {
    await createDbBackup({});
    message.success('备份成功');
    pagination.current = 1;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    creating.value = false;
  }
}

// 下载指定备份文件：接口返回二进制 Blob 后构造临时链接触发浏览器另存为，完成后回收对象 URL。
async function handleDownload(record) {
  try {
    const blob = await downloadDbBackup(record.id);
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = record.fileName;
    document.body.appendChild(link);
    link.click();
    // 移除临时链接并释放 Blob URL，避免 DOM 残留和内存泄漏。
    link.remove();
    URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 从指定备份恢复数据库：属于覆盖当前数据的危险操作，必须二次确认后调用恢复接口并刷新列表。
function handleRestore(record) {
  Modal.confirm({
    title: `确认恢复到备份「${record.fileName}」？`,
    content: '恢复会覆盖当前数据库内容，请谨慎操作。',
    okText: '恢复',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await restoreDbBackup(record.id);
        message.success('恢复成功');
        loadData();
      } catch {
        // 返回 rejected Promise 保持确认框打开，便于用户重试。
        return Promise.reject(new Error('恢复失败'));
      }
    },
  });
}

// 删除指定备份文件：二次确认后调用删除接口并刷新备份列表。
function handleDelete(record) {
  Modal.confirm({
    title: `确认删除备份「${record.fileName}」？`,
    okText: '删除',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await deleteDbBackup(record.id);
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
