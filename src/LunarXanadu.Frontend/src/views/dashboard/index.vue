<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/dashboard/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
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

    <a-card title="系统数据概览" style="margin-top: 16px">
      <div ref="chartRef" class="dashboard-chart" data-testid="dashboard-chart"></div>
    </a-card>

    <a-card title="最近登录" style="margin-top: 16px">
      <vxe-table
        :data="summary.recentLogins"
        :loading="loading"
        size="small"
        border
        stripe
        :row-config="{ keyField: 'id' }"
        data-testid="recent-login-table"
      >
        <vxe-column field="account" title="账号" min-width="140" />
        <vxe-column field="userName" title="姓名" min-width="140" />
        <vxe-column field="ip" title="IP" min-width="150" />
        <vxe-column field="success" title="结果" width="90">
          <template #default="{ row }">
            <a-tag :color="row.success ? 'green' : 'red'">{{ row.success ? '成功' : '失败' }}</a-tag>
          </template>
        </vxe-column>
        <vxe-column field="message" title="说明" min-width="180" />
        <vxe-column field="loginTime" title="登录时间" width="180">
          <template #default="{ row }">{{ formatTime(row.loginTime) }}</template>
        </vxe-column>
      </vxe-table>
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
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

const themeStore = useThemeStore();
// 响应式状态/监听：loading（加载状态）
const loading = ref(false);
// 响应式状态/监听：chartRef（图表 Ref）
const chartRef = ref(null);
let chart = null;
// 响应式状态/监听：summary（汇总）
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

// 方法说明：renderChart —— 渲染图表
function renderChart() {
  if (!chartRef.value) {
    return;
  }
  if (!chart) {
    chart = echarts.init(chartRef.value);
  }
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

// 方法说明：handleResize —— 处理 Resize
function handleResize() {
  chart?.resize();
}

// 方法说明：loadData —— 加载数据
async function loadData() {
  loading.value = true;
  try {
    const data = await getDashboardSummary();
    Object.assign(summary, data, { recentLogins: data.recentLogins || [] });
    await nextTick();
    renderChart();
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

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
  window.addEventListener('resize', handleResize);
  loadData();
});

onUnmounted(() => {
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
