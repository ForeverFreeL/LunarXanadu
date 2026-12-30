<!--
  页面/组件说明：mobile/pages/index/index.vue
  功能概述：uni-app 移动端页面与公共请求封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <view class="page">
    <view class="hero">
      <view class="hero-title">你好，{{ profile.name || profile.account || '用户' }}</view>
      <view class="hero-sub">{{ profile.isSuperAdmin ? '超级管理员' : '普通用户' }} · 租户 {{ tenantLabel }}</view>
    </view>

    <view class="stat-grid">
      <view v-for="item in stats" :key="item.label" class="stat-item">
        <view class="stat-value">{{ item.value }}</view>
        <view class="muted">{{ item.label }}</view>
      </view>
    </view>

    <view class="card">
      <view class="card-title">快捷入口</view>
      <view class="menu-grid">
        <view class="menu-item" @click="goNotices">公告列表</view>
        <view class="menu-item" @click="goProfile">个人中心</view>
        <view class="menu-item" @click="goQrConfirm">扫码确认</view>
        <view class="menu-item" @click="refresh">刷新数据</view>
        <view class="menu-item danger" @click="logout">退出登录</view>
      </view>
    </view>

    <view class="card">
      <view class="card-title">最近登录</view>
      <view v-if="recentLogins.length === 0" class="muted">暂无登录记录</view>
      <view v-for="(item, index) in recentLogins" :key="index" class="login-row">
        <view>
          <view class="login-account">{{ item.account || item.userName || '-' }}</view>
          <view class="muted">{{ item.ip || '-' }} · {{ formatTime(item.loginTime) }}</view>
        </view>
        <view :class="['tag', item.success ? 'tag-success' : 'tag-danger']">{{ item.success ? '成功' : '失败' }}</view>
      </view>
    </view>
  </view>
</template>

<script>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { httpGet, httpPost } from '../../common/request';
import { clearAuth, getTenantId, getUserInfo, isLoggedIn, setUserInfo } from '../../common/auth';

export default {
  data() {
    return {
      profile: {},
      summary: {
        userCount: 0,
        roleCount: 0,
        positionCount: 0,
        menuCount: 0,
        orgCount: 0,
        todayLoginCount: 0,
        todayOperationCount: 0,
        recentLogins: [],
      },
    };
  },
  computed: {
    tenantLabel() {
      return getTenantId() || '1';
    },
    stats() {
      return [
        { label: '用户总数', value: this.summary.userCount },
        { label: '角色数量', value: this.summary.roleCount },
        { label: '职位数量', value: this.summary.positionCount },
        { label: '菜单与按钮', value: this.summary.menuCount },
        { label: '机构数量', value: this.summary.orgCount },
        { label: '今日登录次数', value: this.summary.todayLoginCount },
        { label: '今日操作次数', value: this.summary.todayOperationCount },
      ];
    },
    recentLogins() {
      return this.summary.recentLogins || [];
    },
  },
  onShow() {
    if (!isLoggedIn()) {
      uni.reLaunch({ url: '/pages/login/index' });
      return;
    }
    this.profile = getUserInfo() || {};
    this.loadData();
  },
  onPullDownRefresh() {
    this.refresh().finally(() => uni.stopPullDownRefresh());
  },
  methods: {
    async loadData() {
      try {
        const [profile, summary] = await Promise.all([
          httpGet('/api/auth/profile', undefined, { showError: false }),
          httpGet('/api/dashboard/summary', undefined, { showError: false }),
        ]);
        this.profile = profile || {};
        setUserInfo(this.profile);
        if (summary) {
          Object.assign(this.summary, summary);
        }
      } catch (error) {
        // 401 已由请求封装处理，其他错误静默展示当前数据。
      }
    },
    async refresh() {
      await this.loadData();
      uni.showToast({ title: '已刷新', icon: 'none' });
    },
    goNotices() {
      uni.navigateTo({ url: '/pages/notices/index' });
    },
    goProfile() {
      uni.navigateTo({ url: '/pages/profile/index' });
    },
    goQrConfirm() {
      const ticket = uni.getStorageSync('lunarxanadu_qr_ticket') || '';
      uni.navigateTo({ url: `/pages/qr-confirm/index${ticket ? `?ticket=${encodeURIComponent(ticket)}` : ''}` });
    },
    async logout() {
      try {
        await httpPost('/api/auth/logout', undefined, { showError: false });
      } catch (error) {
        // 即使退出接口失败也清理本地登录态。
      }
      clearAuth();
      uni.reLaunch({ url: '/pages/login/index' });
    },
    formatTime(value) {
      if (!value) return '-';
      return String(value).replace('T', ' ').slice(0, 19);
    },
  },
};
</script>

<style scoped>
.hero {
  padding: 36rpx 30rpx;
  border-radius: 24rpx;
  background: linear-gradient(135deg, #0f2027, #203a43 60%, #2c5364);
  color: #ffffff;
  margin-bottom: 24rpx;
}
.hero-title {
  font-size: 40rpx;
  font-weight: 700;
}
.hero-sub {
  margin-top: 10rpx;
  font-size: 24rpx;
  color: rgba(255, 255, 255, 0.75);
}
.stat-grid {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  margin-bottom: 8rpx;
}
.stat-item {
  width: 48.5%;
  box-sizing: border-box;
  background: #ffffff;
  border-radius: 18rpx;
  padding: 24rpx;
  margin-bottom: 20rpx;
  box-shadow: 0 6rpx 24rpx rgba(15, 32, 39, 0.05);
}
.stat-value {
  font-size: 44rpx;
  font-weight: 700;
  color: #1677ff;
  margin-bottom: 6rpx;
}
.menu-grid {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
}
.menu-item {
  width: 48%;
  box-sizing: border-box;
  text-align: center;
  padding: 26rpx 0;
  margin-bottom: 18rpx;
  border-radius: 16rpx;
  background: #f3f7ff;
  color: #1677ff;
  font-weight: 600;
}
.menu-item.danger {
  background: #fff1f0;
  color: #cf1322;
}
.login-row {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 18rpx 0;
  border-bottom: 1rpx solid #f0f0f0;
}
.login-row:last-child {
  border-bottom: none;
}
.login-account {
  font-size: 28rpx;
  font-weight: 600;
}
.tag {
  padding: 4rpx 16rpx;
  border-radius: 20rpx;
  font-size: 22rpx;
}
.tag-success {
  background: #f6ffed;
  color: #389e0d;
}
.tag-danger {
  background: #fff1f0;
  color: #cf1322;
}
</style>
