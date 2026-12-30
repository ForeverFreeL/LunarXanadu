<!--
  文件说明：src/LunarXanadu.Frontend/src/components/IconPicker.vue
  模块职责：Ant Design Vue 图标可视化选择器，供菜单管理等表单直接点选图标，避免用户手动输入图标组件代码。
  主要功能：
  - 触发框展示当前已选图标与图标名称，支持一键清空已选图标；
  - 点击触发框弹出图标面板，可按英文图标名或中文关键词搜索并直接点选；
  - v-model 仍输出图标组件名称字符串（如 UserOutlined），与后端 sys_menu.icon 存储格式保持兼容；
  - 使用 Ant Design Vue 官方图标集合中的 Outlined 线性图标，保证侧边栏 resolveIcon 能正确渲染。
-->
<template>
  <a-popover
    v-model:open="open"
    trigger="click"
    placement="bottomLeft"
    :overlay-style="{ width: '560px', maxWidth: '90vw' }"
    overlay-class-name="icon-picker-popover"
  >
    <!-- 触发框：模拟输入框外观，展示当前选中图标；右侧点击清空或展开图标面板 -->
    <div
      class="icon-picker-trigger"
      :class="{ 'is-disabled': disabled, 'is-open': open }"
      data-testid="menu-icon-picker"
      @click="toggleOpen"
    >
      <span v-if="modelValue" class="icon-picker-selected">
        <component :is="selectedIcon" class="icon-picker-selected-icon" />
        <span class="icon-picker-selected-name">{{ modelValue }}</span>
      </span>
      <span v-else class="icon-picker-placeholder">{{ placeholder }}</span>
      <span class="icon-picker-suffix">
        <a-button
          v-if="modelValue && !disabled"
          type="text"
          size="small"
          class="icon-picker-clear"
          aria-label="清空图标"
          @click.stop="clearIcon"
        >
          <CloseCircleOutlined />
        </a-button>
        <DownOutlined class="icon-picker-arrow" />
      </span>
    </div>

    <!-- 弹出面板：搜索框 + 可滚动图标网格，点击任意图标立即选中并关闭面板 -->
    <template #content>
      <div class="icon-picker-panel">
        <a-input
          v-model:value="keyword"
          allow-clear
          placeholder="搜索图标名称或中文关键词，如 user / 用户 / 设置"
          class="icon-picker-search"
        >
          <template #prefix><SearchOutlined /></template>
        </a-input>
        <div v-if="filteredIcons.length" class="icon-picker-grid">
          <button
            v-for="name in filteredIcons"
            :key="name"
            type="button"
            class="icon-picker-item"
            :class="{ 'is-active': modelValue === name }"
            :title="name"
            :data-testid="`icon-picker-item-${name}`"
            @click="selectIcon(name)"
          >
            <component :is="resolveIcon(name)" class="icon-picker-item-icon" />
            <span class="icon-picker-item-name">{{ displayName(name) }}</span>
          </button>
        </div>
        <a-empty v-else description="未找到匹配的图标" :image="simpleImage" />
      </div>
    </template>
  </a-popover>
</template>

<script setup>
/**
 * 脚本逻辑分区：
 * 1. 读取 Ant Design Vue 全部 Outlined 图标名称并建立中文关键词映射；
 * 2. 维护弹层开关与搜索关键词，过滤图标列表；
 * 3. 处理图标选中与清空，通过 v-model 向上抛出后端可存储的图标名称字符串。
 */
import { computed, ref, watch } from 'vue';
import * as AntIcons from '@ant-design/icons-vue';
import { CloseCircleOutlined, DownOutlined, SearchOutlined } from '@ant-design/icons-vue';
import { Empty } from 'ant-design-vue';
import { resolveIcon } from '../utils/icons';

// 定义 v-model 属性与变更事件：modelValue 为图标组件名字符串，空字符串表示未选择图标
const props = defineProps({
  modelValue: {
    type: String,
    default: '',
  },
  placeholder: {
    type: String,
    default: '点击选择图标',
  },
  disabled: {
    type: Boolean,
    default: false,
  },
});
const emit = defineEmits(['update:modelValue']);

// 图标搜索弹层显隐状态
const open = ref(false);
// 图标搜索关键词：支持英文名称模糊匹配及中文别名匹配
const keyword = ref('');
// 空状态使用简洁图片，避免在弹层内展示体积过大的默认插画
const simpleImage = Empty.PRESENTED_IMAGE_SIMPLE;

