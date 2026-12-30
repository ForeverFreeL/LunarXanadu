<!--
  页面说明：系统管理 - 操作日志查看页（src/LunarXanadu.Frontend/src/views/system/log/operation.vue）
  对应后端：system API 的 /system/logs/operation 系列接口（分页查询、导出 CSV、清空日志）
  核心流程：按账号/模块/动作/路径关键字、模块名与执行结果分页筛选接口操作审计记录，
           展示 HTTP 方法、路径、状态码、耗时、IP、错误信息与 TraceId；支持按当前筛选导出 CSV 与清空全部操作日志。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false">
      <!-- 查询条件栏：按关键字/模块/执行结果筛选；导出与清空按钮位于表格工具栏左侧，分别按 system:log:operation、system:log:clear 权限控制 -->
      <div class="toolbar">
        <div class="toolbar-left">
          <a-input
            v-model:value="query.keyword"
            placeholder="账号 / 模块 / 动作 / 路径"
            allow-clear
            style="width: 230px"
            @press-enter="handleSearch"
          />
          <a-input
            v-model:value="query.module"
            placeholder="模块"
            allow-clear
            style="width: 140px"
            @press-enter="handleSearch"
          />
          <a-select
            v-model:value="query.success"
            placeholder="执行结果"
            allow-clear
            style="width: 130px"
            :options="successOptions"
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

      <!-- 操作日志分页表格：展示账号、模块、动作、HTTP 方法、路径、结果、状态码、耗时、IP、错误信息、操作时间与 TraceId -->
      <app-data-table @refresh="loadData"
        row-key="id"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        :scroll="{ x: 1450 }"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button v-if="can('system:log:operation')" data-testid="operation-log-export" @click="handleExport">
            <template #icon><DownloadOutlined /></template>
            导出
          </a-button>
          <a-button v-if="can('system:log:clear')" danger @click="handleClear">
            <template #icon><DeleteOutlined /></template>
            清空操作日志
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'success'">
            <a-tag :color="record.success ? 'green' : 'red'">{{ record.success ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'createTime'">
            {{ formatTime(record.createTime) }}
          </template>
        </template>
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑：操作日志分页筛选、CSV 导出与全部清空 =====
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { DeleteOutlined, DownloadOutlined, ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { clearOperationLogs, exportOperationLogs, getOperationLogs } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

const userStore = useUserStore();
// 权限判断：按权限码查询当前用户是否具备对应操作权限，用于控制导出/清空按钮显隐
const can = (code) => userStore.hasPermission(code);

// 操作日志加载中标记：请求期间驱动表格 loading 遮罩
const loading = ref(false);
// 当前页操作日志列表数据，由 loadData 按分页与筛选条件获取
const rows = ref([]);
// 列表筛选条件：keyword 模糊匹配账号/模块/动作/路径，module 精确筛选模块，success 为执行结果
const query = reactive({ keyword: '', module: '', success: undefined });
// 表格分页配置：current/pageSize 传给后端分页接口，total 由接口返回，支持切换每页条数与快速跳页
const pagination = reactive({
  current: 1,
  pageSize: 10,
  total: 0,
  showSizeChanger: true,
  showQuickJumper: true,
  showTotal: (total) => `共 ${total} 条`,
});

// 执行结果筛选选项：true=成功、false=失败
// 选项由公共字典 log_success 动态加载，数组内容为接口失败时的兜底选项
const successOptions = useDictOptions('log_success', [
  { value: true, label: '成功' },
  { value: false, label: '失败' },
], { valueType: 'boolean' });
// 操作日志列定义：账号、模块、动作、方法、路径、结果、状态码、耗时、IP、错误信息、操作时间与 TraceId
const columns = [
  { title: '账号', dataIndex: 'account', key: 'account', width: 110 },
  { title: '模块', dataIndex: 'module', key: 'module', width: 110 },
  { title: '动作', dataIndex: 'action', key: 'action', width: 140 },
  { title: '方法', dataIndex: 'httpMethod', key: 'httpMethod', width: 80 },
  { title: '路径', dataIndex: 'path', key: 'path', width: 220, ellipsis: true },
  { title: '结果', dataIndex: 'success', key: 'success', width: 80 },
  { title: '状态码', dataIndex: 'statusCode', key: 'statusCode', width: 80 },
  { title: '耗时(ms)', dataIndex: 'durationMs', key: 'durationMs', width: 90 },
  { title: 'IP', dataIndex: 'ip', key: 'ip', width: 130 },
  { title: '错误信息', dataIndex: 'errorMessage', key: 'errorMessage', width: 180, ellipsis: true },
  { title: '操作时间', dataIndex: 'createTime', key: 'createTime', width: 165 },
  { title: 'TraceId', dataIndex: 'traceId', key: 'traceId', width: 200, ellipsis: true },
];

// 分页加载操作日志：携带页码、每页条数与筛选条件，空值转 undefined，异常由拦截器提示
async function loadData() {
  loading.value = true;
  try {
    const data = await getOperationLogs({
      pageIndex: pagination.current,
      pageSize: pagination.pageSize,
      keyword: query.keyword || undefined,
      module: query.module || undefined,
      success: query.success ?? undefined,
    });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 表格分页变化时同步页码与每页条数并重新加载
function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

// 点击查询或回车：回到第一页按当前条件重新加载操作日志
function handleSearch() {
  pagination.current = 1;
  loadData();
}

// 清空关键字、模块与执行结果筛选并回到第一页，重新加载默认列表
function handleReset() {
  query.keyword = '';
  query.module = '';
  query.success = undefined;
  pagination.current = 1;
  loadData();
}

// 导出操作日志：按当前筛选条件请求 CSV Blob，通过临时链接触发浏览器下载
async function handleExport() {
  try {
    // 将当前关键字、模块与结果筛选传给导出接口，保证导出范围与列表一致
    const blob = await exportOperationLogs({ keyword: query.keyword || undefined, module: query.module || undefined, success: query.success ?? undefined });
    // 根据 Blob 生成临时下载地址并自动点击链接触发保存，随后释放 URL
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `operation_logs_${Date.now()}.csv`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  } catch {
    // 错误提示由拦截器处理。
  }
}

// 清空全部操作日志：弹出不可恢复的二次确认，确认后调用清空接口并回到第一页刷新列表
function handleClear() {
  Modal.confirm({
    title: '确认清空全部操作日志？',
    content: '清空后无法恢复。',
    okText: '清空',
    okType: 'danger',
    cancelText: '取消',
    onOk: async () => {
      try {
        await clearOperationLogs();
        message.success('清空成功');
        pagination.current = 1;
        loadData();
      } catch {
        return Promise.reject(new Error('清空失败'));
      }
    },
  });
}

// 页面挂载后加载第一页操作日志
onMounted(loadData);
</script>

<style scoped>
.log-actions {
  display: flex;
  gap: 8px;
}
</style>
