<!--
  运营数据大屏（screen/index.vue）
  业务定位：以深色大屏布局展示用户、角色、在线人数、登录/公告统计、待处理任务以及近 7 天登录成功趋势。
  交互流程：挂载后每秒刷新右上角实时时钟，调用 getScreenOverview 获取聚合数据并渲染指标卡片与 ECharts 折线图；
  若配置了 GoView 地址则以 iframe 嵌入第三方大屏；卸载时清理定时器、resize 监听与图表实例。
-->
<template>
  <div class="screen-page" data-testid="screen-page">
    <!-- 大屏头部：左侧标题与副标题，右侧为每秒更新的当前时间 -->
    <div class="screen-header">
      <div>
        <div class="screen-title">LunarXanadu 数据大屏</div>
        <div class="screen-subtitle">实时运营概览</div>
      </div>
      <div class="screen-time">{{ nowText }}</div>
    </div>

    <!-- 运营指标卡片网格：自适应列宽展示 7 项核心统计，每个卡片带独立 data-testid -->
    <div class="stat-grid">
      <div v-for="item in statCards" :key="item.label" class="stat-card" :data-testid="`screen-stat-${item.key}`">
        <div class="stat-label">{{ item.label }}</div>
        <div class="stat-value" :style="{ color: item.color }">{{ item.value }}</div>
      </div>
    </div>

    <!-- 登录趋势图表面板：展示最近 7 天每日登录成功次数的平滑折线面积图 -->
    <div class="chart-panel">
      <div class="panel-title">最近 7 天登录成功趋势</div>
      <div ref="chartRef" class="screen-chart" data-testid="screen-chart" />
    </div>

    <!-- GoView 大屏区：仅当后端返回 goviewUrl 时展示，通过 iframe 内嵌外部大屏 -->
    <div v-if="overview.goviewUrl" class="goview-panel">
      <div class="panel-title">GoView 大屏集成</div>
      <iframe class="goview-frame" :src="overview.goviewUrl" title="GoView 大屏" data-testid="goview-frame" />
    </div>
  </div>
</template>

<script setup>
import { computed, nextTick, onMounted, onUnmounted, reactive, ref } from 'vue';
import * as echarts from 'echarts';
import { getScreenOverview } from '../../api/ecosystem';

// 大屏聚合概览数据：指标数量、GoView 嵌入地址与近 7 天登录趋势数组（date/count）。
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
// 头部实时时钟文本，由定时器每秒更新为 zh-CN 24 小时制时间。
const nowText = ref('');
// ECharts 图表容器引用，用于初始化、resize 与销毁折线图实例。
const chartRef = ref();
// 非响应式保存 ECharts 实例引用，避免被 Vue 代理并便于清理。
let chart = null;

// 将 overview 中的 7 项指标映射为模板卡片配置，包含字段 key、中文标题、当前值与展示色。
const statCards = computed(() => [
  { key: 'users', label: '用户总数', value: overview.userCount, color: '#38bdf8' },
  { key: 'roles', label: '角色数量', value: overview.roleCount, color: '#a78bfa' },
  { key: 'online', label: '在线用户', value: overview.onlineCount, color: '#34d399' },
  { key: 'today-login', label: '今日登录', value: overview.todayLoginCount, color: '#fbbf24' },
  { key: 'total-login', label: '累计登录', value: overview.loginTotal, color: '#f472b6' },
  { key: 'notices', label: '已发布公告', value: overview.noticeCount, color: '#60a5fa' },
  { key: 'tasks', label: '待处理任务', value: overview.pendingTaskCount, color: '#fb7185' },
]);

// 读取当前时间并按中文 24 小时制格式化，供大屏右上角时钟展示。
function updateTime() {
  nowText.value = new Date().toLocaleString('zh-CN', { hour12: false });
}

// 使用 overview.loginTrend 绘制登录成功趋势折线图：首次初始化实例，后续复用更新数据和配置。
function renderChart() {
  if (!chartRef.value) return;
  // 采用惰性初始化，避免在 DOM 容器尚未渲染时调用 echarts.init 失败。
  chart = chart || echarts.init(chartRef.value);
  chart.setOption({
    tooltip: { trigger: 'axis' },
    grid: { left: 40, right: 24, top: 30, bottom: 30 },
    xAxis: {
      type: 'category',
      // 横轴按接口返回顺序展示日期，纵轴展示对应日期的登录成功次数。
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

// 窗口尺寸变化时重算 ECharts 画布大小，适配大屏缩放与浏览器窗口调整。
function handleResize() {
  chart?.resize();
}

// 实时时钟定时器句柄，页面卸载时需要 clearInterval 释放。
let timer = null;
onMounted(async () => {
  // 先立即更新一次时间避免首屏空白，再启动每秒刷新定时器。
  updateTime();
  timer = setInterval(updateTime, 1000);
  window.addEventListener('resize', handleResize);
  try {
    // 拉取大屏聚合数据并合并进 overview；接口异常时保留默认 0 值占位。
    Object.assign(overview, (await getScreenOverview()) || {});
  } catch {
    // 错误提示由拦截器处理。
  }
  // 等待数据驱动的模板渲染完成后再初始化图表，确保容器尺寸与数据均就绪。
  await nextTick();
  renderChart();
});
onUnmounted(() => {
  // 清理时钟定时器、窗口监听与图表实例，防止组件卸载后继续执行任务或泄漏内存。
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