// 常用图标中文关键词映射：帮助不熟悉英文图标名的用户通过中文快速检索
const ICON_KEYWORDS = {
  UserOutlined: '用户 人员',
  TeamOutlined: '团队 角色 用户组',
  UsergroupAddOutlined: '添加用户组 角色',
  IdcardOutlined: '身份 证件 岗位',
  ApartmentOutlined: '组织 机构 部门',
  MenuOutlined: '菜单',
  AppstoreOutlined: '应用 图标 网格',
  AppstoreAddOutlined: '新增应用 新增模块',
  DashboardOutlined: '仪表盘 首页 工作台',
  HomeOutlined: '首页 主页',
  SettingOutlined: '设置 配置 系统',
  ControlOutlined: '控制 参数 配置',
  ToolOutlined: '工具 配置 维修',
  BgColorsOutlined: '主题 颜色 样式',
  SkinOutlined: '主题 皮肤',
  LockOutlined: '锁 权限 密码',
  SafetyOutlined: '安全 权限 防护',
  SafetyCertificateOutlined: '安全证书 权限',
  KeyOutlined: '密钥 密码 权限',
  AuditOutlined: '审计 日志 审核',
  FileTextOutlined: '文件 文本 文档',
  FileOutlined: '文件',
  FolderOutlined: '文件夹 目录',
  FolderOpenOutlined: '文件夹 目录 打开',
  DatabaseOutlined: '数据库 数据',
  TableOutlined: '表格 数据表',
  ProfileOutlined: '档案 资料 列表',
  SolutionOutlined: '方案 审批 流程',
  BellOutlined: '消息 通知 提醒',
  MessageOutlined: '消息 站内信 聊天',
  MailOutlined: '邮件 邮箱',
  SendOutlined: '发送 消息',
  NotificationOutlined: '公告 通知 广播',
  GlobalOutlined: '全局 语言 网站',
  ApiOutlined: '接口 API 开放平台',
  CloudOutlined: '云 云服务',
  CloudServerOutlined: '云服务器 服务',
  ServerOutlined: '服务器 监控',
  MonitorOutlined: '监控 显示器',
  DesktopOutlined: '桌面 电脑',
  MobileOutlined: '手机 移动端',
  CodeOutlined: '代码 开发',
  BugOutlined: '缺陷 调试',
  ExperimentOutlined: '实验 测试',
  BuildOutlined: '构建 工程',
  DeploymentUnitOutlined: '部署 集群',
  ClusterOutlined: '集群 节点',
  PartitionOutlined: '分区 模块',
  LoginOutlined: '登录 进入',
  LogoutOutlined: '退出 登出',
  SearchOutlined: '搜索 查询',
  PlusOutlined: '新增 添加 加号',
  EditOutlined: '编辑 修改',
  DeleteOutlined: '删除 移除',
  DownloadOutlined: '下载 导出',
  UploadOutlined: '上传 导入',
  ImportOutlined: '导入 上传',
  ExportOutlined: '导出 下载',
  PrinterOutlined: '打印',
  QrcodeOutlined: '二维码 扫码',
  ScanOutlined: '扫描 扫码',
  CalendarOutlined: '日历 日期',
  ClockCircleOutlined: '时间 时钟',
  HistoryOutlined: '历史 记录',
  BarChartOutlined: '图表 统计 柱状图',
  PieChartOutlined: '图表 统计 饼图',
  LineChartOutlined: '图表 趋势 折线图',
  ShopOutlined: '商店 商城 业务',
  ShoppingCartOutlined: '购物车 订单',
  PayCircleOutlined: '支付 付款',
  AccountBookOutlined: '账本 财务',
  TransactionOutlined: '交易 流水',
  StarOutlined: '收藏 星标',
  HeartOutlined: '喜欢 爱心',
  CheckCircleOutlined: '完成 成功 确认',
  CloseCircleOutlined: '关闭 失败 取消',
  ExclamationCircleOutlined: '警告 提醒 异常',
  InfoCircleOutlined: '信息 提示 说明',
  QuestionCircleOutlined: '帮助 疑问',
  LinkOutlined: '链接 外链',
  TagsOutlined: '标签 分类',
  TagOutlined: '标签',
  FilterOutlined: '筛选 过滤',
  ReloadOutlined: '刷新 重载',
  SyncOutlined: '同步 刷新',
  ThunderboltOutlined: '闪电 快捷 任务',
  RocketOutlined: '发布 启动 火箭',
  CrownOutlined: '管理员 超级管理员 皇冠',
  ReadOutlined: '阅读 知识',
  BookOutlined: '书籍 知识 文档',
  PictureOutlined: '图片 图像',
  VideoCameraOutlined: '视频 摄像',
  AudioOutlined: '音频 语音',
  CustomerServiceOutlined: '客服 服务',
  WechatOutlined: '微信',
  DingdingOutlined: '钉钉',
  WeiboOutlined: '微博',
  AlipayCircleOutlined: '支付宝',
};

