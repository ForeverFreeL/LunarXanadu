<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/monitor/server/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div data-testid="server-monitor">
    <a-row :gutter="16">
      <a-col :xs="24" :sm="12" :lg="6">
        <a-card class="page-card" :bordered="false">
          <a-statistic title="CPU 使用率" :value="monitor.cpuUsagePercent" suffix="%" :precision="2" />
          <a-progress :percent="Math.min(100, monitor.cpuUsagePercent || 0)" :show-info="false" size="small" />
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :lg="6">
        <a-card class="page-card" :bordered="false">
          <a-statistic title="工作集内存" :value="monitor.workingSetMb" suffix="MB" :precision="2" />
          <div class="sub-text">私有内存 {{ monitor.privateMemoryMb }} MB</div>
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :lg="6">
        <a-card class="page-card" :bordered="false">
          <a-statistic title="GC 堆内存" :value="monitor.gcHeapMb" suffix="MB" :precision="2" />
          <div class="sub-text">可用内存上限 {{ monitor.totalAvailableMemoryMb }} MB</div>
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :lg="6">
        <a-card class="page-card" :bordered="false">
          <a-statistic title="运行时长" :value="uptimeText" />
          <div class="sub-text">线程数 {{ monitor.threadCount }}</div>
        </a-card>
      </a-col>
    </a-row>

    <a-card class="page-card" :bordered="false">
      <div class="toolbar">
        <div class="toolbar-left">
          <span class="card-title">服务器信息</span>
        </div>
        <a-button :loading="loading" data-testid="server-refresh" @click="loadData">
          <template #icon><ReloadOutlined /></template>
          刷新
        </a-button>
      </div>
      <a-spin :spinning="loading">
        <a-descriptions :column="2" bordered size="small">
          <a-descriptions-item label="主机名">{{ monitor.machineName || '-' }}</a-descriptions-item>
          <a-descriptions-item label="进程 ID">{{ monitor.processId || '-' }}</a-descriptions-item>
          <a-descriptions-item label="操作系统">{{ monitor.osDescription || '-' }}</a-descriptions-item>
          <a-descriptions-item label="运行时">{{ monitor.frameworkDescription || '-' }}</a-descriptions-item>
          <a-descriptions-item label="CPU 核心数">{{ monitor.processorCount || '-' }}</a-descriptions-item>
          <a-descriptions-item label="启动时间">{{ formatTime(monitor.startTime) }}</a-descriptions-item>
          <a-descriptions-item label="服务器时间">{{ formatTime(monitor.serverTime) }}</a-descriptions-item>
          <a-descriptions-item label="状态">运行中</a-descriptions-item>
        </a-descriptions>
      </a-spin>
    </a-card>

    <a-card class="page-card" title="磁盘信息" :bordered="false">
      <a-table
        row-key="name"
        size="small"
        :columns="diskColumns"
        :data-source="monitor.disks || []"
        :pagination="false"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'usagePercent'">
            <a-progress :percent="Math.min(100, record.usagePercent || 0)" size="small" />
          </template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { ReloadOutlined } from '@ant-design/icons-vue';
import { getServerMonitor } from '../../../api/operations';
import { formatTime } from '../../../utils/format';

// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：monitor
const monitor = reactive({
  machineName: '',
  osDescription: '',
  frameworkDescription: '',
  processorCount: 0,
  processId: 0,
  serverTime: null,
  startTime: null,
  uptimeSeconds: 0,
  cpuUsagePercent: 0,
  workingSetMb: 0,
  privateMemoryMb: 0,
  gcHeapMb: 0,
  threadCount: 0,
  totalAvailableMemoryMb: 0,
  disks: [],
});
const diskColumns = [
  { title: '盘符', dataIndex: 'name', key: 'name', width: 120 },
  { title: '文件系统', dataIndex: 'driveFormat', key: 'driveFormat', width: 120 },
  { title: '总容量(GB)', dataIndex: 'totalGb', key: 'totalGb', width: 130 },
  { title: '可用(GB)', dataIndex: 'freeGb', key: 'freeGb', width: 130 },
  { title: '使用率', dataIndex: 'usagePercent', key: 'usagePercent', width: 220 },
];

// 响应式状态/监听：uptimeText
const uptimeText = computed(() => {
  const total = Math.max(0, Math.floor(monitor.uptimeSeconds || 0));
  const days = Math.floor(total / 86400);
  const hours = Math.floor((total % 86400) / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const seconds = total % 60;
  return `${days}天 ${hours}小时 ${minutes}分 ${seconds}秒`;
});

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getServerMonitor();
    Object.assign(monitor, data || {});
    monitor.disks = data?.disks || [];
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

onMounted(loadData);
</script>

<style scoped>
.sub-text {
  margin-top: 8px;
  font-size: 12px;
  color: var(--lx-text-secondary);
}
.card-title {
  font-weight: 500;
}
</style>
