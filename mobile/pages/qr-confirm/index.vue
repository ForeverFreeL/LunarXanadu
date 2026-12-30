<!--
  mobile/pages/qr-confirm/index.vue —— 移动端扫码登录确认页。

  职责与完整票据流程：
  1. 电脑端登录页创建二维码并生成一次性登录票据（ticket），用户用手机端本页确认后，
     电脑端轮询票据状态即可取回令牌自动登录；本页只负责把“当前手机端已登录用户”
     与“电脑端票据”绑定，调用 POST /api/auth/qr/{ticket}/confirm 完成确认。
  2. 票据来源与续接：
     - 外部扫码/深链或首页入口可把 ticket 放在页面查询参数中带入，onLoad 时预填并写入
       本地存储 lunarxanadu_qr_ticket，避免后续登录跳转时丢失票据；
     - 若用户此时未登录，点击确认会再次保存票据并 navigateTo 登录页；登录成功后登录页
       发现本地有待确认票据，会 reLaunch 回本页并携带 ticket，实现“先登录再自动确认”的闭环；
     - 确认成功后移除本地票据，防止重复提交或退出后误用旧票据。
  3. 自动确认：onShow 时若已登录且输入框已有票据，则自动调用 confirm()，
     覆盖“首次带 ticket 进入且已登录”和“登录成功返回本页”两种场景，减少一次手动点击。
  4. 结果反馈：成功/失败都会在页面展示结果文案（success 控制绿色/红色样式），
     同时通过 toast 反馈；请求封装默认会弹出后端错误提示。
-->
<template>
  <!-- 扫码确认容器：一张卡片内包含说明、票据输入框、确认按钮与确认结果提示 -->
  <view class="page">
    <view class="card">
      <view class="card-title">扫码登录确认</view>
      <view class="muted" style="margin-bottom: 20rpx">输入电脑端登录页二维码中的票据，确认后电脑端将自动登录。</view>
      <view class="field">
        <text class="field-label">登录票据</text>
        <input v-model="ticket" class="input" placeholder="请输入二维码票据" />
      </view>
      <!-- loading 期间禁用按钮避免重复确认（票据确认通常具有一次性语义） -->
      <button class="btn-primary" :disabled="loading" @click="confirm">确认登录</button>
      <!-- 确认结果提示：success 为 true 显示绿色成功样式，否则显示红色失败样式 -->
      <view v-if="message" class="result" :class="success ? 'ok' : 'fail'">{{ message }}</view>
    </view>
  </view>
</template>

<script>
// httpPost：确认接口需要登录态，默认携带 Authorization 与 X-Tenant-Id，401 由请求封装处理；
// isLoggedIn：根据本地访问令牌判断是否已登录，未登录时先引导去登录页。
import { httpPost } from '../../common/request';
import { isLoggedIn } from '../../common/auth';

// 本地存储 key：保存待电脑端确认的二维码票据，用于未登录/登录成功后的流程续接，
// 首页“扫码确认”快捷入口和登录页也通过该 key 读取同一票据。
const TICKET_STORAGE_KEY = 'lunarxanadu_qr_ticket';

export default {
  data() {
    return {
      // 登录票据输入值：可由页面查询参数预填，也可由用户手动输入；
      // 提交时会 trim 后作为 URL 路径参数调用确认接口。
      ticket: '',
      // 确认请求进行中标记：禁用确认按钮，防止同一票据在响应返回前被重复提交。
      loading: false,
      // 最近一次确认是否成功：决定结果提示区域使用成功（绿色）还是失败（红色）样式。
      success: false,
      // 结果/错误提示文案：成功时展示引导回电脑端操作的提示，失败时展示后端 message 或兜底重试文案。
      message: '',
    };
  },
  // 页面加载时接收查询参数 ticket（来自扫码深链、首页入口或登录成功后的 reLaunch），
  // 预填输入框并立刻持久化到本地，确保用户跳去登录页后票据不会丢失。
  onLoad(query) {
    if (query && query.ticket) {
      this.ticket = String(query.ticket);
      uni.setStorageSync(TICKET_STORAGE_KEY, this.ticket);
    }
  },
  // 页面每次显示时检查：只要已登录且输入框里已有票据就自动确认。
  // 注意：首次进入本页时 onLoad 之后也会触发 onShow，因此带 ticket 且已登录的用户无需再点按钮；
  // 从登录页登录成功 reLaunch 回来时同样会走这里完成自动确认。
  onShow() {
    if (isLoggedIn() && this.ticket) {
      this.confirm();
    }
  },
  methods: {
    // 确认电脑端登录票据：
    // 1. 校验票据非空；
    // 2. 未登录时把票据落本地存储并跳登录页，登录成功后再回来继续确认；
    // 3. 已登录时调用 POST /api/auth/qr/{ticket}/confirm，成功则清除本地票据并提示成功，
    //    失败则保留页面错误文案（请求封装已弹 toast），finally 复位 loading。
    async confirm() {
      const ticket = this.ticket.trim();
      if (!ticket) {
        uni.showToast({ title: '请输入登录票据', icon: 'none' });
        return;
      }
      if (!isLoggedIn()) {
        // 未登录：先缓存票据再进入登录页；使用 navigateTo 保留当前页，
        // 但登录成功后登录页会 reLaunch 回本页并携带 ticket，因此不依赖返回栈。
        uni.setStorageSync(TICKET_STORAGE_KEY, ticket);
        uni.navigateTo({ url: '/pages/login/index' });
        return;
      }
      this.loading = true;
      // 每次新一次确认前清空上一次的结果文案，避免旧错误信息与新请求结果混淆。
      this.message = '';
      try {
        // 票据经过 encodeURIComponent 再拼进路径，防止票据中的特殊字符破坏 URL 结构；
        // 该接口需要登录态，故不传 auth:false，由请求封装附加当前用户的 Bearer 令牌与租户头。
        await httpPost(`/api/auth/qr/${encodeURIComponent(ticket)}/confirm`);
        this.success = true;
        this.message = '确认成功，请回到电脑端继续操作';
        // 票据已消费成功，移除本地缓存，避免后续误触发自动确认或跨账号残留。
        uni.removeStorageSync(TICKET_STORAGE_KEY);
        uni.showToast({ title: '确认成功', icon: 'success' });
      } catch (error) {
        // 失败原因可能是票据过期/已被使用/不属于当前租户或网络异常：
        // 优先后端返回的 message（请求封装 reject 时带出），缺失时给出刷新二维码重试的兜底文案。
        this.success = false;
        this.message = (error && error.message) || '确认失败，请刷新电脑端二维码后重试';
      } finally {
        // 无论成功失败都恢复按钮可用，允许用户更换票据或稍后重试。
        this.loading = false;
      }
    },
  },
};
</script>

<style scoped>
/* 确认结果提示区：圆角浅底文字块，与上方按钮保持间距。 */
.result {
  margin-top: 24rpx;
  padding: 20rpx;
  border-radius: 14rpx;
  font-size: 26rpx;
}
/* 成功态：浅绿底绿字。 */
.result.ok {
  background: #f6ffed;
  color: #389e0d;
}
/* 失败态：浅红底红字。 */
.result.fail {
  background: #fff1f0;
  color: #cf1322;
}
</style>
