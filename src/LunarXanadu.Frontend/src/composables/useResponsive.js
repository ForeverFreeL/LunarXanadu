// ------------------------------------------------------------
// 文件说明：src/LunarXanadu.Frontend/src/composables/useResponsive.js
// 模块职责：提供基于 CSS 媒体查询的响应式断点检测组合式函数，供后台布局壳与通用组件按视口宽度切换手机端交互；
//           通过 window.matchMedia 监听视口变化并在组件卸载时移除监听，避免重复触发与内存泄漏。
// ------------------------------------------------------------
import { onMounted, onUnmounted, ref } from 'vue';

// 手机端断点：视口宽度小于等于 768px 视为手机布局，与全局移动端 CSS 媒体查询保持一致。
export const MOBILE_BREAKPOINT = 768;

/**
 * 订阅指定 CSS 媒体查询并返回响应式布尔值。
 * 初始化时同步读取当前视口，避免手机首次渲染出现桌面布局闪烁；组件挂载后绑定 change 监听实时更新。
 * @param {string} query CSS 媒体查询字符串，例如 (max-width: 768px)
 * @returns {import('vue').Ref<boolean>} 当前视口是否命中该媒体查询
 */
export function useMediaQuery(query) {
  // 首次渲染前直接读取 matchMedia，保证手机端首帧即按移动端断点渲染；非浏览器环境下安全降级为 false。
  const matches = ref(
    typeof window !== 'undefined' && typeof window.matchMedia === 'function'
      ? window.matchMedia(query).matches
      : false,
  );
  // 当前订阅的 MediaQueryList 引用，供组件卸载时解绑监听。
  let mediaQueryList = null;

  // 视口变化回调：兼容新版 addEventListener 与旧版 addListener 两种媒体查询监听接口。
  const update = (event) => {
    matches.value = event ? Boolean(event.matches) : Boolean(mediaQueryList?.matches);
  };

  onMounted(() => {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
      return;
    }
    mediaQueryList = window.matchMedia(query);
    matches.value = mediaQueryList.matches;
    if (typeof mediaQueryList.addEventListener === 'function') {
      mediaQueryList.addEventListener('change', update);
    } else if (typeof mediaQueryList.addListener === 'function') {
      // 兼容旧版 Safari 的媒体查询监听接口。
      mediaQueryList.addListener(update);
    }
  });

  onUnmounted(() => {
    if (!mediaQueryList) {
      return;
    }
    if (typeof mediaQueryList.removeEventListener === 'function') {
      mediaQueryList.removeEventListener('change', update);
    } else if (typeof mediaQueryList.removeListener === 'function') {
      mediaQueryList.removeListener(update);
    }
    mediaQueryList = null;
  });

  return matches;
}

/**
 * 是否处于手机视口（默认 ≤768px）。
 * 布局壳据此把侧边栏切换为抽屉菜单并精简顶栏，表格组件据此精简分页与工具栏。
 * @param {number} [breakpoint=768] 手机端最大宽度像素值
 * @returns {import('vue').Ref<boolean>} 是否手机视口
 */
export function useIsMobile(breakpoint = MOBILE_BREAKPOINT) {
  return useMediaQuery(`(max-width: ${breakpoint}px)`);
}
