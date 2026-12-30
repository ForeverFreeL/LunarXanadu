<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/screen/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div class="screen-page" data-testid="screen-page">
    <div class="screen-header">
      <div>
        <div class="screen-title">LunarXanadu 数据大屏</div>
        <div class="screen-subtitle">实时运营概览</div>
      </div>
      <div class="screen-time">{{ nowText }}</div>
    </div>

    <div class="stat-grid">
      <div v-for="item in statCards" :key="item.label" class="stat-card" :data-testid="`screen-stat-${item.key}`">
        <div class="stat-label">{{ item.label }}</div>
        <div class="stat-value" :style="{ color: item.color }">{{ item.value }}</div>
      </div>
    </div>

    <div class="chart-panel">
      <div class="panel-title">最近 7 天登录成功趋势</div>
      <div ref="chartRef" class="screen-chart" data-testid="screen-chart" />
    </div>

    <div v-if="overview.goviewUrl" class="goview-panel">
      <div class="panel-title">GoView 大屏集成</div>
      <iframe class="goview-frame" :src="overview.goviewUrl" title="GoView 大屏" data-testid="goview-frame" />
    </div>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, nextTick, onMounted, onUnmounted, reactive, ref } from 'vue';
import * as echarts from 'echarts';
import { getScreenOverview } from '../../api/ecosystem';

// 响应式状态/监听：overview（概览）
const overview = reactive({
  userCount: 0,
  roleCount: 0,
  onlineCount: 0,
  todayLoginCount: 0,
  loginTotal: 0,
  noticeCount: 0,
  pendingTaskCount: 0,
  goviewUrl: '',
  loginTrend: [],
});
// 响应式状态/监听：nowText
const nowText = ref('');
// 响应式状态/监听：chartRef（图表 Ref）
const chartRef = ref();
let chart = null;

// 响应式状态/监听：statCards
const statCards = computed(() => [
  { key: 'users', label: '用户总数', value: overview.userCount, color: '#38bdf8' },
  { key: 'roles', label: '角色数量', value: overview.roleCount, color: '#a78bfa' },
  { key: 'online', label: '在线用户', value: overview.onlineCount, color: '#34d399' },
  { key: 'today-login', label: '今日登录', value: overview.todayLoginCount, color: '#fbbf24' },
  { key: 'total-login', label: '累计登录', value: overview.loginTotal, color: '#f472b6' },
  { key: 'notices', label: '已发布公告', value: overview.noticeCount, color: '#60a5fa' },
  { key: 'tasks', label: '待处理任务', value: overview.pendingTaskCount, color: '#fb7185' },
]);

// 方法说明：updateTime —— 更新时间
function updateTime() {
  nowText.value = new Date().toLocaleString('zh-CN', { hour12: false });
}
// 方法说明：renderChart —— 渲染图表
function renderChart() {
  if (!chartRef.value) return;
  chart = chart || echarts.init(chartRef.value);
  chart.setOption({
    tooltip: { trigger: 'axis' },
    grid: { left: 40, right: 24, top: 30, bottom: 30 },
    xAxis: {
      type: 'category',
      data: overview.loginTrend.map((item) => item.date),
      axisLine: { lineStyle: { color: '#334155' } },
      axisLabel: { color: '#94a3b8' },
    },
    yAxis: {
      type: 'value',
      minInterval: 1,
      axisLabel: { color: '#94a3b8' },
      splitLine: { lineStyle: { color: 'rgba(148,163,184,0.15)' } },
    },
    series: [
      {
        name: '登录成功',
        type: 'line',
        smooth: true,
        symbolSize: 8,
        data: overview.loginTrend.map((item) => item.count),
        itemStyle: { color: '#38bdf8' },
        areaStyle: { color: 'rgba(56,189,248,0.18)' },
      },
    ],
  });
}
// 方法说明：handleResize —— 处理 Resize
function handleResize() {
  chart?.resize();
}

let timer = null;
onMounted(async () => {
  updateTime();
  timer = setInterval(updateTime, 1000);
  window.addEventListener('resize', handleResize);
  try {
    Object.assign(overview, (await getScreenOverview()) || {});
  } catch {
    // 错误提示由拦截器处理。
  }
  await nextTick();
  renderChart();
});
onUnmounted(() => {
  clearInterval(timer);
  window.removeEventListener('resize', handleResize);
  chart?.dispose();
  chart = null;
});
</script>

<style scoped>
.screen-page {
  min-height: calc(100vh - 120px);
  padding: 20px 24px;
  border-radius: 12px;
  background: radial-gradient(circle at 20% 0%, #1e3a5f 0%, #0b1220 45%, #070b14 100%);
  color: #e2e8f0;
}
.screen-header {
  display: flex;
  justify-content: space-between;
  align-items: flex-end;
  margin-bottom: 20px;
}
.screen-title {
  font-size: 26px;
  font-weight: 700;
  letter-spacing: 2px;
  color: #f8fafc;
}
.screen-subtitle {
  margin-top: 4px;
  color: #94a3b8;
  font-size: 13px;
}
.screen-time {
  color: #94a3b8;
  font-size: 13px;
}
.stat-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
  gap: 12px;
  margin-bottom: 16px;
}
.stat-card {
  padding: 16px;
  border-radius: 10px;
  background: rgba(30, 41, 59, 0.72);
  border: 1px solid rgba(148, 163, 184, 0.18);
}
.stat-label {
  font-size: 13px;
  color: #94a3b8;
}
.stat-value {
  margin-top: 8px;
  font-size: 30px;
  font-weight: 700;
}
.chart-panel,
.goview-panel {
  padding: 16px;
  border-radius: 10px;
  background: rgba(15, 23, 42, 0.72);
  border: 1px solid rgba(148, 163, 184, 0.18);
  margin-bottom: 16px;
}
.panel-title {
  font-size: 15px;
  font-weight: 600;
  margin-bottom: 8px;
  color: #e2e8f0;
}
.screen-chart {
  width: 100%;
  height: 320px;
}
.goview-frame {
  width: 100%;
  height: 480px;
  border: 1px solid rgba(148, 163, 184, 0.25);
  border-radius: 8px;
  background: #0f172a;
}
</style>
