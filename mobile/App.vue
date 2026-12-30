<!--
  页面/组件说明：mobile/App.vue
  功能概述：uni-app 移动端页面与公共请求封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<script>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
export default {
  onLaunch() {
    // 应用启动时无需额外初始化，登录态由页面守卫检查。
  },
};
</script>

<style>
page {
  background-color: #f5f7fa;
  color: #1f2937;
  font-size: 28rpx;
}

.page {
  padding: 30rpx;
  box-sizing: border-box;
}

.card {
  background: #ffffff;
  border-radius: 20rpx;
  padding: 30rpx;
  margin-bottom: 24rpx;
  box-shadow: 0 6rpx 24rpx rgba(15, 32, 39, 0.06);
}

.card-title {
  font-size: 32rpx;
  font-weight: 600;
  margin-bottom: 20rpx;
  color: #111827;
}

.muted {
  color: #6b7280;
  font-size: 24rpx;
}

.btn-primary {
  background: linear-gradient(135deg, #1677ff, #0f2027);
  color: #ffffff;
  border: none;
  border-radius: 16rpx;
  font-size: 30rpx;
  height: 88rpx;
  line-height: 88rpx;
}

.btn-primary[disabled] {
  opacity: 0.6;
}

.field {
  margin-bottom: 24rpx;
}

.field-label {
  display: block;
  margin-bottom: 10rpx;
  color: #374151;
  font-size: 26rpx;
}

.input {
  height: 84rpx;
  line-height: 84rpx;
  padding: 0 24rpx;
  background: #f3f4f6;
  border-radius: 14rpx;
  font-size: 28rpx;
}
</style>
