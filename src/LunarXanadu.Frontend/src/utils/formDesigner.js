/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/formDesigner.js
 * 模块职责：在线表单 FormCreate 设计器配置与后端字段 Schema 的双向转换工具。
 * 核心能力：
 * 1. 将后端旧版简单 Schema（schemaJson）转换为 FormCreate 规则数组，兼容历史表单回显；
 * 2. 将 FormCreate 设计器规则递归转换为后端可校验的字段 Schema（兼容布局容器、子表单、表格表单等组件）；
 * 3. 提供设计器配置解析、导出与填写表单选项构造，供在线表单管理页与填报弹窗复用。
 */

// 后端字段标识格式：字母开头，仅字母/数字/下划线，长度 2-32
const FIELD_KEY_PATTERN = /^[a-zA-Z][a-zA-Z0-9_]{1,31}$/;

/**
 * 安全解析 JSON 文本，失败或空值返回兜底值。
 * @param {string|object|null|undefined} value JSON 文本或已有对象
 * @param {*} fallback 解析失败时的兜底值
 */
export function parseJsonSafe(value, fallback) {
  if (value === null || value === undefined) return fallback;
  if (typeof value === 'object') return value;
  const text = String(value).trim();
  if (!text || text === '{}' || text === '[]') return fallback;
  try {
    return JSON.parse(text);
  } catch {
    return fallback;
  }
}

/**
 * 将历史简单字段 Schema 数组转换为 FormCreate 设计器配置，使老表单可在新设计器中继续编辑。
 * @param {string} schemaJson 后端保存的简单字段定义 JSON
 * @returns {{rule: Array, option: Object}} 设计器规则与表单配置
 */
export function legacySchemaToDesigner(schemaJson) {
  const fields = parseJsonSafe(schemaJson, []);
  const list = Array.isArray(fields) ? fields : [];
  const rule = list
    .filter((item) => item && typeof item === 'object' && item.key)
    .map((item) => convertLegacyField(item));
  return { rule, option: {} };
}

/**
 * 单个历史字段转换为 FormCreate 规则对象。
 * @param {object} item 历史字段定义（key/label/type/required/options）
 * @returns {object} FormCreate 规则
 */
function convertLegacyField(item) {
  const key = String(item.key);
  const title = String(item.label || key);
  const required = !!item.required;
  const options = Array.isArray(item.options)
    ? item.options.map((val) => ({ label: String(val), value: String(val) }))
    : [];
  const base = { field: key, title, $required: required };
  const type = String(item.type || 'text');
  if (type === 'textarea') return { ...base, type: 'input', props: { type: 'textarea' } };
  if (type === 'number') return { ...base, type: 'inputNumber', props: {} };
  if (type === 'select') return { ...base, type: 'select', options, props: { allowClear: true } };
  if (type === 'date') return { ...base, type: 'datePicker', props: { valueFormat: 'YYYY-MM-DD', format: 'YYYY-MM-DD' } };
  if (type === 'switch') return { ...base, type: 'switch', props: { checkedValue: true, unCheckedValue: false } };
  if (type === 'multiselect' || type === 'checkbox') return { ...base, type: 'checkbox', options, props: {} };
  if (type === 'datetime') return { ...base, type: 'datePicker', props: { showTime: true } };
  if (type === 'daterange') return { ...base, type: 'datePicker', props: { range: true } };
  if (type === 'time') return { ...base, type: 'timePicker', props: {} };
  if (type === 'signature') return { ...base, type: 'signaturePad', props: {} };
  return { ...base, type: 'input', props: {} };
}

/**
 * 解析表单记录的设计器配置：优先使用 designerJson；旧表单回退按 schemaJson 转换。
 * @param {object} record 表单定义记录（含 designerJson、schemaJson）
 * @returns {{rule: Array, option: Object}} 设计器规则与表单配置
 */
