<!--
  mobile/pages/profile/index.vue —— 移动端个人中心页。

  职责与关键流程：
  1. 展示当前登录用户的资料：头像取姓名/账号首字符（无资料时为 U）、姓名、账号、
     角色文案、租户 ID、权限数量以及是否超级管理员身份。
  2. 进入/返回页面（onShow）时先用本地缓存的用户资料渲染避免空白，再调用
     GET /api/auth/profile 拉取最新资料并回写本地缓存。
  3. 账号操作：刷新资料重新请求用户资料；退出登录先静默调用后端注销接口，
     无论接口成败都清理本地登录态并 reLaunch 到登录页。
-->
<template>
  <!-- 个人中心容器：用户信息卡片、权限信息卡片、账号操作卡片纵向排列 -->
  <view class="page">
    <!-- 用户资料卡：头像为姓名/账号首字母大写，展示姓名、账号、角色列表与租户 -->
    <view class="card profile-card">
      <view class="avatar">{{ (profile.name || profile.account || 'U').slice(0, 1).toUpperCase() }}</view>
      <view class="profile-name">{{ profile.name || '-' }}</view>
      <view class="muted">账号：{{ profile.account || '-' }}</view>
      <view class="muted">角色：{{ roleText }}</view>
      <view class="muted">租户：{{ tenantLabel }}</view>
    </view>

    <!-- 权限信息卡：展示权限列表长度与超管/普通用户身份判断 -->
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

    <!-- 账号操作卡：刷新资料在请求期间禁用；退出登录单独使用红色警示按钮 -->
    <view class="card">
      <view class="card-title">账号操作</view>
      <button class="btn-primary" :disabled="loading" @click="loadProfile">刷新资料</button>
      <button class="logout-btn" @click="logout">退出登录</button>
    </view>
  </view>
</template>

<script>
// httpGet 拉取用户资料（默认带令牌与租户头，失败自动 toast）；
// httpPost 调用退出登录接口（关闭 showError 静默处理）；
// auth 工具负责读取缓存资料与租户 ID、回写资料、清理登录态。
import { httpGet, httpPost } from '../../common/request';
import { clearAuth, getTenantId, getUserInfo, setUserInfo } from '../../common/auth';

export default {
  data() {
    return {
      // 资料加载标记：仅用于“刷新资料”按钮禁用，防止用户在请求未返回时重复点击。
      loading: false,
      // 当前用户资料对象：onShow 时先填充本地缓存，再以 /api/auth/profile 返回的最新数据替换。
      profile: {},
    };
  },
  computed: {
    // 当前租户展示文案：读取本地存储中的租户 ID，未指定时回退显示平台默认租户 '1'。
    tenantLabel() {
      return getTenantId() || '1';
    },
    // 角色展示文案：
    // 1. 优先读取 profile.roles / profile.roleNames，兼容“字符串数组”和“对象数组（name 或 roleName）”两种返回结构；
    // 2. 过滤空名称后用“、”拼接为一行展示；
    // 3. 没有任何角色信息时，按 isSuperAdmin 回退为“超级管理员”或“普通用户”。
    roleText() {
      const roles = this.profile.roles || this.profile.roleNames || [];
      if (Array.isArray(roles) && roles.length) {
        return roles.map((item) => (typeof item === 'string' ? item : item.name || item.roleName || '')).filter(Boolean).join('、');
      }
      return this.profile.isSuperAdmin ? '超级管理员' : '普通用户';
    },
  },
  // 页面每次显示时触发（首次进入及从其他页面返回）：
  // 先用本地缓存资料即时渲染，再异步请求最新资料覆盖并更新缓存。
  // 注意：此处未显式判断登录态，未登录或令牌失效时由资料接口返回 401，由请求封装清理并跳转登录页。
  onShow() {
    this.profile = getUserInfo() || {};
    this.loadProfile();
  },
  methods: {
    // 刷新资料：调用 GET /api/auth/profile 获取当前登录用户最新资料，
    // 成功后替换 profile 并写回本地缓存，供首页等其他页面直接读取；
    // 失败时保留旧资料，错误提示由请求封装统一弹出；finally 恢复按钮可点击状态。
    async loadProfile() {
      this.loading = true;
      try {
        const data = await httpGet('/api/auth/profile');
        this.profile = data || {};
        setUserInfo(this.profile);
      } catch (error) {
        // 错误提示已由请求封装处理；这里保留缓存中的旧资料，避免页面信息被清空。
      } finally {
        this.loading = false;
      }
    },
    // 退出登录：先调用后端 /api/auth/logout 注销会话（showError:false 静默，接口失败也不阻塞）；
    // 随后无条件清理本地访问令牌、刷新令牌和用户资料，并 reLaunch 登录页清空页面栈。
    async logout() {
      try {
        await httpPost('/api/auth/logout', undefined, { showError: false });
      } catch (error) {
        // 忽略退出接口异常，保证本地仍能完成退出，避免用户因网络问题无法切换账号。
      }
      clearAuth();
      uni.reLaunch({ url: '/pages/login/index' });
    },
  },
};
</script>

<style scoped>
/* 资料卡居中排版。 */
.profile-card {
  text-align: center;
}
/* 圆形渐变头像：展示姓名或账号首字母，避免额外加载头像图片。 */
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
/* 信息行：左侧标签、右侧值两端对齐，底部细线分隔，最后一行不显示分隔线。 */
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
/* 退出登录按钮：浅红底红字，与主色“刷新资料”按钮形成危险操作区分。 */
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
