<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/monitor/event/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div data-testid="event-page">
    <a-card class="page-card" :bordered="false" title="Elasticsearch 日志检索">
      <div class="es-row">
        <span class="es-status">状态：{{ esEnabled ? '已启用' : '未启用（请在平台扩展 → 集成配置中启用）' }}</span>
        <a-input v-model:value="esQuery" placeholder="输入检索关键字" allow-clear style="width: 260px" @press-enter="handleEsSearch" />
        <a-button type="primary" :loading="esLoading" @click="handleEsSearch">检索</a-button>
      </div>
      <pre v-if="esResult" class="es-result">{{ esResult }}</pre>
    </a-card>

    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="事件名 / 负载 / 错误"
            allow-clear
            style="width: 240px"
            @press-enter="handleSearch"
          />
          <a-input
            v-model:value="query.eventName"
            placeholder="事件名称"
            allow-clear
            style="width: 200px"
            @press-enter="handleSearch"
          />
          <a-select v-model:value="query.status" placeholder="处理结果" allow-clear style="width: 130px" :options="statusOptions" />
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

      <a-table
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1150 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'status'">
            <a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'payload'">
            <a-tooltip :title="record.payload">
              <span>{{ record.payload || '-' }}</span>
            </a-tooltip>
          </template>
          <template v-else-if="column.key === 'error'">
            <a-tooltip v-if="record.error" :title="record.error">
              <span class="event-error">{{ record.error }}</span>
            </a-tooltip>
            <span v-else>-</span>
          </template>
          <template v-else-if="column.key === 'occurredAt'">{{ formatTime(record.occurredAt) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { getDomainEvents, getElasticsearchStatus, searchElasticsearch } from '../../../api/operations';
import { formatTime } from '../../../utils/format';

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：rows（表格数据）
const rows = ref([]);
// 响应式状态/监听：query（查询）
const query = reactive({ keyword: '', eventName: '', status: undefined });
// 响应式状态/监听：pagination（分页参数）
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
const statusOptions = [
  { value: 1, label: '成功' },
  { value: 0, label: '失败' },
];
const columns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '事件名称', dataIndex: 'eventName', key: 'eventName', width: 220 },
  { title: '结果', dataIndex: 'status', key: 'status', width: 80 },
  { title: '事件负载', dataIndex: 'payload', key: 'payload', width: 320, ellipsis: true },
  { title: '错误信息', dataIndex: 'error', key: 'error', width: 200, ellipsis: true },
  { title: '发生时间', dataIndex: 'occurredAt', key: 'occurredAt', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
];

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getDomainEvents({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      eventName: query.eventName || undefined,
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

// 方法说明：handleReset —— 处理重置
function handleReset() {
  query.keyword = '';
  query.eventName = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// 响应式状态/监听：esEnabled（es 已启用）
const esEnabled = ref(false);
// 响应式状态/监听：esQuery（es 查询）
const esQuery = ref('');
// 响应式状态/监听：esLoading（es 加载状态）
const esLoading = ref(false);
// 响应式状态/监听：esResult（es 结果）
const esResult = ref('');
// 方法说明：loadEsStatus —— 加载 Es 状态
async function loadEsStatus() {
  try { esEnabled.value = !!(await getElasticsearchStatus())?.enabled; } catch { esEnabled.value = false; }
}
// 方法说明：handleEsSearch —— 处理 Es 搜索
async function handleEsSearch() {
  esLoading.value = true;
  try {
    const data = await searchElasticsearch({ q: esQuery.value || undefined, size: 20 });
    esResult.value = typeof data?.raw === 'string' ? data.raw : JSON.stringify(data, null, 2);
  } catch (error) {
    esResult.value = error?.message || '检索失败';
  } finally {
    esLoading.value = false;
  }
}
onMounted(() => {
  loadData();
  loadEsStatus();
});
</script>

<style scoped>
.event-error {
  color: #ff4d4f;
}
.es-row {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
}
.es-status {
  color: var(--lx-text-secondary);
  margin-right: 8px;
}
.es-result {
  margin-top: 12px;
  max-height: 240px;
  overflow: auto;
  white-space: pre-wrap;
  word-break: break-all;
  font-size: 12px;
}
</style>
