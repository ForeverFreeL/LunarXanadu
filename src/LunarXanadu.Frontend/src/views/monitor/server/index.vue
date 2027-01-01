<!--
  服务器状态监控页（monitor/server/index.vue）
  业务定位：展示后端进程所在服务器的实时运行指标，包括 CPU 使用率、工作集/私有/GC 堆内存、可用内存上限、
  进程运行时长、线程数，以及主机名、进程 ID、操作系统、运行时、CPU 核心数、启动/服务器时间与各磁盘容量使用率。
  交互流程：页面挂载后调用 getServerMonitor 获取快照，用户可点击“刷新”重新采样；运行时长按秒换算为天/时/分/秒展示。
-->
<template>
  <div data-testid="server-monitor">
    <!-- 核心指标卡片区：CPU、内存、GC 堆与运行时长四项统计 -->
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

    <!-- 服务器基础信息卡片：展示主机、运行时与进程时间等描述项，刷新按钮统一放在下方表格工具栏左侧 -->
    <a-card class="page-card" :bordered="false" title="服务器信息">
      <a-spin :spinning="loading">
        <a-descriptions :column="isMobile ? 1 : 2" bordered size="small">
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

    <!-- 磁盘信息卡片：逐盘展示文件系统、总容量、可用空间与使用率进度条 -->
    <a-card class="page-card" title="磁盘信息" :bordered="false">
      <app-data-table @refresh="loadData"
        row-key="name"
        size="small"
        :columns="diskColumns"
        :data-source="monitor.disks || []"
        :pagination="false"
      >
        <!-- 页面级刷新按钮放在磁盘表格工具栏左侧，点击后重新采样整页服务器监控数据 -->
        <template #toolbar-buttons>
          <a-button :loading="loading" data-testid="server-refresh" @click="loadData">
            <template #icon><ReloadOutlined /></template>
            刷新
          </a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'usagePercent'">
            <a-progress :percent="Math.min(100, record.usagePercent || 0)" size="small" />
          </template>
        </template>
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from 'vue';
import { ReloadOutlined } from '@ant-design/icons-vue';
import { getServerMonitor } from '../../../api/operations';
import { formatTime } from '../../../utils/format';
import { useIsMobile } from '../../../composables/useResponsive';

// 是否手机视口（≤768px）：服务器基础信息描述列表在手机端改为单列，提升可读性。
const isMobile = useIsMobile();
// 服务器监控数据请求中的加载标记，驱动刷新按钮与描述区 Spin。
const loading = ref(false);
// 服务器监控快照：后端进程与主机信息、CPU/内存指标、线程数及磁盘列表。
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
// 磁盘表格列定义：盘符、文件系统、总容量、可用容量及使用率进度条列。
const diskColumns = [
  { title: '盘符', dataIndex: 'name', key: 'name', width: 120 },
  { title: '文件系统', dataIndex: 'driveFormat', key: 'driveFormat', width: 120 },
  { title: '总容量(GB)', dataIndex: 'totalGb', key: 'totalGb', width: 130 },
  { title: '可用(GB)', dataIndex: 'freeGb', key: 'freeGb', width: 130 },
  { title: '使用率', dataIndex: 'usagePercent', key: 'usagePercent', width: 220 },
];

// 将后端返回的进程运行秒数换算为“X天 X小时 X分 X秒”可读文本，负数或空值按 0 处理。
const uptimeText = computed(() => {
  const total = Math.max(0, Math.floor(monitor.uptimeSeconds || 0));
  // 依次拆出天、小时、分钟与剩余秒数，避免单位换算错误。
  const days = Math.floor(total / 86400);
  const hours = Math.floor((total % 86400) / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const seconds = total % 60;
  return `${days}天 ${hours}小时 ${minutes}分 ${seconds}秒`;
});

// 拉取最新服务器监控快照并合并进 monitor；disks 单独兜底为空数组，避免表格收到空引用。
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
