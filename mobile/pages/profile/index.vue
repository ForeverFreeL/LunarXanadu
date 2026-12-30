<!--
  页面/组件说明：mobile/pages/profile/index.vue
  功能概述：uni-app 移动端页面与公共请求封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <view class="page">
    <view class="card profile-card">
      <view class="avatar">{{ (profile.name || profile.account || 'U').slice(0, 1).toUpperCase() }}</view>
      <view class="profile-name">{{ profile.name || '-' }}</view>
      <view class="muted">账号：{{ profile.account || '-' }}</view>
      <view class="muted">角色：{{ roleText }}</view>
      <view class="muted">租户：{{ tenantLabel }}</view>
    </view>

    <view class="card">
      <view class="card-title">权限信息</view>
      <view class="row">
        <text class="muted">权限数量</text>
        <text class="row-value">{{ (profile.permissions || []).length }}</text>
      </view>
      <view class="row">
        <text class="muted">身份</text>
        <text class="row-value">{{ profile.isSuperAdmin ? '超级管理员' : '普通用户' }}</text>
      </view>
    </view>

    <view class="card">
      <view class="card-title">账号操作</view>
      <button class="btn-primary" :disabled="loading" @click="loadProfile">刷新资料</button>
      <button class="logout-btn" @click="logout">退出登录</button>
    </view>
  </view>
</template>

<script>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { httpGet, httpPost } from '../../common/request';
import { clearAuth, getTenantId, getUserInfo, setUserInfo } from '../../common/auth';

export default {
  data() {
    return {
      loading: false,
      profile: {},
    };
  },
  computed: {
    tenantLabel() {
      return getTenantId() || '1';
    },
    roleText() {
      const roles = this.profile.roles || this.profile.roleNames || [];
      if (Array.isArray(roles) && roles.length) {
        return roles.map((item) => (typeof item === 'string' ? item : item.name || item.roleName || '')).filter(Boolean).join('、');
      }
      return this.profile.isSuperAdmin ? '超级管理员' : '普通用户';
    },
  },
  onShow() {
    this.profile = getUserInfo() || {};
    this.loadProfile();
  },
  methods: {
    async loadProfile() {
      this.loading = true;
      try {
        const data = await httpGet('/api/auth/profile');
        this.profile = data || {};
        setUserInfo(this.profile);
      } catch (error) {
        // 错误提示已由请求封装处理。
      } finally {
        this.loading = false;
      }
    },
    async logout() {
      try {
        await httpPost('/api/auth/logout', undefined, { showError: false });
      } catch (error) {
        // 忽略退出接口异常。
      }
      clearAuth();
      uni.reLaunch({ url: '/pages/login/index' });
    },
  },
};
</script>

<style scoped>
.profile-card {
  text-align: center;
}
.avatar {
  width: 120rpx;
  height: 120rpx;
  line-height: 120rpx;
  border-radius: 50%;
  margin: 0 auto 20rpx;
  background: linear-gradient(135deg, #1677ff, #0f2027);
  color: #ffffff;
  font-size: 52rpx;
  font-weight: 700;
}
.profile-name {
  font-size: 36rpx;
  font-weight: 700;
  margin-bottom: 12rpx;
}
.profile-card .muted {
  margin-top: 8rpx;
}
.row {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 16rpx 0;
  border-bottom: 1rpx solid #f0f0f0;
}
.row:last-child {
  border-bottom: none;
}
.row-value {
  font-size: 28rpx;
  font-weight: 600;
}
.logout-btn {
  margin-top: 20rpx;
  background: #fff1f0;
  color: #cf1322;
  border: none;
  border-radius: 16rpx;
  font-size: 30rpx;
  height: 88rpx;
  line-height: 88rpx;
}
</style>
