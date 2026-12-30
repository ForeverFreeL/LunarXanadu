<!--
  事件与日志监控页（monitor/event/index.vue）
  业务定位：分两块展示运维观测能力：上方为 Elasticsearch 日志检索面板（显示集成启用状态、按关键字检索并输出原始结果），
  下方为进程内领域事件持久化记录列表（支持按关键字、事件名、处理结果筛选分页）。
  交互流程：挂载时加载领域事件列表与 ES 状态；ES 检索最多返回 20 条并格式化展示，失败时在结果区给出错误信息。
-->
<template>
  <div data-testid="event-page">
    <!-- Elasticsearch 日志检索卡片：展示集成启用状态、关键字输入与原始检索结果 -->
    <a-card class="page-card" :bordered="false" title="Elasticsearch 日志检索">
      <div class="es-row">
        <span class="es-status">状态：{{ esEnabled ? '已启用' : '未启用（请在平台扩展 → 集成配置中启用）' }}</span>
        <a-input v-model:value="esQuery" placeholder="输入检索关键字" allow-clear style="width: 260px" @press-enter="handleEsSearch" />
        <a-button type="primary" :loading="esLoading" @click="handleEsSearch">检索</a-button>
      </div>
      <pre v-if="esResult" class="es-result">{{ esResult }}</pre>
    </a-card>

    <!-- 领域事件记录卡片：筛选工具栏与事件持久化明细表格 -->
    <a-card class="page-card" :bordered="false">
      <!-- 事件查询工具栏：按通用关键字、事件名称、处理结果筛选 -->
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

      <!-- 领域事件列表：负载与错误信息超长时以 Tooltip 展示全文 -->
      <app-data-table @refresh="loadData"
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
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { getDomainEvents, getElasticsearchStatus, searchElasticsearch } from '../../../api/operations';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

// 领域事件列表加载中的标记，控制事件表格 loading。
const loading = ref(false);
// 当前页领域事件记录，包含事件名、处理结果、负载、错误与时间等字段。
const rows = ref([]);
// 领域事件筛选条件：keyword 模糊匹配事件名/负载/错误，eventName 精确按事件名称过滤，status 为处理结果（1 成功/0 失败）。
const query = reactive({ keyword: '', eventName: '', status: undefined });
// 事件列表分页配置：维护当前页、每页条数、总数及快速跳页选项。
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 处理结果筛选选项：1 成功、0 失败。
// 选项由公共字典 success_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('success_status', [
  { value: 1, label: '成功' },
  { value: 0, label: '失败' },
], { valueType: 'number' });
// 领域事件表格列定义：ID、事件名、结果、负载、错误信息、发生时间与创建时间。
const columns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '事件名称', dataIndex: 'eventName', key: 'eventName', width: 220 },
  { title: '结果', dataIndex: 'status', key: 'status', width: 80 },
  { title: '事件负载', dataIndex: 'payload', key: 'payload', width: 320, ellipsis: true },
  { title: '错误信息', dataIndex: 'error', key: 'error', width: 200, ellipsis: true },
  { title: '发生时间', dataIndex: 'occurredAt', key: 'occurredAt', width: 165 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
];

// 加载领域事件分页列表：透传三项筛选条件，并同步表格数据与分页总数。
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

// 事件表格页码或每页条数变更：更新分页参数并重新拉取数据。
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 事件查询（按钮或输入框回车）：重置到第一页后按当前条件加载。
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空事件筛选条件（关键字、事件名、处理结果），回到第一页重新加载。
function handleReset() {
  query.keyword = '';
  query.eventName = '';
  query.status = undefined;
  pagination.current = 1;
  loadData();
}

// ES 集成是否已启用，由后端状态接口返回，用于在页面顶部展示提示。
const esEnabled = ref(false);
// ES 检索关键字输入框绑定值，留空时查询全部最近日志。
const esQuery = ref('');
// ES 检索请求进行中的加载标记，控制检索按钮 loading。
const esLoading = ref(false);
// ES 检索结果展示文本：优先使用后端 raw 字符串，否则格式化 JSON；失败时写入错误信息。
const esResult = ref('');
// 查询 Elasticsearch 集成状态：仅取 enabled 布尔值，请求失败按未启用处理。
async function loadEsStatus() {
  try { esEnabled.value = !!(await getElasticsearchStatus())?.enabled; } catch { esEnabled.value = false; }
}
// 执行 ES 日志检索：最多取 20 条，后端返回 raw 字符串则原样展示，否则 JSON 美化两空格缩进；异常时在结果区显示错误。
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
  // 首屏同时加载领域事件列表与 ES 集成状态。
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
