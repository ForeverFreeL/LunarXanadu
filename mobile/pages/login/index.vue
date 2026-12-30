<!--
  页面/组件说明：mobile/pages/login/index.vue
  功能概述：uni-app 移动端页面与公共请求封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <view class="page login-page">
    <view class="login-header">
      <view class="logo">L</view>
      <view class="title">LunarXanadu</view>
      <view class="muted">通用权限开发框架 · 移动端</view>
    </view>

    <view class="card">
      <view class="field">
        <text class="field-label">账号</text>
        <input v-model="form.account" class="input" placeholder="请输入账号" />
      </view>
      <view class="field">
        <text class="field-label">密码</text>
        <input v-model="form.password" class="input" password placeholder="请输入密码" />
      </view>
      <view class="field">
        <text class="field-label">租户ID（可选，独立库租户登录）</text>
        <input v-model="form.tenantId" class="input" type="number" placeholder="默认平台租户无需填写" />
      </view>
      <button class="btn-primary" :disabled="loading" @click="handleLogin">
        {{ loading ? '登录中...' : '登录' }}
      </button>
      <view class="tip muted">默认账号：admin / Admin@123456</view>
    </view>
  </view>
</template>

<script>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { httpPost } from '../../common/request';
import { setAuth } from '../../common/auth';

export default {
  data() {
    return {
      loading: false,
      form: {
        account: 'admin',
        password: '',
        tenantId: '',
      },
    };
  },
  onLoad(query) {
    if (query && query.account) {
      this.form.account = query.account;
    }
  },
  methods: {
    async handleLogin() {
      if (!this.form.account.trim()) {
        uni.showToast({ title: '请输入账号', icon: 'none' });
        return;
      }
      if (!this.form.password) {
        uni.showToast({ title: '请输入密码', icon: 'none' });
        return;
      }
      const tenantId = this.form.tenantId ? String(this.form.tenantId).trim() : '';
      this.loading = true;
      try {
        const header = tenantId ? { 'X-Tenant-Id': tenantId } : {};
        const data = await httpPost(
          '/api/auth/login',
          {
            account: this.form.account.trim(),
            password: this.form.password,
          },
          { auth: false, header },
        );
        setAuth(data.accessToken, data.refreshToken, tenantId || undefined);
        uni.showToast({ title: '登录成功', icon: 'success' });
        const pendingQrTicket = uni.getStorageSync('lunarxanadu_qr_ticket');
        if (pendingQrTicket) {
          uni.reLaunch({ url: `/pages/qr-confirm/index?ticket=${encodeURIComponent(pendingQrTicket)}` });
        } else {
          uni.reLaunch({ url: '/pages/index/index' });
        }
      } catch (error) {
        // 错误提示已由请求封装处理。
      } finally {
        this.loading = false;
      }
    },
  },
};
</script>

<style scoped>
.login-page {
  min-height: 100vh;
  background: linear-gradient(180deg, #0f2027 0%, #203a43 42%, #f5f7fa 42%, #f5f7fa 100%);
  padding-top: 120rpx;
}
.login-header {
  text-align: center;
  color: #ffffff;
  margin-bottom: 60rpx;
}
.logo {
  width: 110rpx;
  height: 110rpx;
  line-height: 110rpx;
  margin: 0 auto 20rpx;
  border-radius: 30rpx;
  background: rgba(255, 255, 255, 0.18);
  font-size: 56rpx;
  font-weight: 700;
}
.title {
  font-size: 44rpx;
  font-weight: 700;
  margin-bottom: 8rpx;
}
.login-header .muted {
  color: rgba(255, 255, 255, 0.72);
}
.tip {
  margin-top: 24rpx;
  text-align: center;
}
</style>
