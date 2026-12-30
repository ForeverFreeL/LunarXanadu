/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/locale.js
 * 模块职责：国际化语言状态仓库（Pinia），管理当前界面语言（zh-CN/en-US）与文案翻译。
 * 主要功能：
 * - 从 localStorage 恢复语言设置，仅接受 messages 中存在的语言包，否则回退默认 zh-CN；
 * - 向 Ant Design Vue 提供对应语言包，并同步 <html lang> 与 dayjs 语言环境；
 * - t(key, fallback, params) 按点号路径解析文案，支持当前语言 -> 默认语言 -> 调用方兜底 -> key 的回退链，
 *   并替换 {name} 形式的插值参数；
 * - setLocale 切换语言并持久化到 localStorage。
 */
import { defineStore } from 'pinia';
import dayjs from 'dayjs';
import 'dayjs/locale/zh-cn';
import 'dayjs/locale/en';
import zhCN from 'ant-design-vue/es/locale/zh_CN';
import enUS from 'ant-design-vue/es/locale/en_US';
import { DEFAULT_LOCALE, LOCALE_STORAGE_KEY, messages } from '../i18n/messages';

/**
 * 读取初始语言：localStorage 中保存的语言需存在于 i18n messages 语言包中，否则使用 DEFAULT_LOCALE（zh-CN）。
 * @returns {string} 语言编码
 */
function loadLocale() {
  const stored = localStorage.getItem(LOCALE_STORAGE_KEY);
  return stored && messages[stored] ? stored : DEFAULT_LOCALE;
}

/**
 * 在嵌套语言包对象中按点号路径（如 'layout.messageCenter'）查找文案字符串。
 * 任一层级缺失或最终值非字符串时返回 undefined，交由调用方回退。
 * @param {object} bundle 语言包对象
 * @param {string} key 点号分隔的文案键
 * @returns {string|undefined} 找到的文案
 */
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

/**
 * 将文案中的 {name} 占位符替换为 params 中对应字段值。
 * 未提供 params 或非对象时原样返回；参数值为 null/undefined 时替换为空字符串。
 * @param {string} text 原始文案模板
 * @param {object} [params] 插值参数
 * @returns {string} 替换后的文案
 */
function formatText(text, params) {
  if (!params || typeof params !== 'object') {
    return text;
  }
  return text.replace(/\{(\w+)\}/g, (_, name) =>
    params[name] === undefined || params[name] === null ? '' : String(params[name]),
  );
}

export const useLocaleStore = defineStore('locale', {
  state: () => ({
    // 当前界面语言编码（'zh-CN' 或 'en-US'），决定文案包、Ant Design 语言包与 dayjs 语言。
    locale: loadLocale(),
  }),
  getters: {
    // 当前语言对应的 Ant Design Vue 组件语言包，供根组件 a-config-provider 使用。
    antdLocale: (state) => (state.locale === 'en-US' ? enUS : zhCN),
    // 是否为英文环境，供页头语言标签与少量需要分支判断的文案使用。
    isEnglish: (state) => state.locale === 'en-US',
  },
  actions: {
    /**
     * 将当前语言同步到 DOM 与 dayjs：设置 <html lang> 属性，并切换 dayjs 的 zh-cn/en 语言包。
     */
    apply() {
      document.documentElement.lang = this.locale;
      dayjs.locale(this.locale === 'en-US' ? 'en' : 'zh-cn');
    },
    /**
     * 切换界面语言：仅接受语言包中存在的语言编码；更新状态后写入 localStorage（写入失败静默忽略）并应用。
     * @param {string} locale 目标语言编码
     */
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
    /**
     * 翻译指定文案键。
     * 回退顺序：当前语言 -> 默认语言（zh-CN）-> fallback（非空字符串）-> key 本身；
     * 最后用 params 替换文稿中的 {占位符}。
     * @param {string} key 点号分隔的文案键
     * @param {string} [fallback=''] 当前与默认语言都缺失时的兜底文案
     * @param {object|null} [params=null] 插值参数
     * @returns {string} 翻译结果
     */
    t(key, fallback = '', params = null) {
      const text =
        resolveMessage(messages[this.locale], key) ??
        resolveMessage(messages[DEFAULT_LOCALE], key) ??
        (typeof fallback === 'string' && fallback ? fallback : key);
      return formatText(text, params);
    },
  },
});
