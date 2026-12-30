/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/theme.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import { defineStore } from 'pinia';
import { theme } from 'ant-design-vue';

export const THEME_STORAGE_KEY = 'lunarxanadu_theme_prefs';
export const DEFAULT_SIDER_COLOR = '#001529';
export const DEFAULT_SIDER_TEXT_COLOR = '#d9d9d9';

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

// 方法说明：isValidColor —— is Valid 颜色
function isValidColor(value) {
  return typeof value === 'string' && /^#[0-9a-fA-F]{3,8}$/.test(value);
}

// 方法说明：loadPrefs —— 加载 Prefs
function loadPrefs() {
  try {
    const raw = localStorage.getItem(THEME_STORAGE_KEY);
    const parsed = raw ? JSON.parse(raw) : {};
    return parsed && typeof parsed === 'object' ? parsed : {};
  } catch {
    return {};
  }
}

const initial = loadPrefs();
const initialMode = initial.mode === 'dark' ? 'dark' : 'light';
const initialColor = themePresets.some((item) => item.value === initial.color)
  ? initial.color
  : themePresets[0].value;
const initialSiderColor = isValidColor(initial.siderColor) ? initial.siderColor : DEFAULT_SIDER_COLOR;
const initialSiderTextColor = isValidColor(initial.siderTextColor)
  ? initial.siderTextColor
  : DEFAULT_SIDER_TEXT_COLOR;

// 初始化组件/模块：useThemeStore —— 使用 Theme Store
export const useThemeStore = defineStore('theme', {
  state: () => ({
    mode: initialMode,
    primaryColor: initialColor,
    siderColor: initialSiderColor,
    siderTextColor: initialSiderTextColor,
    compact: initial.compact === true,
  }),
  getters: {
    isDark: (state) => state.mode === 'dark',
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
    apply() {
      document.documentElement.dataset.theme = this.mode;
      document.documentElement.style.setProperty('--lx-primary', this.primaryColor);
      document.documentElement.style.setProperty('--lx-sider-bg', this.siderColor);
      document.documentElement.style.setProperty('--lx-sider-text', this.siderTextColor);
      document.documentElement.style.colorScheme = this.mode;
      this.persist();
    },
    setMode(mode) {
      this.mode = mode === 'dark' ? 'dark' : 'light';
      this.apply();
    },
    toggleMode() {
      this.setMode(this.mode === 'dark' ? 'light' : 'dark');
    },
    setPrimaryColor(color) {
      if (!isValidColor(color)) {
        return;
      }
      this.primaryColor = color;
      this.apply();
    },
    setSiderColor(color) {
      if (!isValidColor(color)) {
        return;
      }
      this.siderColor = color;
      this.apply();
    },
    setSiderTextColor(color) {
      if (!isValidColor(color)) {
        return;
      }
      this.siderTextColor = color;
      this.apply();
    },
    setCompact(value) {
      this.compact = !!value;
      this.apply();
    },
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
