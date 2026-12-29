import * as Icons from '@ant-design/icons-vue';

const FallbackIcon = Icons.AppstoreOutlined;

export function resolveIcon(name) {
  if (!name) {
    return FallbackIcon;
  }
  return Icons[name] || FallbackIcon;
}
