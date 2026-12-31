<!-- 移动端消息中心页：展示当前用户站内消息并支持单条已读、全部已读与下拉刷新。 -->
<!--
  mobile/pages/messages/index.vue —— 移动端消息中心页。
  职责：加载当前用户站内消息，支持单条已读、全部已读与下拉刷新；未读角标与桌面端共用同一后端接口。
  调用链路：httpGet /api/system/messages/my → 消息列表；httpPost /api/system/messages/{id}/read 单条已读；
            httpPost /api/system/messages/read-all 全部已读。
-->
<template>
  <view class="page">
    <view class="card">
      <view class="card-head">
        <view class="card-title">消息中心</view>
        <button class="action-btn" :disabled="loading" @click="loadData">刷新</button>
      </view>
      <view class="search-row">
        <input v-model="keyword" class="input search-input" placeholder="搜索标题或内容" confirm-type="search" @confirm="loadData" />
        <button class="search-btn" @click="loadData">搜索</button>
        <button class="read-all-btn" @click="markAllRead">全部已读</button>
      </view>
      <view v-if="loading" class="muted">加载中...</view>
      <view v-else-if="items.length === 0" class="muted">暂无消息</view>
      <view v-for="item in items" :key="item.id" class="message-item" @click="markRead(item)">
        <view class="message-head">
          <text class="message-title">{{ item.title }}</text>
          <text :class="['tag', item.isRead ? 'tag-default' : 'tag-success']">{{ item.isRead ? '已读' : '未读' }}</text>
        </view>
        <view class="message-content">{{ item.content }}</view>
        <view class="muted">{{ item.senderName || 'system' }} · {{ formatTime(item.createTime) }}</view>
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
      // 关键字筛选：为空时不向后端传递
      keyword: '',
      // 加载状态
      loading: false,
      // 消息列表数据
      items: [],
    };
  },
  onShow() {
    this.loadData();
  },
  onPullDownRefresh() {
    this.loadData().finally(() => uni.stopPullDownRefresh());
  },
  methods: {
    // 加载我的消息第一页，返回 Promise 供下拉刷新等待
    async loadData() {
      this.loading = true;
      try {
        const data = await httpGet('/api/system/messages/my', {
          pageIndex: 1,
          pageSize: 20,
          keyword: this.keyword || undefined,
        });
        this.items = (data && data.items) || [];
      } catch (error) {
        this.items = [];
      } finally {
        this.loading = false;
      }
    },
    // 点击未读消息标记已读并更新本地状态
    async markRead(item) {
      if (item.isRead) return;
      try {
        await httpPost(`/api/system/messages/${item.id}/read`);
        item.isRead = true;
        uni.showToast({ title: '已标记已读', icon: 'none' });
      } catch (error) {
        // 错误提示由请求封装处理
      }
    },
    // 一键全部已读并刷新列表
    async markAllRead() {
      try {
        await httpPost('/api/system/messages/read-all');
        uni.showToast({ title: '已全部标记已读', icon: 'none' });
        this.loadData();
      } catch (error) {
        // 错误提示由请求封装处理
      }
    },
    // 时间格式化：ISO 时间转 YYYY-MM-DD HH:mm:ss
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
.search-row { display: flex; align-items: center; margin-bottom: 20rpx; }
.search-input { flex: 1; margin-right: 12rpx; }
.search-btn, .read-all-btn { margin: 0 0 0 10rpx; font-size: 24rpx; line-height: 1.5; padding: 8rpx 16rpx; }
.message-item { padding: 20rpx 0; border-bottom: 1rpx solid #f0f0f0; }
.message-item:last-child { border-bottom: none; }
.message-head { display: flex; justify-content: space-between; align-items: center; margin-bottom: 8rpx; }
.message-title { font-size: 28rpx; font-weight: 600; flex: 1; margin-right: 12rpx; }
.message-content { font-size: 25rpx; color: #4b5563; margin-bottom: 8rpx; }
.tag { padding: 4rpx 14rpx; border-radius: 18rpx; font-size: 22rpx; }
.tag-success { background: #e6f4ff; color: #1677ff; }
.tag-default { background: #f3f4f6; color: #6b7280; }
</style>