export function resolveDesignerConfig(record) {
  if (record?.designerJson) {
    const parsed = parseJsonSafe(record.designerJson, null);
    if (parsed && Array.isArray(parsed.rule)) {
      return { rule: parsed.rule, option: parsed.option && typeof parsed.option === 'object' ? parsed.option : {} };
    }
  }
  return legacySchemaToDesigner(record?.schemaJson || '[]');
}

/**
 * 从设计器规则中提取选项文本列表：支持字符串数组与 {label, value} 对象数组，
 * 递归展开级联/树形 children，值为空时回退 label。
 */
function extractOptions(rule) {
  const source = Array.isArray(rule.options) && rule.options.length
    ? rule.options
    : Array.isArray(rule.props?.treeData)
      ? rule.props.treeData
      : [];
  const result = [];
  const seen = new Set();
  const visit = (items) => {
    if (!Array.isArray(items)) return;
    for (const item of items) {
      if (!item || typeof item !== 'object') continue;
      const raw = item.value ?? item.id ?? item.key ?? item.label ?? item.title;
      if (raw !== undefined && raw !== null) {
        const text = String(raw);
        if (!seen.has(text)) {
          seen.add(text);
          result.push(text);
        }
      }
      if (Array.isArray(item.children)) visit(item.children);
    }
  };
  visit(source);
  return result;
}

/**
 * 将单个 FormCreate 规则映射为后端字段 Schema 类型；返回 null 表示布局/展示组件不产出字段。
 * 布局容器（栅格/标签页/卡片/折叠面板等）不产出字段，由调用方继续遍历 children；
 * 子表单/分组/表格表单整体映射为 upload 类型，后端按任意 JSON 结构保存提交数据。
 */
function mapRuleType(rule) {
  const type = String(rule.type || '').trim();
  switch (type) {
    case 'input': {
      const propType = String(rule.props?.type || 'text').toLowerCase();
      if (propType === 'textarea') return 'textarea';
      return 'text';
    }
    case 'password':
      return 'text';
    case 'inputNumber':
    case 'rate':
    case 'slider':
      return 'number';
    case 'radio':
      return 'select';
    case 'select':
      return ['multiple', 'tags', 'combobox'].includes(rule.props?.mode) ? 'multiselect' : 'select';
    case 'checkbox':
      return 'checkbox';
    case 'switch':
      return 'switch';
    case 'datePicker':
      if (rule.props?.range === true) return 'daterange';
      return rule.props?.showTime ? 'datetime' : 'date';
    case 'dateRange':
      return 'daterange';
    case 'timePicker':
      return rule.props?.isRange || rule.props?.range ? 'timerange' : 'time';
    case 'timeRange':
      return 'timerange';
    case 'colorPicker':
      return 'color';
    case 'cascader':
      return 'cascader';
    case 'upload':
      return 'upload';
    case 'aTransfer':
    case 'transfer':
      return 'transfer';
    case 'tree':
    case 'aTreeSelect':
    case 'treeSelect':
      return 'tree';
    case 'fcEditor':
      return 'richtext';
    case 'signaturePad':
      return 'signature';
    case 'subForm':
    case 'group':
    case 'tableForm':
      return 'upload';
    default:
      return null;
  }
}

/**
 * 将 FormCreate 设计器规则递归转换为后端字段 Schema 数组：
 * - 仅收集有 field 且类型可映射的输入组件；布局容器继续递归 children；
 * - 字段重复时保留首次出现的定义；字段标识不合法时跳过（由页面保存前校验兜底）；
 * - 选项类组件提取 options，必填取 $required（字符串或布尔均视为必填）。
 * @param {Array} rules FormCreate 规则数组
 * @returns {Array<{key:string,label:string,type:string,required:boolean,options:string[]}>} 字段定义数组
 */
