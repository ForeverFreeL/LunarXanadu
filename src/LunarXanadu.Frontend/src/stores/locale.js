/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/locale.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import { defineStore } from 'pinia';
import dayjs from 'dayjs';
import 'dayjs/locale/zh-cn';
import 'dayjs/locale/en';
import zhCN from 'ant-design-vue/es/locale/zh_CN';
import enUS from 'ant-design-vue/es/locale/en_US';
import { DEFAULT_LOCALE, LOCALE_STORAGE_KEY, messages } from '../i18n/messages';

// 方法说明：loadLocale —— 加载 Locale
function loadLocale() {
  const stored = localStorage.getItem(LOCALE_STORAGE_KEY);
  return stored && messages[stored] ? stored : DEFAULT_LOCALE;
}

// 方法说明：resolveMessage —— 解析消息
function resolveMessage(bundle, key) {
  if (!bundle || !key) {
    return undefined;
  }
  const parts = String(key).split('.');
  let current = bundle;
  for (const part of parts) {
    if (current === null || current === undefined || typeof current !== 'object') {
      return undefined;
    }
    current = current[part];
  }
  return typeof current === 'string' ? current : undefined;
}

// 方法说明：formatText —— 格式化 Text
function formatText(text, params) {
  if (!params || typeof params !== 'object') {
    return text;
  }
  return text.replace(/\{(\w+)\}/g, (_, name) =>
    params[name] === undefined || params[name] === null ? '' : String(params[name]),
  );
}

// 初始化组件/模块：useLocaleStore —— 使用 Locale Store
export const useLocaleStore = defineStore('locale', {
  state: () => ({
    locale: loadLocale(),
  }),
  getters: {
    antdLocale: (state) => (state.locale === 'en-US' ? enUS : zhCN),
    isEnglish: (state) => state.locale === 'en-US',
  },
  actions: {
    apply() {
      document.documentElement.lang = this.locale;
      dayjs.locale(this.locale === 'en-US' ? 'en' : 'zh-cn');
    },
    setLocale(locale) {
      if (!messages[locale]) {
        return;
      }
      this.locale = locale;
      try {
        localStorage.setItem(LOCALE_STORAGE_KEY, locale);
      } catch {
        // 忽略隐私模式下的 localStorage 写入异常。
      }
      this.apply();
    },
    t(key, fallback = '', params = null) {
      const text =
        resolveMessage(messages[this.locale], key) ??
        resolveMessage(messages[DEFAULT_LOCALE], key) ??
        (typeof fallback === 'string' && fallback ? fallback : key);
      return formatText(text, params);
    },
  },
});
