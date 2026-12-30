/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/theme.js
 * 模块职责：界面主题偏好仓库（Pinia），管理亮/暗模式、Ant Design 主题色、紧凑模式以及侧边栏背景色/文字色。
 * 主要功能：
 * - 定义主题色、侧边栏背景色与文字色的预设色板；
 * - 启动时从 localStorage 读取偏好并做合法性校验（模式枚举、预设色、十六进制颜色正则），非法值回退默认；
 * - antdTheme getter 组合 Ant Design Vue 的算法（暗色/默认 + 紧凑）与 token 供 a-config-provider 使用；
 * - apply 将偏好写入 CSS 变量（--lx-primary/--lx-sider-bg/--lx-sider-text）与 colorScheme 并持久化；
 * - 提供切换模式、设置各项颜色、切换紧凑与恢复默认等 action。
 */
import { defineStore } from 'pinia';
import { theme } from 'ant-design-vue';

// localStorage 中保存主题偏好 JSON 的键名。
export const THEME_STORAGE_KEY = 'lunarxanadu_theme_prefs';
// 侧边栏默认背景色（深海蓝）与默认文字色（云雾白）。
export const DEFAULT_SIDER_COLOR = '#001529';
export const DEFAULT_SIDER_TEXT_COLOR = '#d9d9d9';

// 主题主色色板：名称用于提示文案，value 为十六进制颜色值，同时用于校验用户偏好是否在预设范围内。
export const themePresets = [
  { name: '拂晓蓝', value: '#1677ff' },
  { name: '极光绿', value: '#52c41a' },
  { name: '酱紫', value: '#722ed1' },
  { name: '日暮橙', value: '#fa8c16' },
  { name: '薄暮红', value: '#f5222d' },
  { name: '明青', value: '#13c2c2' },
  { name: '桃红', value: '#eb2f96' },
  { name: '火山', value: '#fa541c' },
  { name: '青柠', value: '#a0d911' },
  { name: '靛蓝', value: '#2f54eb' },
  { name: '极客蓝', value: '#1d39c4' },
  { name: '玫瑰红', value: '#c41d7f' },
  { name: '青竹', value: '#08979c' },
  { name: '金色', value: '#d48806' },
];

// 侧边栏背景色预设色板。
export const sidebarPresets = [
  { name: '深海蓝', value: '#001529' },
  { name: '石墨黑', value: '#1f1f1f' },
  { name: '夜空紫', value: '#1f1235' },
  { name: '墨绿', value: '#0b2e1f' },
  { name: '深青', value: '#0d2538' },
  { name: '酒红', value: '#2a1215' },
  { name: '深灰', value: '#2b2b2b' },
  { name: '藏蓝', value: '#102a43' },
];

// 侧边栏文字色预设色板，用于适配不同深浅的菜单背景。
export const sidebarTextPresets = [
  { name: '云雾白', value: '#d9d9d9' },
  { name: '纯白', value: '#ffffff' },
  { name: '暖金', value: '#ffd666' },
  { name: '薄荷绿', value: '#b7eb8f' },
  { name: '天空蓝', value: '#91d5ff' },
  { name: '丁香紫', value: '#d3adf7' },
  { name: '樱花粉', value: '#ffadd2' },
  { name: '杏橙', value: '#ffc069' },
  { name: '水青', value: '#87e8de' },
  { name: '珊瑚红', value: '#ff7875' },
];

/**
 * 校验字符串是否为合法的十六进制颜色值（支持 3/4/6/8 位，如 #fff 或 #001529）。
 * 用于防止 localStorage 中被篡改的非法颜色值写入 CSS 变量。
 * @param {*} value 待校验值
 * @returns {boolean} 是否为合法十六进制颜色
 */
function isValidColor(value) {
  return typeof value === 'string' && /^#[0-9a-fA-F]{3,8}$/.test(value);
}

/**
 * 从 localStorage 读取主题偏好 JSON。
 * 解析失败、非对象或不存在时返回空对象，由后续初始化逻辑回退到默认主题。
 * @returns {object} 主题偏好对象
 */
function loadPrefs() {
  try {
    const raw = localStorage.getItem(THEME_STORAGE_KEY);
    const parsed = raw ? JSON.parse(raw) : {};
    return parsed && typeof parsed === 'object' ? parsed : {};
  } catch {
    return {};
  }
}

// 启动时一次性计算初始状态：模式仅接受 dark/light；主色必须在预设色板中；侧边栏颜色需通过十六进制校验，否则回退默认值。
const initial = loadPrefs();
const initialMode = initial.mode === 'dark' ? 'dark' : 'light';
const initialColor = themePresets.some((item) => item.value === initial.color)
  ? initial.color
  : themePresets[0].value;
