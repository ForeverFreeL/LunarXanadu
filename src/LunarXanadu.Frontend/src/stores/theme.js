import { defineStore } from 'pinia';
import { theme } from 'ant-design-vue';

export const THEME_STORAGE_KEY = 'lunarxanadu_theme_prefs';

export const themePresets = [
  { name: '拂晓蓝', value: '#1677ff' },
  { name: '极光绿', value: '#52c41a' },
  { name: '酱紫', value: '#722ed1' },
  { name: '日暮橙', value: '#fa8c16' },
  { name: '薄暮红', value: '#f5222d' },
];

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

export const useThemeStore = defineStore('theme', {
  state: () => ({
    mode: initialMode,
    primaryColor: initialColor,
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
      if (typeof color !== 'string' || !/^#[0-9a-fA-F]{3,8}$/.test(color)) {
        return;
      }
      this.primaryColor = color;
      this.apply();
    },
    setCompact(value) {
      this.compact = !!value;
      this.apply();
    },
    reset() {
      this.mode = 'light';
      this.primaryColor = themePresets[0].value;
      this.compact = false;
      this.apply();
    },
  },
});
