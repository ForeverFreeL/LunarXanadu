/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/branding.js
 * 模块职责：租户品牌配置状态仓库（Pinia），保存当前租户唯一的 Logo、品牌名称、副标题与水印配置。
 * 主要功能：调用匿名公开品牌接口加载当前租户品牌，供登录页与后台布局渲染品牌元素；
 *           提供统一的状态更新方法与默认品牌兜底（LunarXanadu / 文字标记 L），接口失败时不阻断页面渲染。
 */
import { defineStore } from 'pinia';
import { getPublicBranding } from '../api/auth';

// 默认品牌配置：用于接口失败或首次加载前的占位展示，保证界面不空白。
const DEFAULT_BRANDING = {
  brandName: 'LunarXanadu',
  brandSubtitle: '',
  logoUrl: '',
  logoMark: 'L',
  watermarkEnabled: false,
  watermarkText: 'LunarXanadu',
};

export const useBrandingStore = defineStore('branding', {
  state: () => ({
    ...DEFAULT_BRANDING,
    // 是否已完成一次品牌加载，控制重复加载判断
    loaded: false,
    // 品牌请求进行中标记，避免登录页与布局重复并发请求
    loading: false,
  }),
  getters: {
    // 默认 Logo 文字标记：未配置 logoMark 时取品牌名称首字符大写，再兜底为 L
    displayMark: (state) => {
      const mark = String(state.logoMark || state.brandName || 'L').trim();
      return (mark.slice(0, 1) || 'L').toUpperCase();
    },
  },
  actions: {
    /**
     * 应用品牌配置数据：补齐默认字段、更新浏览器标题，并把 loaded 置为 true。
     * @param {object|null} data 后端返回的 BrandingDto
     */
    apply(data) {
      const merged = { ...DEFAULT_BRANDING, ...(data || {}) };
      this.brandName = String(merged.brandName || DEFAULT_BRANDING.brandName);
      this.brandSubtitle = String(merged.brandSubtitle || '');
      this.logoUrl = String(merged.logoUrl || '');
      this.logoMark = String(merged.logoMark || DEFAULT_BRANDING.logoMark);
      this.watermarkEnabled = !!merged.watermarkEnabled;
      this.watermarkText = String(merged.watermarkText || '');
      this.loaded = true;
      if (typeof document !== 'undefined') {
        document.title = this.brandName;
      }
    },
    /**
     * 加载当前租户品牌配置：默认已加载过则跳过，force=true 用于登录/切换租户/保存后强制刷新。
     * 接口异常时仅在尚未加载时回退默认品牌，避免覆盖已有品牌。
     * @param {boolean} [force] 是否强制重新请求
     */
    async load(force = false) {
      if (this.loading || (this.loaded && !force)) {
        return;
      }

      this.loading = true;
      try {
        const data = await getPublicBranding();
        this.apply(data);
      } catch {
        if (!this.loaded) {
          this.apply(null);
        }
      } finally {
        this.loading = false;
      }
    },
    /**
     * 重置品牌状态为未加载默认值：退出登录或切换账号时调用，下一次进入页面会重新拉取当前租户品牌。
     */
    reset() {
      Object.assign(this, DEFAULT_BRANDING, { loaded: false, loading: false });
    },
  },
});
