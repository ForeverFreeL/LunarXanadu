<!--
  首页仪表盘（dashboard/index.vue）
  业务定位：登录后的管理后台首页，汇总用户、角色、职位、菜单、机构及当日登录/操作等运行指标。
  交互流程：页面挂载后请求 getDashboardSummary 填充统计卡片、柱状图与最近登录表格；
  图表会随主题明暗与主题主色变化销毁重建，并监听窗口 resize 自适应容器宽度。
-->
<template>
  <div>
    <!-- 核心指标卡片区：以响应式栅格展示 7 项系统基础数据与今日活跃统计 -->
    <a-row :gutter="[16, 16]">
      <a-col :xs="24" :sm="12" :xl="8">
        <a-card :loading="loading">
          <a-statistic title="用户总数" :value="summary.userCount" suffix="个">
            <template #prefix><UserOutlined style="color: #1677ff" /></template>
          </a-statistic>
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :xl="8">
        <a-card :loading="loading">
          <a-statistic title="角色总数" :value="summary.roleCount" suffix="个">
            <template #prefix><TeamOutlined style="color: #52c41a" /></template>
          </a-statistic>
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :xl="8">
        <a-card :loading="loading">
          <a-statistic title="职位总数" :value="summary.positionCount" suffix="个">
            <template #prefix><IdcardOutlined style="color: #2f54eb" /></template>
          </a-statistic>
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :xl="8">
        <a-card :loading="loading">
          <a-statistic title="菜单与按钮" :value="summary.menuCount" suffix="个">
            <template #prefix><MenuOutlined style="color: #722ed1" /></template>
          </a-statistic>
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :xl="8">
        <a-card :loading="loading">
          <a-statistic title="机构总数" :value="summary.orgCount" suffix="个">
            <template #prefix><ApartmentOutlined style="color: #fa8c16" /></template>
          </a-statistic>
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :xl="8">
        <a-card :loading="loading">
          <a-statistic title="今日登录次数" :value="summary.todayLoginCount" suffix="次">
            <template #prefix><LoginOutlined style="color: #13c2c2" /></template>
          </a-statistic>
        </a-card>
      </a-col>
      <a-col :xs="24" :sm="12" :xl="8">
        <a-card :loading="loading">
          <a-statistic title="今日操作次数" :value="summary.todayOperationCount" suffix="次">
            <template #prefix><AuditOutlined style="color: #eb2f96" /></template>
          </a-statistic>
        </a-card>
      </a-col>
    </a-row>

    <!-- 系统数据概览：使用 ECharts 柱状图直观对比各项汇总数量 -->
    <a-card title="系统数据概览" style="margin-top: 16px">
      <div ref="chartRef" class="dashboard-chart" data-testid="dashboard-chart"></div>
    </a-card>

    <!-- 最近登录记录：展示最近登录的账号、IP、成功与否及说明，使用统一 AppDataTable 获得工具栏与导入导出放大能力 -->
    <a-card title="最近登录" style="margin-top: 16px">
      <app-data-table
        @refresh="loadData"
        row-key="id"
        size="small"
        :columns="loginColumns"
        :data-source="summary.recentLogins"
        :loading="loading"
        :pagination="false"
        data-testid="recent-login-table"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'success'">
            <a-tag :color="record.success ? 'green' : 'red'">{{ record.success ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'loginTime'">
            {{ formatTime(record.loginTime) }}
          </template>
        </template>
      </app-data-table>
    </a-card>
  </div>
</template>

<script setup>
import { nextTick, onMounted, onUnmounted, reactive, ref, watch } from 'vue';
import * as echarts from 'echarts';
import {
  ApartmentOutlined,
  AuditOutlined,
  IdcardOutlined,
  LoginOutlined,
  MenuOutlined,
  TeamOutlined,
  UserOutlined,
} from '@ant-design/icons-vue';
import { getDashboardSummary } from '../../api/dashboard';
import { useThemeStore } from '../../stores/theme';
import { formatTime } from '../../utils/format';

import { useLocaleStore } from '../../stores/locale';
const localeStore = useLocaleStore();
// 通用翻译函数：核心页面按钮/列标题等共享文案随中英文切换
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 主题 store：提供当前明暗模式与主题主色，用于驱动图表坐标轴和柱体配色。
const themeStore = useThemeStore();
// 仪表盘汇总数据请求中的加载标记，控制统计卡片、最近登录表格的 loading 态。
const loading = ref(false);
// 图表容器 DOM 引用，ECharts 初始化与尺寸自适应都依赖该节点。
const chartRef = ref(null);
// 非响应式保存 ECharts 实例；不放入 ref 可避免 Vue 深度代理导致的性能与实例异常。
let chart = null;
// 首页聚合数据：7 项指标数量与最近登录列表，接口返回后通过 Object.assign 合并更新。
const summary = reactive({
  userCount: 0,
  roleCount: 0,
  positionCount: 0,
  menuCount: 0,
  orgCount: 0,
  todayLoginCount: 0,
  todayOperationCount: 0,
  recentLogins: [],
});

// 最近登录表格列：账号、姓名、IP、登录结果标签、说明与格式化后的登录时间。
const loginColumns = [
  { title: '账号', dataIndex: 'account', key: 'account', minWidth: 140 },
  { title: '姓名', dataIndex: 'userName', key: 'userName', minWidth: 140 },
  { title: 'IP', dataIndex: 'ip', key: 'ip', minWidth: 150 },
  { title: '结果', dataIndex: 'success', key: 'success', width: 90 },
  { title: '说明', dataIndex: 'message', key: 'message', minWidth: 180 },
  { title: '登录时间', dataIndex: 'loginTime', key: 'loginTime', width: 180 },
];

// 按当前汇总数据绘制柱状图：首次调用初始化实例，之后复用；配色随明暗主题与主色变化。
function renderChart() {
  if (!chartRef.value) {
    return;
  }
  // 容器尚未挂载或为空时直接返回；仅在实例不存在时初始化，避免重复绑定 DOM。
  if (!chart) {
    chart = echarts.init(chartRef.value);
  }
  // 暗色主题使用浅色文字与低透明度分割线，亮色主题使用深色文字，保证图表可读性。
  const textColor = themeStore.isDark ? 'rgba(255, 255, 255, 0.75)' : 'rgba(0, 0, 0, 0.75)';
  const splitLineColor = themeStore.isDark ? 'rgba(255, 255, 255, 0.12)' : 'rgba(0, 0, 0, 0.08)';
  const names = ['用户', '角色', '职位', '菜单', '机构', '今日登录', '今日操作'];
  const values = [
    summary.userCount,
    summary.roleCount,
    summary.positionCount,
    summary.menuCount,
    summary.orgCount,
    summary.todayLoginCount,
    summary.todayOperationCount,
  ];
  // 第二个参数传 true 表示 notMerge，新数据完全覆盖旧配置，避免切换主题后残留旧颜色配置。
  chart.setOption(
    {
      tooltip: { trigger: 'axis' },
      grid: { left: 50, right: 24, top: 24, bottom: 36 },
      xAxis: {
        type: 'category',
        data: names,
        axisLabel: { color: textColor },
        axisLine: { lineStyle: { color: splitLineColor } },
      },
      yAxis: {
        type: 'value',
        minInterval: 1,
        axisLabel: { color: textColor },
        splitLine: { lineStyle: { color: splitLineColor } },
      },
      series: [
        {
          name: '数量',
          type: 'bar',
          data: values,
          barMaxWidth: 42,
          itemStyle: {
            color: themeStore.primaryColor,
            borderRadius: [6, 6, 0, 0],
          },
        },
      ],
    },
    true,
  );
}

// 浏览器窗口尺寸变化时让 ECharts 重新计算画布宽高，避免侧栏折叠或窗口缩放后图表错位。
function handleResize() {
  chart?.resize();
}

// 请求仪表盘聚合数据并写入响应式对象；等待 DOM 更新后再渲染图表，确保容器已有尺寸。
async function loadData() {
  loading.value = true;
  try {
    const data = await getDashboardSummary();
    // recentLogins 兜底为空数组，防止表格组件收到 null/undefined；其余指标字段直接覆盖。
    Object.assign(summary, data, { recentLogins: data.recentLogins || [] });
    // 统计数据更新后 DOM 可能尚未完成渲染，nextTick 保证图表按最新容器尺寸初始化。
    await nextTick();
    renderChart();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

// 监听主题主色或明暗模式切换：坐标轴与柱体颜色写在配置中，必须销毁实例后重建才能彻底应用新配色。
watch(
  () => [themeStore.primaryColor, themeStore.isDark],
  () => {
    if (chart) {
      chart.dispose();
      chart = null;
    }
    renderChart();
  },
);

onMounted(() => {
  // 注册窗口 resize 监听，保证图表随布局变化自适应。
  window.addEventListener('resize', handleResize);
  loadData();
});

onUnmounted(() => {
  // 页面销毁时移除全局监听并释放 ECharts 实例，防止内存泄漏和事件残留。
  window.removeEventListener('resize', handleResize);
  chart?.dispose();
  chart = null;
});
</script>

<style scoped>
.dashboard-chart {
  width: 100%;
  height: 300px;
}
</style>
