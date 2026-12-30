<!--
  页面说明：系统管理 - 日志归档管理页（src/LunarXanadu.Frontend/src/views/system/log/archive.vue）
  对应后端：Operations API 的日志归档接口（创建归档、分页查询归档记录、下载归档文件）
  核心流程：选择登录/操作日志类型与归档多少天前，调用归档接口把历史日志写入 JSON 文件并从数据库删除；
           下方按文件名/创建人与日志类型分页查询归档记录，并可下载对应的 JSON 归档文件。
-->
<template>
  <div data-testid="archive-page">
  <!-- 页面内容：包含新增归档表单卡片与历史归档记录列表卡片 -->
    <!-- 新增归档区：选择日志类型与归档截止天数，触发归档将日志落盘为 JSON 并删除数据库记录 -->
    <a-card class="page-card" :bordered="false" title="新增日志归档">
      <a-form layout="inline" :model="form" @finish="handleArchive">
        <a-form-item label="日志类型">
          <a-select v-model:value="form.logType" :options="logTypeOptions" style="width: 160px" data-testid="archive-type" />
        </a-form-item>
        <a-form-item label="归档多少天前">
          <a-input-number v-model:value="form.beforeDays" :min="0" :max="3650" style="width: 140px" data-testid="archive-days" />
        </a-form-item>
        <a-form-item>
          <a-button type="primary" :loading="archiving" data-testid="archive-create" @click="handleArchive">
            开始归档
          </a-button>
        </a-form-item>
      </a-form>
      <div class="archive-tip">归档会把指定时间之前的日志写入 JSON 文件并从数据库删除，文件可在下方列表下载。</div>
    </a-card>

    <!-- 归档记录列表区：筛选、分页查看历史归档并下载已生成的归档文件 -->
    <a-card class="page-card" :bordered="false">
      <!-- 归档记录查询条件：文件名/创建人关键字与日志类型筛选 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="文件名 / 创建人"
            allow-clear
            style="width: 220px"
            @press-enter="handleSearch"
          />
          <a-select v-model:value="query.logType" placeholder="日志类型" allow-clear style="width: 140px" :options="logTypeOptions" />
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

      <!-- 归档记录表格：展示日志类型、文件名、记录数、时间范围、创建人与创建时间，操作列提供下载 -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1100 }"
        @change="handleTableChange"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'logType'">
            <a-tag :color="record.logType === 'login' ? 'blue' : 'purple'">
              {{ record.logType === 'login' ? '登录日志' : '操作日志' }}
            </a-tag>
          </template>
          <template v-else-if="column.key === 'minTime'">{{ formatTime(record.minTime) }}</template>
          <template v-else-if="column.key === 'maxTime'">{{ formatTime(record.maxTime) }}</template>
          <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
          <template v-else-if="column.key === 'actions'">
            <a-button type="link" size="small" :loading="downloadingId === record.id" @click="handleDownload(record)">
              下载
            </a-button>
          </template>
        </template>
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：日志归档创建、归档记录分页查询与 JSON 文件下载 =====
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { archiveLogs, downloadLogArchive, getLogArchives } from '../../../api/operations';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

// 日志类型选项：login=登录日志、operation=操作日志，新增归档与列表筛选共用
// 选项由公共字典 log_type 动态加载，数组内容为接口失败时的兜底选项
const logTypeOptions = useDictOptions('log_type', [
  { value: 'login', label: '登录日志' },
  { value: 'operation', label: '操作日志' },
], { valueType: 'string' });

// 新增归档表单：默认归档登录日志、归档 0 天前（即当前时间之前）的日志
const form = reactive({ logType: 'login', beforeDays: 0 });
// 归档提交中标记：驱动“开始归档”按钮 loading，防止重复触发归档任务
const archiving = ref(false);
// 归档记录列表加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页日志归档记录列表，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 正在下载的归档记录 ID：用于对应行下载按钮的 loading 状态与防重复点击
const downloadingId = ref(null);
// 归档列表筛选条件：keyword 模糊匹配文件名/创建人，logType 为日志类型（undefined 表示不限）
const query = reactive({ keyword: '', logType: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});
// 归档记录列定义：ID、日志类型、文件名、记录数、最早/最晚时间、创建人、创建时间与下载操作
const columns = [
  { title: 'ID', dataIndex: 'id', key: 'id', width: 80 },
  { title: '日志类型', dataIndex: 'logType', key: 'logType', width: 110 },
  { title: '文件名', dataIndex: 'fileName', key: 'fileName', width: 280, ellipsis: true },
  { title: '记录数', dataIndex: 'recordCount', key: 'recordCount', width: 90 },
  { title: '最早时间', dataIndex: 'minTime', key: 'minTime', width: 165 },
  { title: '最晚时间', dataIndex: 'maxTime', key: 'maxTime', width: 165 },
  { title: '创建人', dataIndex: 'createBy', key: 'createBy', width: 100 },
  { title: '创建时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: '操作', key: 'actions', width: 90, fixed: 'right' },
];

// 分页加载归档记录：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getLogArchives({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      logType: query.logType || undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 表格分页变化时同步页码与每页条数并重新加载归档记录
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按当前条件重新加载归档记录
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字与日志类型筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.logType = undefined;
  pagination.current = 1;
  loadData();
}

// 执行日志归档：提交日志类型与归档天数，成功后提示归档条数并回到第一页刷新归档列表
async function handleArchive() {
  archiving.value = true;
  try {
    // 调用归档接口：后端把指定时间前的日志导出为 JSON 文件并从数据库删除对应记录
    const data = await archiveLogs({ logType: form.logType, beforeDays: form.beforeDays });
    message.success(`归档成功，共 ${data.recordCount} 条记录`);
    pagination.current = 1;
    loadData();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    archiving.value = false;
  }
}

// 下载归档文件：请求后端返回 Blob 文件流，通过临时 a 标签按记录文件名触发浏览器下载，完成后释放对象 URL
async function handleDownload(record) {
  downloadingId.value = record.id;
  try {
    const blob = await downloadLogArchive(record.id);
    // 将二进制 Blob 转为临时对象 URL，供浏览器下载使用
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = record.fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    // 下载触发后释放对象 URL，避免占用浏览器内存
    URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    downloadingId.value = null;
  }
}

// 页面挂载后加载第一页归档记录
onMounted(loadData);
</script>

<style scoped>
.archive-tip {
  margin-top: 12px;
  font-size: 12px;
  color: var(--lx-text-secondary);
}
</style>
