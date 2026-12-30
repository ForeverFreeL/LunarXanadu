<!--
  页面/组件说明：mobile/pages/notices/index.vue
  功能概述：uni-app 移动端页面与公共请求封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <view class="page">
    <view class="card">
      <view class="card-title">公告列表</view>
      <view class="search-row">
        <input v-model="keyword" class="input search-input" placeholder="搜索公告标题或内容" confirm-type="search" @confirm="loadData" />
        <button class="search-btn" @click="loadData">搜索</button>
      </view>
      <view v-if="loading" class="muted">加载中...</view>
      <view v-else-if="items.length === 0" class="muted">暂无公告或暂无访问权限</view>
      <view v-for="item in items" :key="item.id" class="notice-item">
        <view class="notice-head">
          <text class="notice-title">{{ item.title }}</text>
          <text :class="['tag', item.status === 1 ? 'tag-success' : 'tag-default']">{{ statusLabel(item.status) }}</text>
        </view>
        <view class="notice-content">{{ item.content }}</view>
        <view class="muted">{{ item.publishBy || item.createBy || '-' }} · {{ formatTime(item.publishTime || item.createTime) }}</view>
      </view>
    </view>
  </view>
</template>

<script>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { httpGet } from '../../common/request';

export default {
  data() {
    return {
      keyword: '',
      loading: false,
      items: [],
    };
  },
  onLoad() {
    this.loadData();
  },
  onPullDownRefresh() {
    this.loadData().finally(() => uni.stopPullDownRefresh());
  },
  methods: {
    async loadData() {
      this.loading = true;
      try {
        const data = await httpGet('/api/system/notices', {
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
    statusLabel(status) {
      return { 0: '草稿', 1: '已发布', 2: '已关闭' }[status] || '未知';
    },
    formatTime(value) {
      if (!value) return '-';
      return String(value).replace('T', ' ').slice(0, 19);
    },
  },
};
</script>

<style scoped>
.search-row {
  display: flex;
  align-items: center;
  margin-bottom: 24rpx;
}
.search-input {
  flex: 1;
  margin-right: 16rpx;
}
.search-btn {
  width: 140rpx;
  height: 84rpx;
  line-height: 84rpx;
  font-size: 28rpx;
  background: #1677ff;
  color: #ffffff;
  border-radius: 14rpx;
  padding: 0;
  margin: 0;
}
.notice-item {
  padding: 22rpx 0;
  border-bottom: 1rpx solid #f0f0f0;
}
.notice-item:last-child {
  border-bottom: none;
}
.notice-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 10rpx;
}
.notice-title {
  font-size: 30rpx;
  font-weight: 600;
  flex: 1;
  margin-right: 12rpx;
}
.notice-content {
  font-size: 26rpx;
  color: #4b5563;
  margin-bottom: 8rpx;
}
.tag {
  padding: 4rpx 16rpx;
  border-radius: 20rpx;
  font-size: 22rpx;
}
.tag-success {
  background: #f6ffed;
  color: #389e0d;
}
.tag-default {
  background: #f3f4f6;
  color: #6b7280;
}
</style>
