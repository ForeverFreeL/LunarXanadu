/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/structuredJson.js
 * 模块职责：结构化表单与 JSON 互转的公共工具函数，服务于键值对编辑器、步骤编排编辑器、
 * 模板占位符自动识别与审批变量展示等场景。
 * 设计目标：普通用户只操作表单控件（键值行、类型下拉、步骤卡片），由本工具统一完成
 * 类型转换、占位符提取、键名校验与对象组装，页面和组件内部再序列化为后端接口所需的 JSON。
 */

// 数值文本判定正则：允许整数、小数与负数，用于条件值自动还原为数字类型以及数字校验。
const NUMERIC_TEXT_PATTERN = /^-?\d+(\.\d+)?$/;

/**
 * 判断文本是否可解析为有限数字（数值文本）。
 * @param {*} value 待判断的值
 * @returns {boolean} 是否可解析为有效数字
 */
export function isNumericText(value) {
  if (typeof value === 'number') return Number.isFinite(value);
  if (typeof value !== 'string') return false;
  const text = value.trim();
  return NUMERIC_TEXT_PATTERN.test(text) && Number.isFinite(Number(text));
}

/**
 * 安全解析 JSON 对象文本：仅接受普通对象（非数组、非 null），解析失败或类型不符返回 null。
 * 用于历史数据回显与旧版文本兼容，避免页面出现未捕获异常。
 * @param {string} text JSON 文本
 * @returns {object|null} 解析出的普通对象或 null
 */
export function safeParseObject(text) {
  if (typeof text !== 'string' || !text.trim()) return null;
  try {
    const parsed = JSON.parse(text);
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : null;
  } catch {
    return null;
  }
}

/**
 * 提取文本中的 {{变量名}} 占位符并去重，保留首次出现顺序。
 * 邮件主题/正文与打印 HTML 模板共用该函数，占位符名称允许字母、数字、下划线、点与中横线。
 * @param {string} text 模板文本
 * @returns {string[]} 去重后的占位符名称数组
 */
export function extractPlaceholders(text) {
  if (typeof text !== 'string' || !text) return [];
  const names = [];
  const seen = new Set();
  const regex = /\{\{\s*([^{}\s]+)\s*\}\}/g;
  let match;
  while ((match = regex.exec(text))) {
    const name = match[1];
    if (!seen.has(name)) {
      seen.add(name);
      names.push(name);
    }
  }
  return names;
}

/**
 * 根据模板文本中的占位符生成变量对象：每个占位符对应一个键，优先使用预填默认值，其余为空字符串。
 * @param {string} text 模板文本（主题、正文或 HTML 内容）
 * @param {Record<string, string>} [defaults] 键名到默认值的映射
 * @returns {Record<string, string>} 变量对象
 */
export function buildVariablesFromPlaceholders(text, defaults = {}) {
  const result = {};
  for (const name of extractPlaceholders(text)) {
    result[name] = Object.prototype.hasOwnProperty.call(defaults, name) ? defaults[name] : '';
  }
  return result;
}

/**
 * 把任意值转为可读文本，用于只读展示已有数据：数组用顿号连接，对象序列化为紧凑 JSON，空值显示空串。
 * @param {*} value 待展示的值
 * @returns {string} 可读文本
 */
export function formatReadableValue(value) {
  if (value === null || value === undefined) return '';
  if (Array.isArray(value)) return value.map((item) => formatReadableValue(item)).join('、');
  if (typeof value === 'object') return JSON.stringify(value);
  return String(value);
}

/**
 * 把普通对象转换为键值对编辑器的行数组。
 * 带类型模式会推断数字、布尔与多值（数组）类型；普通模式统一按文本展示，嵌套对象转为紧凑 JSON 文本。
 * 当类型提示表提供字段类型且原值为空时（如审批流程条件变量预生成空行），按提示类型展示该行，
 * 便于用户直接填写数值/布尔变量而无需手动切换类型。
 * @param {object} obj 原始对象
 * @param {boolean} typed 是否启用类型选择
 * @param {Record<string, string>} [typeHints] 键名到默认行类型的提示映射（string/number/boolean/list）
 * @returns {Array<{key: string, type: string, value: string}>} 行数据数组（不含 uid）
 */
