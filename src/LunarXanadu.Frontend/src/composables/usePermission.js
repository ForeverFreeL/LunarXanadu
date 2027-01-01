/**
 * 权限判断组合式工具（src/LunarXanadu.Frontend/src/composables/usePermission.js）
 * 业务职责：为 AuthButton、TableActions 等通用组件提供统一的权限码校验能力，
 * 兼容单个权限码、权限码数组、“任一满足/全部满足”两种匹配模式。
 * 说明：底层复用 useUserStore().hasPermission，超级管理员与空权限码的放行规则保持与页面原有 can() 完全一致。
 */
import { useUserStore } from '../stores/user';

/**
 * 返回当前用户权限校验方法。
 * @returns {{ userStore: ReturnType<typeof useUserStore>, hasPermission: (permission?: string|string[], match?: 'any'|'all') => boolean }}
 */
export function usePermission() {
  const userStore = useUserStore();

  /**
   * 判断当前用户是否满足权限要求。
   * 未传入权限码或传入空数组时视为不需要权限直接放行；传入数组时按 match 决定是任一命中还是全部命中。
   * @param {string|string[]|undefined} permission 单个权限码或权限码数组
   * @param {'any'|'all'} match 数组匹配模式：any=任一满足，all=全部满足
   * @returns {boolean} 是否具备权限
   */
  function hasPermission(permission, match = 'any') {
    if (!permission) return true;
    const codes = (Array.isArray(permission) ? permission : [permission]).filter(Boolean);
    if (codes.length === 0) return true;
    if (match === 'all') {
      return codes.every((code) => userStore.hasPermission(code));
    }
    return codes.some((code) => userStore.hasPermission(code));
  }

  return { userStore, hasPermission };
}