// 全部 Ant Design Vue Outlined 图标名称列表，按字母排序保证面板顺序稳定
const ICON_NAMES = Object.keys(AntIcons)
  .filter((name) => /^[A-Z][A-Za-z0-9]*Outlined$/.test(name) && AntIcons[name])
  .sort((a, b) => a.localeCompare(b));

// 当前选中图标组件：使用统一 resolveIcon 解析，非法名称回退默认图标避免空白
const selectedIcon = computed(() => resolveIcon(props.modelValue));

// 按搜索关键词过滤后的图标列表；空关键词返回全部图标，中文关键词匹配 ICON_KEYWORDS 映射
const filteredIcons = computed(() => {
  const kw = keyword.value.trim().toLowerCase();
  if (!kw) return ICON_NAMES;
  return ICON_NAMES.filter((name) => {
    const alias = ICON_KEYWORDS[name] || '';
    return name.toLowerCase().includes(kw) || alias.toLowerCase().includes(kw);
  });
});

// 弹层关闭时清空搜索关键词，下一次打开恢复到完整图标列表
watch(open, (value) => {
  if (!value) keyword.value = '';
});

// 图标网格中显示去掉 Outlined 后缀的简短名称，节省单元格空间并保持可读性
function displayName(name) {
  return name.replace(/Outlined$/, '');
}

// 切换图标弹出面板显隐；禁用状态下不响应点击
function toggleOpen() {
  if (props.disabled) return;
  open.value = !open.value;
}

// 选择图标：向外抛出图标组件名并关闭面板
function selectIcon(name) {
  emit('update:modelValue', name);
  open.value = false;
}

// 清空已选图标：抛出空字符串，允许目录或菜单不配置图标
function clearIcon() {
  emit('update:modelValue', '');
  open.value = false;
}
</script>

<style scoped>
/* 触发框：沿用 Ant 输入框边框与圆角，展示选中图标或占位文案 */
.icon-picker-trigger {
  display: flex;
  align-items: center;
  justify-content: space-between;
  width: 100%;
  min-height: 32px;
  padding: 4px 11px;
  border: 1px solid var(--lx-border, #d9d9d9);
  border-radius: 6px;
  background: var(--lx-bg-container, #ffffff);
  color: var(--lx-text, rgba(0, 0, 0, 0.88));
  cursor: pointer;
  transition: border-color 0.2s, box-shadow 0.2s;
}

/* 悬停和展开状态使用主题色边框，提供明确交互反馈 */
.icon-picker-trigger:hover,
.icon-picker-trigger.is-open {
  border-color: #1677ff;
  box-shadow: 0 0 0 2px rgba(22, 119, 255, 0.1);
}

/* 禁用状态降低视觉权重并禁止点击 */
.icon-picker-trigger.is-disabled {
  background: rgba(128, 128, 128, 0.12);
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.25));
  cursor: not-allowed;
}

.icon-picker-selected {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
  overflow: hidden;
}

.icon-picker-selected-icon {
  font-size: 16px;
  color: #1677ff;
  flex-shrink: 0;
}

.icon-picker-selected-name {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.icon-picker-placeholder {
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.25));
}

.icon-picker-suffix {
  display: inline-flex;
  align-items: center;
  gap: 2px;
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
  flex-shrink: 0;
}

.icon-picker-clear {
  color: var(--lx-text-secondary, rgba(0, 0, 0, 0.45));
}

.icon-picker-arrow {
  font-size: 12px;
}

/* 弹层内搜索框与图标网格之间保留 12px 间距 */
.icon-picker-panel {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

/* 图标网格：固定列宽、限高滚动，保证大量图标下弹层尺寸稳定不撑破屏幕 */
.icon-picker-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(76px, 1fr));
  gap: 6px;
  max-height: 320px;
  overflow-y: auto;
  padding-right: 2px;
}

/* 单个图标选项：上下排列图标与名称，悬停和选中态使用主题浅蓝背景 */
.icon-picker-item {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 4px;
  min-height: 64px;
  padding: 6px 4px;
  border: 1px solid transparent;
  border-radius: 6px;
  background: transparent;
  color: var(--lx-text, rgba(0, 0, 0, 0.75));
  cursor: pointer;
  transition: background-color 0.2s, border-color 0.2s, color 0.2s;
}

.icon-picker-item:hover {
  background: rgba(22, 119, 255, 0.08);
  color: #1677ff;
}

.icon-picker-item.is-active {
  border-color: #1677ff;
  background: rgba(22, 119, 255, 0.12);
  color: #1677ff;
}

.icon-picker-item-icon {
  font-size: 20px;
}

.icon-picker-item-name {
  width: 100%;
  overflow: hidden;
  color: inherit;
  font-size: 11px;
  line-height: 16px;
  text-align: center;
  text-overflow: ellipsis;
  white-space: nowrap;
}
</style>
