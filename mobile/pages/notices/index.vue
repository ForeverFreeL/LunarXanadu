<!--
  mobile/pages/notices/index.vue —— 移动端公告列表页。

  职责与关键流程：
  1. 进入页面（onLoad）时调用 GET /api/system/notices 加载公告第一页（pageIndex:1、pageSize:20），
     支持按关键字模糊搜索标题或内容；未输入关键字时不传 keyword 参数。
  2. 展示每条公告的标题、状态标签（0 草稿 / 1 已发布 / 2 已关闭）、正文内容、
     发布人（缺失时回退创建人）以及发布时间（缺失时回退创建时间）。
  3. 搜索框支持键盘“搜索”确认（confirm）和点击“搜索”按钮两种触发方式；
     页面开启了下拉刷新，下拉时重新请求当前关键字对应的第一页数据。
  4. 无数据或当前账号没有公告访问权限时后端可能返回空列表，页面统一显示
     “暂无公告或暂无访问权限”空状态；请求失败时清空列表避免残留旧搜索结果。
-->
<template>
  <!-- 公告页容器：整页由一张公告卡片构成，包含搜索栏、加载/空状态与公告列表 -->
  <view class="page">
    <view class="card">
      <view class="card-title">公告列表</view>
      <!-- 搜索栏：输入框双向绑定 keyword，回车确认或点击搜索按钮都会调用 loadData 重新查询第一页 -->
      <view class="search-row">
        <input v-model="keyword" class="input search-input" placeholder="搜索公告标题或内容" confirm-type="search" @confirm="loadData" />
        <button class="search-btn" @click="loadData">搜索</button>
      </view>
      <!-- 状态提示：请求中显示加载中，非加载且列表为空时显示空状态/无权限提示 -->
      <view v-if="loading" class="muted">加载中...</view>
      <view v-else-if="items.length === 0" class="muted">暂无公告或暂无访问权限</view>
      <!-- 公告列表：逐条渲染标题、状态标签、正文、发布人/创建人与发布时间/创建时间 -->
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
// httpGet：公告查询为需要登录态的 GET 请求，由请求封装自动附加令牌与租户头并统一处理错误提示。
import { httpGet } from '../../common/request';

export default {
  data() {
    return {
      // 搜索关键字：绑定搜索输入框，发起请求时作为 keyword 传给后端；空字符串表示不过滤。
      keyword: '',
      // 列表加载标记：控制“加载中...”提示显示，并在请求开始/结束时切换。
      loading: false,
      // 当前展示的公告数组，每项包含 id、标题、内容、状态、发布人、发布/创建时间等字段。
      items: [],
    };
  },
  // 页面首次加载时立即拉取公告列表（默认第一页、无关键字）。
  onLoad() {
    this.loadData();
  },
  // 原生下拉刷新：重新请求当前关键字对应列表，无论成功失败都在 finally 中停止下拉动画。
  onPullDownRefresh() {
    this.loadData().finally(() => uni.stopPullDownRefresh());
  },
  methods: {
    // 加载公告第一页数据（固定 pageSize 20，暂不支持滚动分页）。
    // 返回 Promise 供下拉刷新链式调用；成功时替换列表，失败时清空列表。
    // 接口错误 toast 由请求封装统一处理，本方法只负责界面状态收敛。
    async loadData() {
      this.loading = true;
      try {
        const data = await httpGet('/api/system/notices', {
          pageIndex: 1,
          pageSize: 20,
          // 关键空值处理：无关键字时传 undefined，uni.request 序列化查询参数时会忽略该字段，
          // 避免向把空串当作模糊匹配条件的后端发送无意义参数。
          keyword: this.keyword || undefined,
        });
        // 后端分页结构中的 items 为当前页记录；data 为空或缺少 items 时回退空数组。
        this.items = (data && data.items) || [];
      } catch (error) {
        // 请求失败（无权限、401 已跳登录或网络异常等）时清空旧数据，
        // 防止把上一次搜索结果误展示为当前关键字的结果；错误提示已由请求封装负责。
        this.items = [];
      } finally {
        // 无论成功失败都关闭加载状态，避免“加载中...”一直停留。
        this.loading = false;
      }
    },
    // 公告状态到中文文案的映射：0 草稿、1 已发布、2 已关闭，未知状态统一显示“未知”。
    statusLabel(status) {
      return { 0: '草稿', 1: '已发布', 2: '已关闭' }[status] || '未知';
    },
    // 时间展示格式化：ISO 字符串替换 'T' 为空格并截取到秒；空值显示 '-'。
    formatTime(value) {
      if (!value) return '-';
      return String(value).replace('T', ' ').slice(0, 19);
    },
  },
};
</script>

<style scoped>
/* 搜索行：输入框自适应占满剩余宽度，搜索按钮固定宽度，右对齐排列。 */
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
/* 单条公告：纵向排布并以底部分隔线区分，最后一条去掉分隔线。 */
.notice-item {
  padding: 22rpx 0;
  border-bottom: 1rpx solid #f0f0f0;
}
.notice-item:last-child {
  border-bottom: none;
}
/* 公告头部：标题占左侧弹性空间，状态标签固定在右侧。 */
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
/* 公告正文：比标题略小的灰色文字，完整展示接口返回的 content。 */
.notice-content {
  font-size: 26rpx;
  color: #4b5563;
  margin-bottom: 8rpx;
}
/* 状态标签通用样式与两种配色：已发布绿色、草稿/关闭灰色。 */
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
