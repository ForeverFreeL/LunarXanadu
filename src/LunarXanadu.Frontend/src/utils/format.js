/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/format.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import dayjs from 'dayjs';

// 方法说明：formatTime —— 格式化时间
export function formatTime(value, pattern = 'YYYY-MM-DD HH:mm:ss') {
  if (!value) {
    return '-';
  }
  return dayjs(value).format(pattern);
}
