/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/icons.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import * as Icons from '@ant-design/icons-vue';

const FallbackIcon = Icons.AppstoreOutlined;

// 方法说明：resolveIcon —— 解析 Icon
export function resolveIcon(name) {
  if (!name) {
    return FallbackIcon;
  }
  return Icons[name] || FallbackIcon;
}
