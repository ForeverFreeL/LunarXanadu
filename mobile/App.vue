<!--
  mobile/App.vue —— uni-app 移动端根组件。

  职责：
  1. 定义全应用共享的基础样式（页面背景与文字色、通用卡片、主按钮、表单输入等），
     各业务页面通过类名复用，保证首页/登录/公告/个人中心/扫码确认视觉一致。
  2. 承载应用级生命周期钩子 onLaunch；当前仅保留空实现，不做本地缓存预热、
     登录态初始化或全局请求拦截。

  登录态说明：
  - 登录态由 common/auth.js 读写本地存储维护；
  - 页面级登录校验放在各页面的 onShow（例如首页未登录时 reLaunch 到登录页），
    接口级 401 校验放在 common/request.js 中统一清理并跳转登录页。
-->
<script>
export default {
  // 应用启动钩子：uni-app 各端启动时触发一次。
  // 目前没有必须在此完成的初始化工作，登录态由页面守卫和请求封装按需检查，
  // 后续如需恢复会话、读取设备信息或上报启动埋点，应在这里补充。
  onLaunch() {
    // 应用启动时无需额外初始化，登录态由页面守卫检查。
  },
};
</script>

<!-- 全局样式：未加 scoped，对所有页面生效；页面内同名类可被自身样式覆盖。 -->
<style>
/* 页面根节点：统一浅灰底色、深灰文字与基础字号，避免各页面重复声明。 */
page {
  background-color: #f5f7fa;
  color: #1f2937;
  font-size: 28rpx;
}

/* 页面内容容器：四周留白并采用 border-box，保证宽度计算不受内边距影响。 */
.page {
  padding: 30rpx;
  box-sizing: border-box;
}

/* 通用白色卡片：用于承载表单、统计区块、列表和操作按钮。 */
.card {
  background: #ffffff;
  border-radius: 20rpx;
  padding: 30rpx;
  margin-bottom: 24rpx;
  box-shadow: 0 6rpx 24rpx rgba(15, 32, 39, 0.06);
}

/* 卡片标题：比正文更粗更大，作为区块的视觉主标题。 */
.card-title {
  font-size: 32rpx;
  font-weight: 600;
  margin-bottom: 20rpx;
  color: #111827;
}

/* 次要说明文字：用于时间、提示、空状态等辅助信息。 */
.muted {
  color: #6b7280;
  font-size: 24rpx;
}

/* 主操作按钮：登录、确认、刷新资料等主要动作共用。 */
.btn-primary {
  background: linear-gradient(135deg, #1677ff, #0f2027);
  color: #ffffff;
  border: none;
  border-radius: 16rpx;
  font-size: 30rpx;
  height: 88rpx;
  line-height: 88rpx;
}

/* 按钮禁用态：通过降低不透明度反馈正在提交/不可点击。 */
.btn-primary[disabled] {
  opacity: 0.6;
}

/* 表单项外层间距：账号、密码、租户 ID 等字段之间保持一致呼吸感。 */
.field {
  margin-bottom: 24rpx;
}

/* 表单标签：独立成块显示在输入框上方。 */
.field-label {
  display: block;
  margin-bottom: 10rpx;
  color: #374151;
  font-size: 26rpx;
}

/* 输入框样式：浅灰底、圆角与固定高度，适配 uni-app input 组件。 */
.input {
  height: 84rpx;
  line-height: 84rpx;
  padding: 0 24rpx;
  background: #f3f4f6;
  border-radius: 14rpx;
  font-size: 28rpx;
}
</style>
