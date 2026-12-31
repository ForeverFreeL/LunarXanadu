<!--
  mobile/pages/index/index.vue —— 移动端首页（工作台概览）。

  职责与业务流程：
  1. 登录守卫：每次页面显示（首次进入或从子页面返回）都检查本地是否存在访问令牌，
     未登录直接 reLaunch 到登录页，避免通过历史页面绕过登录。
  2. 首屏数据：先展示本地缓存的用户资料，随后并发请求当前用户资料（/api/auth/profile）
     与后台概览统计（/api/dashboard/summary），统计包含用户/角色/职位/菜单/机构数量、
     今日登录与操作次数，以及最近登录审计记录。
  3. 快捷入口：跳转公告列表、个人中心、扫码登录确认页，或刷新数据、退出登录。
  4. 下拉刷新：页面在 pages.json 中开启了 enablePullDownRefresh，由 onPullDownRefresh 驱动。

  关键交互说明：
  - 首页接口请求使用 showError:false 静默处理：401 仍由请求封装统一清理并跳登录，
    其他网络/业务错误则保留当前已展示的数据，不反复弹 toast 打断首页浏览；
  - 扫码登录确认入口会读取本地缓存的二维码票据（lunarxanadu_qr_ticket），
    有票据时拼到查询参数里带到确认页，实现预填或自动确认。
-->
<template>
  <!-- 页面容器：顶部问候卡、统计网格、快捷入口和最近登录记录四个区块纵向排列 -->
  <view class="page">
    <!-- 顶部问候区：展示用户姓名/账号、身份（超管或普通用户）以及当前租户 ID -->
    <view class="hero">
      <view class="hero-title">你好，{{ profile.name || profile.account || '用户' }}</view>
      <view class="hero-sub">{{ profile.isSuperAdmin ? '超级管理员' : '普通用户' }} · 租户 {{ tenantLabel }}</view>
    </view>

    <!-- 统计指标区：遍历 stats 计算属性，按两列卡片展示后台概览数值 -->
    <view class="stat-grid">
      <view v-for="item in stats" :key="item.label" class="stat-item">
        <view class="stat-value">{{ item.value }}</view>
        <view class="muted">{{ item.label }}</view>
      </view>
    </view>

    <!-- 快捷入口卡片：公告列表/个人中心/扫码确认负责页面跳转，刷新数据/退出登录触发对应方法 -->
    <view class="card">
      <view class="card-title">快捷入口</view>
      <view class="menu-grid">
        <view class="menu-item" @click="goNotices">公告列表</view>
        <view class="menu-item" @click="goMessages">消息中心</view>
        <view class="menu-item" @click="goApprovals">审批待办</view>
        <view class="menu-item" @click="goProfile">个人中心</view>
        <view class="menu-item" @click="goQrConfirm">扫码确认</view>
        <view class="menu-item" @click="refresh">刷新数据</view>
        <view class="menu-item danger" @click="logout">退出登录</view>
      </view>
    </view>

    <!-- 最近登录记录卡片：无记录显示空状态，有记录时逐条展示账号、来源 IP、登录时间与成功/失败标签 -->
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
// 依赖说明：httpGet/httpPost 走统一请求封装（自动带令牌/租户头并处理 401）；
// auth 工具负责读取缓存资料与租户 ID、回写资料、清理登录态。
import { httpGet, httpPost } from '../../common/request';
import { clearAuth, getTenantId, getUserInfo, isLoggedIn, setUserInfo } from '../../common/auth';

