import { defineStore } from 'pinia';
import { theme } from 'ant-design-vue';

export const THEME_STORAGE_KEY = 'lunarxanadu_theme_prefs';
export const DEFAULT_SIDER_COLOR = '#001529';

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

function isValidColor(value) {
  return typeof value === 'string' && /^#[0-9a-fA-F]{3,8}$/.test(value);
}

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

export const useThemeStore = defineStore('theme', {
  state: () => ({
    mode: initialMode,
    primaryColor: initialColor,
    siderColor: initialSiderColor,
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
    setCompact(value) {
      this.compact = !!value;
      this.apply();
    },
    reset() {
      this.mode = 'light';
      this.primaryColor = themePresets[0].value;
      this.siderColor = DEFAULT_SIDER_COLOR;
      this.compact = false;
      this.apply();
    },
  },
});