export function buildSchemaFieldsFromRules(rules) {
  const fields = [];
  const seenKeys = new Set();
  const visit = (list) => {
    if (!Array.isArray(list)) return;
    for (const rule of list) {
      if (!rule || typeof rule !== 'object') continue;
      const backendType = mapRuleType(rule);
      const fieldKey = rule.field === undefined || rule.field === null ? '' : String(rule.field).trim();
      if (backendType && fieldKey && FIELD_KEY_PATTERN.test(fieldKey)) {
        const lower = fieldKey.toLowerCase();
        if (!seenKeys.has(lower)) {
          seenKeys.add(lower);
          const title = String(rule.title || fieldKey).trim() || fieldKey;
          fields.push({
            key: fieldKey,
            label: title.slice(0, 64),
            type: backendType,
            required: rule.$required === true || typeof rule.$required === 'string',
            options: ['select', 'multiselect', 'checkbox', 'transfer', 'tree'].includes(backendType)
              ? extractOptions(rule)
              : [],
          });
        }
        // 子表单/表格表单等复合组件已整体映射为一个字段，内部子字段不重复生成顶层字段
        if (['subForm', 'group', 'tableForm'].includes(String(rule.type || ''))) continue;
      }
      // 布局容器与未映射类型继续遍历子节点，保证栅格/卡片/标签页内的输入组件不会丢失
      if (Array.isArray(rule.children)) visit(rule.children);
      if (Array.isArray(rule.props?.columns)) {
        for (const column of rule.props.columns) {
          if (Array.isArray(column?.rule)) visit(column.rule);
        }
      }
    }
  };
  visit(rules);
  return fields;
}

/**
 * 构造填写弹窗使用的 FormCreate 配置：保留设计器表单布局与样式配置，关闭内置提交/重置按钮，
 * 避免与弹窗底部统一按钮重复；表单提交与校验由页面调用 API 完成。
 * @param {object} baseOption 设计器保存的表单配置
 * @returns {object} 填写用表单配置
 */
export function buildFillOption(baseOption) {
  const option = { ...(baseOption || {}) };
  option.submitBtn = { show: false };
  option.resetBtn = { show: false };
  return option;
}

/**
 * 校验设计器规则中是否存在非法字段标识，返回错误提示文本；全部合法返回空字符串。
 * @param {Array} rules FormCreate 规则数组
 * @returns {string} 校验错误信息
 */
export function validateDesignerRules(rules) {
  if (!Array.isArray(rules) || rules.length === 0) return '请先从左侧组件库拖入或点击添加表单组件';
  const seen = new Set();
  let error = '';
  const visit = (list) => {
    if (error || !Array.isArray(list)) return;
    for (const rule of list) {
      if (error) return;
      if (!rule || typeof rule !== 'object') continue;
      const backendType = mapRuleType(rule);
      const rawField = rule.field === undefined || rule.field === null ? '' : String(rule.field).trim();
      if (backendType) {
        if (!rawField) {
          error = `组件「${rule.title || rule.type}」缺少字段标识`;
          return;
        }
        if (!FIELD_KEY_PATTERN.test(rawField)) {
          error = `字段标识「${rawField}」格式不正确，需以字母开头且仅包含字母、数字、下划线，长度 2-32`;
          return;
        }
        const lower = rawField.toLowerCase();
        if (seen.has(lower)) {
          error = `字段标识「${rawField}」重复，请为每个输入组件设置唯一标识`;
          return;
        }
        seen.add(lower);
        if (['select', 'radio'].includes(String(rule.type))) {
          if (!extractOptions(rule).length) {
            error = `选择组件「${rule.title || rawField}」至少需要配置一个选项`;
            return;
          }
        }
        if (['subForm', 'group', 'tableForm'].includes(String(rule.type))) continue;
      }
      if (Array.isArray(rule.children)) visit(rule.children);
      if (Array.isArray(rule.props?.columns)) {
        for (const column of rule.props.columns) {
          if (Array.isArray(column?.rule)) visit(column.rule);
        }
      }
    }
  };
  visit(rules);
  if (error) return error;
  if (seen.size === 0) return '请至少添加一个可填写的输入组件';
  return '';
}
