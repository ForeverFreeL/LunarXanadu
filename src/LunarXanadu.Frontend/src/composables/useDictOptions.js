/**
 * 文件说明：src/LunarXanadu.Frontend/src/composables/useDictOptions.js
 * 模块职责：公共下拉选项字典加载与缓存工具。页面通过字典编码加载系统字典中的启用字典项，
 *           把字典的字符串值按页面需要转换为数字或布尔值，并返回可直接绑定到 Ant Design Vue 下拉框的响应式选项数组。
 * 数据流：首次调用 useDictOptions 时先使用页面传入的兜底选项保证界面立即可用，同时按字典编码请求
 *         GET /api/system/dicts/data（仅启用项）；请求成功且返回有效项时原地替换响应式数组内容，
 *         触发页面下拉框自动刷新；同一字典编码的并发请求共享 Promise 并按编码缓存结果。
 * 刷新机制：字典管理页修改字典数据后调用 invalidateDictOptions 清除对应缓存并通知当前页面订阅者重新加载，
 *           确保公共下拉内容与字典维护页面保持一致；接口失败时保留兜底选项不影响页面使用。
 */
import { reactive } from 'vue';
import { getDictDataList } from '../api/system';

// 字典编码到原始字典项数组的缓存：同一次前端会话内多个页面复用，避免重复请求同一公共字典。
const dictCache = new Map();
// 进行中的字典请求：同一字典编码并发加载时共享同一个 Promise，避免重复发请求。
const pendingRequests = new Map();
// 字典编码到订阅者集合的映射：每个调用 useDictOptions 的页面注册一个应用函数，缓存失效时统一重新加载并刷新。
const subscribers = new Map();

/**
 * 将字典接口返回的原始字符串值转换为页面下拉选项需要的值类型。
 * @param {string|number|boolean} rawValue 字典项原始值
 * @param {'number'|'boolean'|'string'} valueType 目标值类型，默认 number
 * @returns {number|boolean|string} 转换后的值
 */
function convertValue(rawValue, valueType) {
  if (valueType === 'number') {
    return Number(rawValue);
  }
  if (valueType === 'boolean') {
    return String(rawValue).trim().toLowerCase() === 'true' || String(rawValue).trim() === '1';
  }
  return rawValue;
}

/**
 * 把原始字典项列表转换为 Ant Design Vue 下拉框可直接使用的 { value, label } 选项数组。
 * 同时可选执行页面自定义过滤，只保留业务需要的字典项（例如菜单类型下拉只展示目录与菜单）。
 * @param {Array} rawList 字典接口返回的字典数据项列表
 * @param {'number'|'boolean'|'string'} valueType 值转换类型
 * @param {Function|undefined} filter 可选的选项过滤函数
 * @returns {Array<{value: number|boolean|string, label: string, cssClass?: string}>} 规范化后的选项数组
 */
function normalizeOptions(rawList, valueType, filter) {
  const options = (rawList || [])
    .map((item) => ({
      value: convertValue(item.value, valueType),
      label: item.label,
      ...(item.cssClass ? { cssClass: item.cssClass } : {}),
    }))
    .filter((item) => {
      // 数字类型若字典值不是合法数字则丢弃该项，避免下拉出现 NaN
      if (valueType === 'number' && Number.isNaN(item.value)) {
        return false;
      }
      return !filter || filter(item);
    });
  return options;
}

/**
 * 按字典编码获取原始字典项列表：优先命中缓存，其次复用进行中的请求，否则发起字典数据接口请求。
 * 仅请求启用状态的字典项（onlyEnabled=true），接口失败时抛出异常由调用方保留兜底选项。
 * @param {string} typeCode 字典类型编码
 * @returns {Promise<Array>} 字典项数组
 */
function fetchDictList(typeCode) {
  if (dictCache.has(typeCode)) {
    return Promise.resolve(dictCache.get(typeCode));
  }
  if (pendingRequests.has(typeCode)) {
    return pendingRequests.get(typeCode);
  }

  const request = getDictDataList({ typeCode, onlyEnabled: true })
    .then((list) => {
      const data = Array.isArray(list) ? list : [];
      dictCache.set(typeCode, data);
      return data;
    })
    .finally(() => {
      pendingRequests.delete(typeCode);
    });
  pendingRequests.set(typeCode, request);
  return request;
}

/**
 * 创建公共字典下拉选项：返回响应式选项数组，初始内容为页面传入的兜底选项，字典加载成功后原地更新。
 * 页面模板可直接绑定 :options="options"，脚本中也可继续使用数组的 map/filter 等方法。
 * @param {string} typeCode 字典类型编码，例如 enable_status
 * @param {Array} [fallbackOptions=[]] 兜底选项（接口失败或字典为空时使用）
 * @param {object} [options={}] 可选配置：valueType 值类型（number/boolean/string，默认 number），filter 选项过滤函数
 * @returns {Array} 响应式下拉选项数组
 */
export function useDictOptions(typeCode, fallbackOptions = [], options = {}) {
  const { valueType = 'number', filter } = options;
  // 以兜底选项初始化响应式数组，保证首屏与接口失败时下拉框仍有可选项
  const target = reactive((fallbackOptions || []).map((item) => ({ ...item })));

  // 应用字典项到响应式数组：仅在字典返回至少一个有效项时替换，接口返回空集时继续保留兜底选项
  const applyList = (rawList) => {
    const normalized = normalizeOptions(rawList, valueType, filter);
    if (normalized.length > 0) {
      target.splice(0, target.length, ...normalized);
    }
  };

  // 注册当前页面的应用函数，供字典缓存失效后重新推送最新选项
  let subscriberSet = subscribers.get(typeCode);
  if (!subscriberSet) {
    subscriberSet = new Set();
    subscribers.set(typeCode, subscriberSet);
  }
  subscriberSet.add(applyList);

  // 命中缓存时同步应用，否则异步加载并忽略失败（保留兜底选项，错误提示由字典页自身处理）
  if (dictCache.has(typeCode)) {
    applyList(dictCache.get(typeCode));
  } else {
    fetchDictList(typeCode)
      .then(applyList)
      .catch(() => {
        // 字典加载失败时保留兜底选项，不阻塞页面主流程。
      });
  }

  return target;
}

/**
 * 清除公共字典选项缓存并重新加载当前已订阅页面的选项：
 * 字典管理页新增、编辑、删除字典数据或切换状态后调用，保证其他页面的公共下拉内容及时更新。
 * @param {string} [typeCode] 可选字典编码；不传时清理当前已加载/已订阅的全部公共字典
 */
export function invalidateDictOptions(typeCode) {
  const codes = typeCode
    ? [typeCode]
    : [...new Set([...dictCache.keys(), ...subscribers.keys()])];

  codes.forEach((code) => {
    dictCache.delete(code);
    const subscriberSet = subscribers.get(code);
    if (!subscriberSet || subscriberSet.size === 0) {
      return;
    }
    // 仅对存在活跃订阅者的字典立即重新拉取，无订阅者时等下次页面使用时按需加载
    fetchDictList(code)
      .then((list) => {
        subscriberSet.forEach((apply) => apply(list));
      })
      .catch(() => {
        // 刷新失败时保留页面当前选项，等待下次进入页面或手动刷新重试。
      });
  });
}
