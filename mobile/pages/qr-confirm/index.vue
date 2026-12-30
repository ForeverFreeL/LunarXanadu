<!--
  页面/组件说明：mobile/pages/qr-confirm/index.vue
  功能概述：uni-app 移动端页面与公共请求封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <view class="page">
    <view class="card">
      <view class="card-title">扫码登录确认</view>
      <view class="muted" style="margin-bottom: 20rpx">输入电脑端登录页二维码中的票据，确认后电脑端将自动登录。</view>
      <view class="field">
        <text class="field-label">登录票据</text>
        <input v-model="ticket" class="input" placeholder="请输入二维码票据" />
      </view>
      <button class="btn-primary" :disabled="loading" @click="confirm">确认登录</button>
      <view v-if="message" class="result" :class="success ? 'ok' : 'fail'">{{ message }}</view>
    </view>
  </view>
</template>

<script>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { httpPost } from '../../common/request';
import { isLoggedIn } from '../../common/auth';

const TICKET_STORAGE_KEY = 'lunarxanadu_qr_ticket';

export default {
  data() {
    return {
      ticket: '',
      loading: false,
      success: false,
      message: '',
    };
  },
  onLoad(query) {
    if (query && query.ticket) {
      this.ticket = String(query.ticket);
      uni.setStorageSync(TICKET_STORAGE_KEY, this.ticket);
    }
  },
  onShow() {
    if (isLoggedIn() && this.ticket) {
      this.confirm();
    }
  },
  methods: {
    async confirm() {
      const ticket = this.ticket.trim();
      if (!ticket) {
        uni.showToast({ title: '请输入登录票据', icon: 'none' });
        return;
      }
      if (!isLoggedIn()) {
        uni.setStorageSync(TICKET_STORAGE_KEY, ticket);
        uni.navigateTo({ url: '/pages/login/index' });
        return;
      }
      this.loading = true;
      this.message = '';
      try {
        await httpPost(`/api/auth/qr/${encodeURIComponent(ticket)}/confirm`);
        this.success = true;
        this.message = '确认成功，请回到电脑端继续操作';
        uni.removeStorageSync(TICKET_STORAGE_KEY);
        uni.showToast({ title: '确认成功', icon: 'success' });
      } catch (error) {
        this.success = false;
        this.message = (error && error.message) || '确认失败，请刷新电脑端二维码后重试';
      } finally {
        this.loading = false;
      }
    },
  },
};
</script>

<style scoped>
.result {
  margin-top: 24rpx;
  padding: 20rpx;
  border-radius: 14rpx;
  font-size: 26rpx;
}
.result.ok {
  background: #f6ffed;
  color: #389e0d;
}
.result.fail {
  background: #fff1f0;
  color: #cf1322;
}
</style>
