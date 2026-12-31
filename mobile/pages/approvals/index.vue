<!-- 移动端审批待办页：展示待办审批任务与我的申请，支持通过、驳回并填写审批意见。 -->
<!--
  mobile/pages/approvals/index.vue —— 移动端审批待办页。
  职责：加载当前用户待办审批任务，支持通过/驳回并填写审批意见；可查看我的申请列表。
  调用链路：httpGet /api/approval/tasks/mine → 待办；httpPost /api/approval/tasks/{id}/handle 审批通过/驳回；
            httpGet /api/approval/instances/mine → 我的申请。
-->
<template>
  <view class="page">
    <view class="card">
      <view class="card-head">
        <view class="card-title">待办审批</view>
        <button class="action-btn" :disabled="loading" @click="loadData">刷新</button>
      </view>
      <view v-if="loading" class="muted">加载中...</view>
      <view v-else-if="tasks.length === 0" class="muted">暂无待办审批</view>
      <view v-for="item in tasks" :key="item.id" class="approval-item">
        <view class="approval-title">{{ item.title || item.instanceTitle || ('审批任务 #' + item.id) }}</view>
        <view class="muted">流程：{{ item.flowName || '-' }} · 当前节点：{{ item.nodeName || '-' }}</view>
        <textarea v-model="item._comment" class="comment-input" placeholder="审批意见（选填）" maxlength="500" auto-height />
        <view class="btn-row">
          <button class="approve-btn" @click="handle(item, true)">通过</button>
          <button class="reject-btn" @click="handle(item, false)">驳回</button>
        </view>
      </view>
    </view>

    <view class="card">
      <view class="card-title">我的申请</view>
      <view v-if="instances.length === 0" class="muted">暂无申请记录</view>
      <view v-for="item in instances" :key="item.id" class="approval-item">
        <view class="approval-title">{{ item.title }}</view>
        <view class="muted">{{ item.flowName }} · {{ statusLabel(item.status) }} · {{ formatTime(item.createTime) }}</view>
      </view>
    </view>
  </view>
</template>

<script>
// 统一请求封装负责携带登录令牌/租户头，401 自动清理登录态并跳转登录页
import { httpGet, httpPost } from '../../common/request';

export default {
  data() {
    return {
      // 待办与我的申请加载状态
      loading: false,
      // 当前用户待办审批任务
      tasks: [],
      // 当前用户发起的审批实例
      instances: [],
    };
  },
  onShow() {
    this.loadData();
  },
  onPullDownRefresh() {
    this.loadData().finally(() => uni.stopPullDownRefresh());
  },
  methods: {
    // 并发加载待办审批与我的申请第一页
    async loadData() {
      this.loading = true;
      try {
        const [todo, mine] = await Promise.all([
          httpGet('/api/approval/tasks/mine', { pageIndex: 1, pageSize: 20 }),
          httpGet('/api/approval/instances/mine', { pageIndex: 1, pageSize: 10 }),
        ]);
        this.tasks = ((todo && todo.items) || []).map((item) => ({ ...item, _comment: '' }));
        this.instances = (mine && mine.items) || [];
      } catch (error) {
        // 错误提示由请求封装处理，失败时保留已有数据
      } finally {
        this.loading = false;
      }
    },
    // 通过或驳回待办任务，提交审批意见后重新加载列表
    async handle(item, approved) {
      try {
        await httpPost(`/api/approval/tasks/${item.id}/handle`, {
          approved,
          comment: (item._comment || '').trim() || undefined,
        });
        uni.showToast({ title: approved ? '已通过' : '已驳回', icon: 'none' });
        this.loadData();
      } catch (error) {
        // 错误提示由请求封装处理
      }
    },
    // 审批实例状态中文文案：0 审批中/1 已通过/2 已驳回/3 已撤回
    statusLabel(status) {
      return { 0: '审批中', 1: '已通过', 2: '已驳回', 3: '已撤回' }[status] || '未知';
    },
    // 时间格式化
    formatTime(value) {
      if (!value) return '-';
      return String(value).replace('T', ' ').slice(0, 19);
    },
  },
};
</script>

<style scoped>
.card-head { display: flex; align-items: center; justify-content: space-between; margin-bottom: 20rpx; }
.action-btn { margin: 0; font-size: 24rpx; line-height: 1.5; padding: 8rpx 20rpx; }
.approval-item { padding: 20rpx 0; border-bottom: 1rpx solid #f0f0f0; }
.approval-item:last-child { border-bottom: none; }
.approval-title { font-size: 28rpx; font-weight: 600; margin-bottom: 8rpx; }
.comment-input { width: 100%; box-sizing: border-box; min-height: 70rpx; border: 1rpx solid #e5e7eb; border-radius: 10rpx; padding: 12rpx; margin: 12rpx 0; font-size: 25rpx; }
.btn-row { display: flex; gap: 16rpx; }
.approve-btn, .reject-btn { flex: 1; margin: 0; font-size: 26rpx; line-height: 2.2; }
.approve-btn { background: #1677ff; color: #ffffff; }
.reject-btn { background: #fff1f0; color: #cf1322; }
</style>