export function rowsFromObject(obj, typed = false, typeHints = null) {
  if (!obj || typeof obj !== 'object' || Array.isArray(obj)) return [];
  return Object.entries(obj).map(([key, raw]) => {
    if (!typed) {
      return { key, type: 'string', value: formatReadableValue(raw) };
    }
    if (Array.isArray(raw)) {
      return { key, type: 'list', value: raw.map((item) => formatReadableValue(item)).join(',') };
    }
    if (typeof raw === 'number') {
      return { key, type: 'number', value: String(raw) };
    }
    if (typeof raw === 'boolean') {
      return { key, type: 'boolean', value: raw ? 'true' : 'false' };
    }
    const text = formatReadableValue(raw);
    const hint = typeHints && typeof typeHints === 'object' ? typeHints[key] : undefined;
    if (!text && hint && ['string', 'number', 'boolean', 'list'].includes(hint)) {
      return { key, type: hint, value: '' };
    }
    return { key, type: 'string', value: text };
  });
}

/**
 * 规范化键名匹配规则：支持传入正则对象或正则文本，非法正则忽略。
 * @param {RegExp|string|null} pattern 正则配置
 * @returns {RegExp|null} 可用正则或 null
 */
function normalizePattern(pattern) {
  if (!pattern) return null;
  if (pattern instanceof RegExp) return pattern;
  try {
    return new RegExp(pattern);
  } catch {
    return null;
  }
}

/**
 * 把键值对编辑器的行数组组装为普通对象，并返回首个校验错误。
 * 空行（键名为空且无内容）会被忽略；键名为空但有值、键名重复、键名格式不符、数字类型非法均会产生错误文本。
 * @param {Array<{key: string, type?: string, value: *}>} rows 行数组
 * @param {object} [options] 校验与转换选项
 * @param {boolean} [options.typed] 是否按行类型转换值（文本/数字/布尔/多值）
 * @param {RegExp|string|null} [options.keyPattern] 键名格式正则
 * @param {string} [options.keyRuleMessage] 键名格式不符时的提示文本
 * @param {boolean} [options.allowPlaceholder] 数字类型是否允许 {{占位符}} 文本（自定义处理器模板场景）
 * @param {boolean} [options.ignoreCaseKeys] 重复键是否忽略大小写（HTTP 请求头、SQL 参数等场景）
 * @returns {{value: object, error: string|null}} 组装结果与首个错误
 */
export function buildObjectFromRows(rows, options = {}) {
  const { typed = false, keyPattern = null, keyRuleMessage = '', allowPlaceholder = false, ignoreCaseKeys = false } = options;
  const regex = normalizePattern(keyPattern);
  const result = {};
  const seen = new Set();
  const list = Array.isArray(rows) ? rows : [];
  for (let index = 0; index < list.length; index += 1) {
    const row = list[index] || {};
    const key = String(row.key ?? '').trim();
    const rawValue = row.value;
    const valueText = rawValue === null || rawValue === undefined ? '' : String(rawValue);
    // 键名为空且未填值的行视为尚未填写的空行，直接跳过，避免新增空行就报错。
    if (!key && !valueText.trim() && !typed) continue;
    if (!key) {
      if (!valueText.trim() && (row.type === undefined || row.type === 'string')) continue;
      return { value: result, error: `第 ${index + 1} 项缺少名称` };
    }
    if (regex && !regex.test(key)) {
      return { value: result, error: keyRuleMessage || `第 ${index + 1} 项的名称格式不正确` };
    }
    const dedupeKey = ignoreCaseKeys ? key.toLowerCase() : key;
    if (seen.has(dedupeKey)) {
      return { value: result, error: `名称重复：${key}` };
    }
    seen.add(dedupeKey);
    const type = typed ? row.type || 'string' : 'string';
    if (type === 'number') {
      const trimmed = valueText.trim();
      if (!trimmed) {
        return { value: result, error: `第 ${index + 1} 项「${key}」的值不能为空` };
      }
      if (allowPlaceholder && trimmed.includes('{{')) {
        result[key] = trimmed;
        continue;
      }
      if (!isNumericText(trimmed)) {
        return { value: result, error: `「${key}」的值必须是数字` };
      }
      result[key] = Number(trimmed);
      continue;
    }
    if (type === 'boolean') {
      const normalized = valueText.trim().toLowerCase();
      if (!['true', 'false', '1', '0'].includes(normalized)) {
        return { value: result, error: `「${key}」的值必须是布尔值（是/否）` };
      }
      result[key] = normalized === 'true' || normalized === '1';
      continue;
    }
    if (type === 'list') {
      result[key] = valueText
        .split(/[,，\n]/)
        .map((item) => item.trim())
        .filter((item) => item.length > 0);
      continue;
    }
    result[key] = valueText;
  }
  return { value: result, error: null };
}