const initialSiderColor = isValidColor(initial.siderColor) ? initial.siderColor : DEFAULT_SIDER_COLOR;
const initialSiderTextColor = isValidColor(initial.siderTextColor)
  ? initial.siderTextColor
  : DEFAULT_SIDER_TEXT_COLOR;

export const useThemeStore = defineStore('theme', {
  state: () => ({
    // 亮/暗模式，取值为 'light' 或 'dark'。
    mode: initialMode,
    // Ant Design 主色 token，同时写入全局 CSS 变量 --lx-primary 驱动自定义样式。
    primaryColor: initialColor,
    // 侧边栏背景色，写入 --lx-sider-bg。
    siderColor: initialSiderColor,
    // 侧边栏文字色，写入 --lx-sider-text。
    siderTextColor: initialSiderTextColor,
    // 是否启用 Ant Design 紧凑算法（缩小控件尺寸与间距）。
    compact: initial.compact === true,
  }),
  getters: {
    // 当前是否处于暗色模式，用于页头主题图标与开关状态展示。
    isDark: (state) => state.mode === 'dark',
    /**
     * 生成传给 a-config-provider 的 Ant Design 主题配置。
     * 算法组合：暗色/默认算法 + 可选紧凑算法；token 设置主色与统一圆角 6px。
     */
    antdTheme: (state) => {
      const algorithms = [state.mode === 'dark' ? theme.darkAlgorithm : theme.defaultAlgorithm];
      if (state.compact) {
        algorithms.push(theme.compactAlgorithm);
      }
      return {
        algorithm: algorithms,
        token: {
          colorPrimary: state.primaryColor,
          borderRadius: 6,
        },
      };
    },
  },
  actions: {
    /**
     * 将当前主题偏好序列化写入 localStorage。
     * 捕获隐私模式或配额不足导致的写入异常，避免阻塞主题切换交互。
     */
    persist() {
      try {
        localStorage.setItem(
          THEME_STORAGE_KEY,
          JSON.stringify({
            mode: this.mode,
            color: this.primaryColor,
            siderColor: this.siderColor,
            siderTextColor: this.siderTextColor,
            compact: this.compact,
          }),
        );
      } catch {
        // 忽略隐私模式下的 localStorage 写入异常。
      }
    },
    /**
     * 将主题偏好应用到 DOM 并持久化：
     * - documentElement.dataset.theme 供 CSS 选择器区分亮/暗色变量；
     * - 写入 --lx-primary、--lx-sider-bg、--lx-sider-text 三个全局 CSS 变量；
     * - colorScheme 同步原生滚动条/表单控件的亮暗外观。
     */
    apply() {
      document.documentElement.dataset.theme = this.mode;
      document.documentElement.style.setProperty('--lx-primary', this.primaryColor);
      document.documentElement.style.setProperty('--lx-sider-bg', this.siderColor);
      document.documentElement.style.setProperty('--lx-sider-text', this.siderTextColor);
      document.documentElement.style.colorScheme = this.mode;
      this.persist();
    },
    /**
     * 设置亮/暗模式，非 'dark' 的入参统一归一化为 'light'，随后立即应用并持久化。
     * @param {string} mode 目标模式
     */
    setMode(mode) {
      this.mode = mode === 'dark' ? 'dark' : 'light';
      this.apply();
    },
    /**
     * 在亮色与暗色模式之间切换。
     */
    toggleMode() {
      this.setMode(this.mode === 'dark' ? 'light' : 'dark');
    },
    /**
     * 设置主题主色，忽略非法十六进制颜色。
     * @param {string} color 十六进制颜色值
     */
    setPrimaryColor(color) {
      if (!isValidColor(color)) {
        return;
      }
      this.primaryColor = color;
      this.apply();
    },
    /**
     * 设置侧边栏背景色，忽略非法十六进制颜色。
     * @param {string} color 十六进制颜色值
     */
    setSiderColor(color) {
      if (!isValidColor(color)) {
        return;
      }
      this.siderColor = color;
      this.apply();
    },
    /**
     * 设置侧边栏文字色，忽略非法十六进制颜色。
     * @param {string} color 十六进制颜色值
     */
    setSiderTextColor(color) {
      if (!isValidColor(color)) {
        return;
      }
      this.siderTextColor = color;
      this.apply();
    },
    /**
     * 开启或关闭紧凑模式，强制转为布尔值后应用。
     * @param {boolean} value 是否启用紧凑模式
     */
    setCompact(value) {
      this.compact = !!value;
      this.apply();
    },
    /**
     * 恢复全部主题偏好为默认值并立即应用持久化。
     */
    reset() {
      this.mode = 'light';
      this.primaryColor = themePresets[0].value;
      this.siderColor = DEFAULT_SIDER_COLOR;
      this.siderTextColor = DEFAULT_SIDER_TEXT_COLOR;
      this.compact = false;
      this.apply();
    },
  },
});
