<template>
  <div>
    <a-row :gutter="[16, 16]">
      <a-col :xs="24" :sm="12" :xl="8">
        <a-card :loading="loading">
          <a-statistic title="用户总数" :value="summary.userCount" suffix="人">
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
          <a-statistic title="菜单与按钮" :value="summary.menuCount" suffix="项">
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

    <a-card title="最近登录" style="margin-top: 16px">
      <a-table
        :columns="columns"
        :data-source="summary.recentLogins"
        :loading="loading"
        :pagination="false"
        row-key="id"
        size="small"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'success'">
            <a-tag :color="record.success ? 'green' : 'red'">{{ record.success ? '成功' : '失败' }}</a-tag>
          </template>
          <template v-else-if="column.key === 'loginTime'">
            {{ formatTime(record.loginTime) }}
          </template>
        </template>
      </a-table>
    </a-card>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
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
import { formatTime } from '../../utils/format';

const loading = ref(false);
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

const columns = [
  { title: '账号', dataIndex: 'account', key: 'account', width: 140 },
  { title: '姓名', dataIndex: 'userName', key: 'userName', width: 140 },
  { title: 'IP', dataIndex: 'ip', key: 'ip', width: 150 },
  { title: '结果', dataIndex: 'success', key: 'success', width: 90 },
  { title: '说明', dataIndex: 'message', key: 'message' },
  { title: '登录时间', dataIndex: 'loginTime', key: 'loginTime', width: 180 },
];

async function loadData() {
  loading.value = true;
  try {
    const data = await getDashboardSummary();
    Object.assign(summary, data, { recentLogins: data.recentLogins || [] });
  } catch {
    // 错误提示由拦截器处理。
  } finally {
    loading.value = false;
  }
}

onMounted(loadData);
</script>
