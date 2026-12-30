/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/format.js
 * 模块职责：日期时间格式化工具，供各列表页与消息抽屉统一展示时间字段。
 */
import dayjs from 'dayjs';

/**
 * 将后端返回的日期时间值格式化为指定模式的字符串。
 * 特殊处理：值为空（null/undefined/空字符串/0）时统一返回占位符 '-'，避免展示 Invalid Date。
 * 依赖 main.js 中初始化的 dayjs 中文语言环境与本地时区。
 * @param {string|number|Date} value 待格式化的时间值
 * @param {string} [pattern='YYYY-MM-DD HH:mm:ss'] dayjs 格式模板
 * @returns {string} 格式化后的时间文本或 '-'
 */
export function formatTime(value, pattern = 'YYYY-MM-DD HH:mm:ss') {
  if (!value) {
    return '-';
  }
  return dayjs(value).format(pattern);
}
