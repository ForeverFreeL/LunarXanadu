<script>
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