export default {
  data() {
    return {
      // 当前登录用户资料：初始为空，先由本地缓存填充，再由 /api/auth/profile 刷新并回写缓存。
      profile: {},
      // 后台概览统计数据：初始值用于首屏占位；请求成功后用后端返回值逐字段合并到该对象。
      // recentLogins 为最近登录审计记录数组，每项含账号、IP、登录时间、是否成功等字段。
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
    // 当前租户展示文案：直接读取本地存储中的租户 ID；未指定独立库租户时回退显示平台默认租户 '1'。
    tenantLabel() {
      return getTenantId() || '1';
    },
    // 将 summary 中的各统计字段按固定顺序映射为页面统计卡（中文标签 + 数值），模板直接遍历渲染。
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
    // 最近登录记录列表：后端未返回该字段时兜底为空数组，保证模板的 length 与 v-for 安全执行。
    recentLogins() {
      return this.summary.recentLogins || [];
    },
  },
  // 页面每次展示时触发（含首次进入和从公告/个人中心/扫码确认页返回）。
  // 先做登录守卫，未登录立即替换到登录页；已登录则先用本地缓存资料渲染，再异步刷新线上数据。
  onShow() {
    if (!isLoggedIn()) {
      uni.reLaunch({ url: '/pages/login/index' });
      return;
    }
    this.profile = getUserInfo() || {};
    this.loadData();
  },
  // 下拉刷新回调：执行完整刷新流程，并在成功或失败后都停止原生下拉动画（finally 保证）。
  onPullDownRefresh() {
    this.refresh().finally(() => uni.stopPullDownRefresh());
  },
  methods: {
    // 并发加载首页所需的用户资料与仪表盘概览数据。
    // 两个接口都传 showError:false 静默失败提示：
    // - 401 时请求封装已负责清登录态并 reLaunch 登录页，这里无需再处理；
    // - 其他错误仅保留旧数据，不打断用户浏览首页。
    async loadData() {
      try {
        const [profile, summary] = await Promise.all([
          httpGet('/api/auth/profile', undefined, { showError: false }),
          httpGet('/api/dashboard/summary', undefined, { showError: false }),
        ]);
        this.profile = profile || {};
        // 把最新用户资料写回本地缓存，供个人中心/下次进入首页时先行展示。
        setUserInfo(this.profile);
        if (summary) {
          // 使用 Object.assign 逐字段合并而非整体替换：后端若缺少某些字段，保留默认值避免统计卡出现 undefined。
          Object.assign(this.summary, summary);
        }
      } catch (error) {
        // 401 已由请求封装处理；其他错误静默处理，页面继续展示本地缓存和上一次统计数据。
      }
    },
    // 手动刷新数据（快捷入口或下拉刷新调用）：等待 loadData 完成（其内部吞掉非 401 错误），
    // 随后统一弹“已刷新”提示并返回 Promise，便于调用方在下拉刷新结束后停止动画。
    async refresh() {
      await this.loadData();
      uni.showToast({ title: '已刷新', icon: 'none' });
    },
    // 跳转公告列表页（普通页面栈跳转，可返回首页）。
    goNotices() {
      uni.navigateTo({ url: '/pages/notices/index' });
    },
    // 跳转消息中心页：查看站内消息并标记已读
    goMessages() {
      uni.navigateTo({ url: '/pages/messages/index' });
    },
    // 跳转审批待办页：处理待办审批并查看我的申请
    goApprovals() {
      uni.navigateTo({ url: '/pages/approvals/index' });
    },
    // 跳转个人中心页（普通页面栈跳转，可返回首页）。
    goProfile() {
      uni.navigateTo({ url: '/pages/profile/index' });
    },
    // 跳转扫码登录确认页：读取本地缓存的二维码票据，有票据时作为 ticket 查询参数携带，
    // 让确认页自动预填并尝试确认；无票据时正常进入由用户手动输入。
    goQrConfirm() {
      const ticket = uni.getStorageSync('lunarxanadu_qr_ticket') || '';
      uni.navigateTo({ url: `/pages/qr-confirm/index${ticket ? `?ticket=${encodeURIComponent(ticket)}` : ''}` });
    },
    // 退出登录：先通知后端注销当前会话（静默，不因接口失败阻塞退出），
    // 无论接口成功与否都清理本地令牌/用户资料并 reLaunch 登录页，确保本地彻底退出。
    async logout() {
      try {
        await httpPost('/api/auth/logout', undefined, { showError: false });
      } catch (error) {
        // 网络异常或后端注销失败时仍继续清理本地登录态，避免用户被困在无法退出的状态。
      }
      clearAuth();
      uni.reLaunch({ url: '/pages/login/index' });
    },
    // 时间展示格式化：把后端 ISO 时间字符串中的 'T' 替换为空格并截取到秒（YYYY-MM-DD HH:mm:ss）；
    // 空值返回 '-'，非标准格式则按字符串原样截取，仅用于列表展示而非计算。
    formatTime(value) {
      if (!value) return '-';
      return String(value).replace('T', ' ').slice(0, 19);
    },
  },
};
</script>

<style scoped>
/* 顶部问候卡：深色渐变背景配白色文字，突出当前用户与租户身份。 */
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
/* 统计卡片网格：项目宽度 48.5% 实现两列布局，最后一项居中留白由 space-between 控制。 */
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
/* 快捷入口网格：同样按两列排布，普通入口用浅蓝主色，danger 退出入口用浅红警示色。 */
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
/* 最近登录记录行：左右两端对齐，左侧账号/IP/时间，右侧成败标签，行间细分隔线。 */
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
/* 登录结果标签：成功绿色、失败红色，用于快速区分审计记录结果。 */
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
