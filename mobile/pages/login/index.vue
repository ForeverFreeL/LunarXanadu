<!--
  mobile/pages/login/index.vue —— 移动端账号密码登录页。

  职责与关键流程：
  1. 表单收集：账号（必填）、密码（必填）、租户 ID（可选；填写表示登录到对应独立库租户，
     留空则使用后端默认平台租户）。
  2. 登录请求：POST /api/auth/login，匿名请求（auth:false，不携带本地旧令牌与旧租户头）；
     若填写租户 ID，则通过请求头 X-Tenant-Id 传给后端，供匿名登录接口在对应租户库中校验账号。
  3. 登录结果：成功后通过 setAuth 持久化访问令牌、刷新令牌与租户 ID，然后决定去向：
     - 本地若存在扫码登录待确认票据（lunarxanadu_qr_ticket），reLaunch 到扫码确认页继续确认流程；
     - 否则 reLaunch 到首页。
  4. 页面支持通过查询参数 account 预填账号，便于从其他入口或深链直接带入账号。

  当前范围说明：本页只实现账号密码登录表单；后端虽提供 LDAP/微信等登录接口，
  但移动端页面尚未接入对应按钮与授权流程。
-->
<template>
  <!-- 登录页容器：深色顶部渐变背景，顶部为品牌信息，下方为登录表单卡片 -->
  <view class="page login-page">
    <!-- 品牌头部：Logo、产品名与移动端副标题 -->
    <view class="login-header">
      <view class="logo">L</view>
      <view class="title">LunarXanadu</view>
      <view class="muted">通用权限开发框架 · 移动端</view>
    </view>

    <!-- 登录表单卡片：账号/密码/租户 ID 三个输入项、登录按钮与默认测试账号提示 -->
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
      <!-- loading 期间禁用按钮并切换为“登录中...”，防止重复提交登录请求 -->
      <button class="btn-primary" :disabled="loading" @click="handleLogin">
        {{ loading ? '登录中...' : '登录' }}
      </button>
      <view class="tip muted">默认账号：admin / Admin@123456</view>
    </view>
  </view>
</template>

<script>
// httpPost：登录为匿名接口，调用时显式关闭 auth 并按需附加 X-Tenant-Id；
// setAuth：登录成功后写入访问令牌、刷新令牌与租户 ID。
import { httpPost } from '../../common/request';
import { setAuth } from '../../common/auth';

export default {
  data() {
    return {
      // 登录提交中标记：控制按钮禁用态与“登录中...”文案，避免重复点击产生多次登录请求。
      loading: false,
      // 登录表单：
      // - account 默认预填开发环境演示账号 admin，用户可修改；密码默认留空要求手动输入；
      // - tenantId 为空字符串表示不指定租户，登录请求不发送 X-Tenant-Id 请求头。
      form: {
        account: 'admin',
        password: '',
        tenantId: '',
      },
    };
  },
  // 页面加载时读取路由参数：若外部入口传入 account，则覆盖默认账号预填到输入框。
  onLoad(query) {
    if (query && query.account) {
      this.form.account = query.account;
    }
  },
  methods: {
    // 执行登录：依次校验账号与密码 -> 组装租户请求头 -> 调用登录接口 ->
    // 持久化登录态 -> 根据是否存在扫码待确认票据决定跳转首页或扫码确认页。
    // 失败时错误 toast 由请求封装统一弹出，此处不重复提示；finally 复位 loading。
    async handleLogin() {
      if (!this.form.account.trim()) {
        uni.showToast({ title: '请输入账号', icon: 'none' });
        return;
      }
      if (!this.form.password) {
        uni.showToast({ title: '请输入密码', icon: 'none' });
        return;
      }
      // 租户 ID 输入框绑定值为数字或空字符串：统一转字符串并去空格，空值视为未指定独立库租户。
      const tenantId = this.form.tenantId ? String(this.form.tenantId).trim() : '';
      this.loading = true;
      try {
        // 填写了租户 ID 时通过 X-Tenant-Id 请求头告知后端本次匿名登录的目标租户；
        // 未填写则保持空请求头对象，由后端按默认平台租户处理。
        const header = tenantId ? { 'X-Tenant-Id': tenantId } : {};
        // auth:false：登录时本地旧令牌可能已过期或属于其他租户，不能带入匿名登录接口。
        const data = await httpPost(
          '/api/auth/login',
          {
            account: this.form.account.trim(),
            password: this.form.password,
          },
          { auth: false, header },
        );
        // 登录成功：保存访问令牌、刷新令牌；tenantId 为空时传 undefined，setAuth 会移除本地旧租户 ID。
        setAuth(data.accessToken, data.refreshToken, tenantId || undefined);
        uni.showToast({ title: '登录成功', icon: 'success' });
        // 若用户是在扫码确认流程中被引导来登录的，本地会保留二维码票据：
        // 此时登录成功后直接 reLaunch 到扫码确认页，页面 onShow 会使用登录态自动确认；
        // 没有待确认票据则正常进入首页。
        const pendingQrTicket = uni.getStorageSync('lunarxanadu_qr_ticket');
        if (pendingQrTicket) {
          uni.reLaunch({ url: `/pages/qr-confirm/index?ticket=${encodeURIComponent(pendingQrTicket)}` });
        } else {
          uni.reLaunch({ url: '/pages/index/index' });
        }
      } catch (error) {
        // 登录失败提示（账号密码错误、租户不存在、限流等）已由请求封装弹出 toast，这里无需重复处理。
      } finally {
        // 无论成功失败都恢复按钮可点击状态，允许用户修正后重试。
        this.loading = false;
      }
    },
  },
};
</script>

<style scoped>
/* 登录页专属布局：上半部深色品牌区、下半部浅灰表单区，通过顶部内边距把内容下移。 */
.login-page {
  min-height: 100vh;
  background: linear-gradient(180deg, #0f2027 0%, #203a43 42%, #f5f7fa 42%, #f5f7fa 100%);
  padding-top: 120rpx;
}
/* 品牌头部：白色文字并居中排列。 */
.login-header {
  text-align: center;
  color: #ffffff;
  margin-bottom: 60rpx;
}
/* 圆角方形 Logo 占位块：半透明白底突出字母 L。 */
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
/* 头部内的次要文字需要覆盖全局 .muted 的深灰色，改用半透明白色适配深色背景。 */
.login-header .muted {
  color: rgba(255, 255, 255, 0.72);
}
/* 默认账号提示：居中显示在登录按钮下方。 */
.tip {
  margin-top: 24rpx;
  text-align: center;
}
</style>
