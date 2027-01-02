<!-- 移动端审批待办页：展示待办审批任务与我的申请，支持通过、驳回、查看详情与评论，以及催办、撤回、恢复、取消。 -->
<!--
  mobile/pages/approvals/index.vue —— 移动端审批待办页。
  职责：加载当前用户待办审批任务与我的申请，支持通过/驳回并填写审批意见；点击任意申请打开审批详情面板，
        查看流程变量、审批记录与评论，可发表评论、催办审批人、撤回/恢复/取消自己的申请。
  调用链路：GET /api/approval/tasks/mine → 待办；POST /api/approval/tasks/{id}/handle → 通过/驳回；
            GET /api/approval/instances/mine → 我的申请；GET /api/approval/instances/{id} → 审批详情；
            POST /api/approval/instances/{id}/comments → 发表评论；POST /api/approval/instances/{id}/urge → 催办；
            POST /api/approval/instances/{id}/withdraw|resume|cancel → 撤回/恢复/取消申请。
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
        <view class="approval-title" @click="openDetail(item.instanceId)">{{ item.instanceTitle || item.title || ('审批任务 #' + item.id) }}</view>
        <view class="muted">流程：{{ item.flowName || '-' }} · 当前节点：{{ item.nodeName || '-' }}</view>
        <view v-if="item.instanceStatus === 4" class="paused-tip">该申请已暂停，暂不可处理</view>
        <textarea v-model="item._comment" class="comment-input" placeholder="审批意见（选填）" maxlength="1000" auto-height />
        <view class="btn-row">
          <button class="approve-btn" :disabled="item.instanceStatus === 4" @click="handle(item, true)">通过</button>
          <button class="reject-btn" :disabled="item.instanceStatus === 4" @click="handle(item, false)">驳回</button>
          <button class="plain-btn" @click="openDetail(item.instanceId)">详情</button>
        </view>
      </view>
    </view>

    <view class="card">
      <view class="card-title">我的申请</view>
      <view v-if="instances.length === 0" class="muted">暂无申请记录</view>
      <view v-for="item in instances" :key="item.id" class="approval-item">
        <view class="approval-title" @click="openDetail(item.id)">{{ item.title }}</view>
        <view class="muted">{{ item.flowName }} · {{ statusLabel(item.status) }} · {{ formatTime(item.createTime) }}</view>
        <view class="btn-row mine-actions">
          <button class="plain-btn" @click="openDetail(item.id)">详情</button>
          <button v-if="item.status === 0" class="plain-btn" @click="urge(item)">催办</button>
          <button v-if="item.status === 0" class="reject-btn" @click="withdraw(item)">撤回</button>
          <button v-if="item.status === 4" class="approve-btn" @click="resume(item)">恢复</button>
          <button v-if="item.status === 0 || item.status === 4" class="reject-btn" @click="cancel(item)">取消</button>
        </view>
      </view>
    </view>

    <!-- 审批详情浮层：展示基本信息、申请变量、审批记录与评论，支持发表评论 -->
    <view v-if="detailOpen" class="detail-mask">
      <view class="detail-panel">
        <view class="card-head">
          <view class="card-title">审批详情</view>
          <button class="action-btn" @click="closeDetail">关闭</button>
        </view>
        <view v-if="detailLoading" class="muted">加载中...</view>
        <template v-else-if="detail">
          <view class="detail-row"><text class="detail-label">申请标题</text><text>{{ detail.instance.title }}</text></view>
          <view class="detail-row"><text class="detail-label">流程</text><text>{{ detail.instance.flowName }} · {{ detail.instance.flowVersionNo ? ('v' + detail.instance.flowVersionNo) : '-' }}</text></view>
          <view class="detail-row"><text class="detail-label">状态</text><text>{{ statusLabel(detail.instance.status) }}</text></view>
          <view class="detail-row"><text class="detail-label">申请人</text><text>{{ detail.instance.applicantName }}</text></view>
          <view class="detail-row"><text class="detail-label">申请内容</text><text>{{ detail.instance.content || '-' }}</text></view>

          <view v-if="variableEntries.length" class="section">
            <view class="section-title">申请变量</view>
            <view v-for="entry in variableEntries" :key="entry.key" class="detail-row">
              <text class="detail-label">{{ entry.key }}</text><text>{{ entry.value }}</text>
            </view>
          </view>

          <view class="section">
            <view class="section-title">审批记录</view>
            <view v-if="detail.records && detail.records.length === 0" class="muted">暂无审批记录</view>
            <view v-for="record in detail.records || []" :key="record.id" class="record-item">
              <view><text class="record-name">{{ record.operatorName }}</text> · {{ actionLabel(record.action) }} · {{ formatTime(record.actionTime) }}</view>
              <view class="muted">{{ record.nodeName }}<text v-if="record.comment"> · {{ record.comment }}</text></view>
            </view>
          </view>

          <view class="section">
            <view class="section-title">审批评论</view>
            <view v-if="detail.comments && detail.comments.length === 0" class="muted">暂无评论</view>
            <view v-for="comment in detail.comments || []" :key="comment.id" class="record-item">
              <view><text class="record-name">{{ comment.userName }}</text> · {{ formatTime(comment.createTime) }}</view>
              <view class="comment-body">{{ comment.content }}</view>
              <view v-if="comment.attachments && comment.attachments.length" class="muted">
                附件：{{ comment.attachments.map((att) => att.name).join('、') }}
              </view>
            </view>
            <textarea v-model="commentText" class="comment-input" placeholder="发表审批评论" maxlength="2000" auto-height />
            <button class="approve-btn comment-submit" :disabled="commentSaving" @click="submitComment">发表评论</button>
          </view>
        </template>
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
      // 审批详情浮层开关、加载状态与详情数据
      detailOpen: false,
      detailLoading: false,
      detail: null,
      // 详情评论输入与提交状态
      commentText: '',
      commentSaving: false,
    };
  },
  computed: {
    // 申请变量可读条目：安全解析实例 variablesJson 对象后逐项转换文本展示
    variableEntries() {
      const raw = this.detail && this.detail.instance && this.detail.instance.variablesJson;
      if (!raw) return [];
      try {
        const parsed = JSON.parse(raw);
        if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) return [];
        return Object.entries(parsed).map(([key, value]) => ({
          key,
          value: typeof value === 'string' ? value : JSON.stringify(value),
        }));
      } catch (error) {
        return [];
      }
    },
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
    // 通过或驳回待办任务，提交审批意见后重新加载列表；暂停中的申请按钮已禁用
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
    // 打开审批详情并加载实例、审批记录与评论
    async openDetail(id) {
      if (!id) return;
      this.detailOpen = true;
      this.detailLoading = true;
      this.detail = null;
      this.commentText = '';
      try {
        this.detail = await httpGet(`/api/approval/instances/${id}`);
      } catch (error) {
        // 错误提示由请求封装处理
      } finally {
        this.detailLoading = false;
      }
    },
    // 关闭详情浮层并清空当前详情数据
    closeDetail() {
      this.detailOpen = false;
      this.detail = null;
      this.commentText = '';
    },
    // 刷新当前详情数据，用于评论提交后即时回显
    async reloadDetail() {
      if (!this.detail) return;
      const id = this.detail.instance.id;
      try {
        this.detail = await httpGet(`/api/approval/instances/${id}`);
      } catch (error) {
        // 错误提示由请求封装处理
      }
    },
    // 发表评论：校验非空后提交并刷新详情评论列表
    async submitComment() {
      const content = (this.commentText || '').trim();
      if (!content) {
        uni.showToast({ title: '请输入评论内容', icon: 'none' });
        return;
      }
      if (!this.detail) return;
      this.commentSaving = true;
      try {
        await httpPost(`/api/approval/instances/${this.detail.instance.id}/comments`, { content });
        this.commentText = '';
        uni.showToast({ title: '评论成功', icon: 'none' });
        await this.reloadDetail();
      } catch (error) {
        // 错误提示由请求封装处理
      } finally {
        this.commentSaving = false;
      }
    },
    // 二次确认后执行实例操作：用于催办、撤回、恢复、取消
    async confirmAction(content, action) {
      uni.showModal({
        title: '操作确认',
        content,
        success: async (res) => {
          if (!res.confirm) return;
          try {
            await action();
            uni.showToast({ title: '操作成功', icon: 'none' });
            this.loadData();
            if (this.detail) await this.reloadDetail();
          } catch (error) {
            // 错误提示由请求封装处理
          }
        },
      });
    },
    // 催办当前申请待办审批人
    urge(item) {
      this.confirmAction(`确认催办申请「${item.title}」？`, () => httpPost(`/api/approval/instances/${item.id}/urge`));
    },
    // 撤回进行中的申请
    withdraw(item) {
      this.confirmAction(`确认撤回申请「${item.title}」？`, () => httpPost(`/api/approval/instances/${item.id}/withdraw`));
    },
    // 恢复已暂停的申请
    resume(item) {
      this.confirmAction(`确认恢复申请「${item.title}」？`, () => httpPost(`/api/approval/instances/${item.id}/resume`));
    },
    // 取消审批中或已暂停的申请
    cancel(item) {
      this.confirmAction(`确认取消申请「${item.title}」？`, () => httpPost(`/api/approval/instances/${item.id}/cancel`));
    },
    // 审批实例状态中文文案：0 审批中/1 已通过/2 已驳回/3 已撤回/4 已暂停/5 已取消
    statusLabel(status) {
      return { 0: '审批中', 1: '已通过', 2: '已驳回', 3: '已撤回', 4: '已暂停', 5: '已取消' }[status] || '未知';
    },
    // 审批动作中文文案
    actionLabel(action) {
      return {
        submit: '发起申请',
        approve: '通过',
        reject: '驳回',
        withdraw: '撤回',
        transfer: '转交',
        add_sign: '加签',
        skip: '条件跳过',
        urge: '催办',
        pause: '暂停',
        resume: '恢复',
        cancel: '取消',
      }[action] || action;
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
.card-title { font-size: 30rpx; font-weight: 600; }
.action-btn { margin: 0; font-size: 24rpx; line-height: 1.5; padding: 8rpx 20rpx; }
.approval-item { padding: 20rpx 0; border-bottom: 1rpx solid #f0f0f0; }
.approval-item:last-child { border-bottom: none; }
.approval-title { font-size: 28rpx; font-weight: 600; margin-bottom: 8rpx; }
.muted { color: #8c8c8c; font-size: 24rpx; }
.paused-tip { color: #fa8c16; font-size: 24rpx; margin-top: 6rpx; }
.comment-input { width: 100%; box-sizing: border-box; min-height: 70rpx; border: 1rpx solid #e5e7eb; border-radius: 10rpx; padding: 12rpx; margin: 12rpx 0; font-size: 25rpx; }
.btn-row { display: flex; gap: 12rpx; flex-wrap: wrap; }
.approve-btn, .reject-btn, .plain-btn { flex: 1; min-width: 140rpx; margin: 0; font-size: 26rpx; line-height: 2.2; }
.approve-btn { background: #1677ff; color: #ffffff; }
.reject-btn { background: #fff1f0; color: #cf1322; }
.plain-btn { background: #f5f5f5; color: #333333; }
.detail-mask { position: fixed; left: 0; right: 0; top: 0; bottom: 0; background: rgba(0, 0, 0, 0.45); z-index: 99; display: flex; align-items: flex-end; }
.detail-panel { width: 100%; max-height: 88vh; overflow-y: auto; background: #ffffff; border-radius: 24rpx 24rpx 0 0; padding: 24rpx; box-sizing: border-box; }
.detail-row { display: flex; gap: 16rpx; padding: 8rpx 0; font-size: 25rpx; }
.detail-label { flex: 0 0 130rpx; color: #8c8c8c; }
.section { margin-top: 20rpx; padding-top: 16rpx; border-top: 1rpx solid #f0f0f0; }
.section-title { font-size: 27rpx; font-weight: 600; margin-bottom: 10rpx; }
.record-item { padding: 10rpx 0; font-size: 25rpx; border-bottom: 1rpx solid #f5f5f5; }
.record-item:last-child { border-bottom: none; }
.record-name { font-weight: 600; }
.comment-body { margin-top: 6rpx; white-space: pre-wrap; }
.comment-submit { margin-top: 8rpx; }
</style>
