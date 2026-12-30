/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/icons.js
 * 模块职责：Ant Design Vue 图标动态解析工具，供侧边栏菜单根据后端下发的图标名称渲染对应图标组件。
 */
import * as Icons from '@ant-design/icons-vue';

// 兜底图标：当菜单未配置图标或配置了不存在的图标名时使用应用商店图标，避免渲染空白。
const FallbackIcon = Icons.AppstoreOutlined;

/**
 * 根据图标名称字符串解析出对应的 Ant Design 图标组件。
 * 特殊处理：名称为空或在全量图标集合中不存在时返回 FallbackIcon，保证模板 <component :is> 始终可渲染。
 * @param {string} name Ant Design 图标组件名称（如 'UserOutlined'）
 * @returns {object} 匹配的图标组件；找不到时返回默认图标组件
 */
export function resolveIcon(name) {
  if (!name) {
    return FallbackIcon;
  }
  return Icons[name] || FallbackIcon;
}
