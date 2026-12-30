/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/ecosystem.js
 * 模块职责：平台生态与第三方集成接口封装，对应后端支付、打印模板、MQTT、金蝶 K3Cloud、ReZero 报表、
 * 数据大屏、插件市场与插件包等控制器。
 * 主要功能：支付配置与订单支付/模拟支付/退款；打印模板 CRUD 与 HTML/PDF 渲染；
 * MQTT 状态查询与消息发布；K3Cloud 连接状态/测试/业务执行；报表列表与渲染；
 * 大屏总览数据；插件市场浏览/版本/安装升级卸载及已加载插件包调用管理。
 */
import http from './http';

// 支付管理：查询当前启用的支付渠道配置。
export const getPayConfig = () => http.get('/pay/config');
/**
 * 分页查询支付订单列表，支持订单号、状态、时间范围等筛选。
 * @param {object} [params] 分页与筛选参数
 */
export const getPayOrders = (params) => http.get('/pay/orders', { params });
/**
 * 创建支付订单。
 * @param {object} data 订单金额、业务单号、支付渠道等信息
 */
export const createPayOrder = (data) => http.post('/pay/orders', data);
/**
 * 对指定订单执行模拟支付成功（用于本地联调或测试支付流程）。
 * @param {string|number} id 支付订单 ID
 */
export const mockPayOrder = (id) => http.post(`/pay/orders/${id}/mock-pay`);
/**
 * 对指定已支付订单发起退款。
 * @param {string|number} id 支付订单 ID
 */
export const refundPayOrder = (id) => http.post(`/pay/orders/${id}/refund`);

// 打印模板：分页查询打印模板列表。
export const getPrintTemplates = (params) => http.get('/system/print-templates', { params });
/**
 * 新建打印模板（模板名称、内容模板与变量配置等）。
 * @param {object} data 打印模板配置
 */
export const createPrintTemplate = (data) => http.post('/system/print-templates', data);
/**
 * 更新指定打印模板。
 * @param {string|number} id 打印模板 ID
 * @param {object} data 打印模板配置
 */
export const updatePrintTemplate = (id, data) => http.put(`/system/print-templates/${id}`, data);
/**
 * 删除指定打印模板。
 * @param {string|number} id 打印模板 ID
 */
export const deletePrintTemplate = (id) => http.delete(`/system/print-templates/${id}`);
/**
 * 渲染打印模板为 HTML 内容（用于预览或前端打印）。
 * @param {object} data 模板标识与填充数据
 */
export const renderPrintTemplate = (data) => http.post('/system/print-templates/render', data);
/**
 * 渲染打印模板并生成 PDF 文件流。
 * 使用 responseType: 'blob' 接收二进制响应，由页面下载或嵌入预览。
 * @param {object} data 模板标识与填充数据
 */
export const renderPrintPdf = (data) => http.post('/system/print-templates/render-pdf', data, { responseType: 'blob' });
/**
 * 查询当前菜单已绑定的启用打印模板下拉选项，用于通用数据表格打印弹窗的“使用打印模板”选择。
 * @param {string|number} menuId 当前页面菜单主键
 */
export const getPrintTemplatesByMenu = (menuId) => http.get(`/system/print-templates/by-menu/${menuId}`);
/**
 * 按当前菜单渲染绑定的打印模板并返回可打印 HTML；服务端会校验模板启用且绑定菜单与请求菜单一致。
 * @param {string|number} menuId 当前页面菜单主键
 * @param {object} data { templateId, variables, recordId }
 */
export const renderPrintTemplateByMenu = (menuId, data) =>
  http.post(`/system/print-templates/render-by-menu/${menuId}`, data);
/**
 * 查询已绑定数据源（数据表或数据库视图）的页面菜单清单，供打印模板设计器选择绑定菜单。
 */
export const getPrintableMenus = () => http.get('/system/print-templates/printable-menus');
/**
 * 查询指定菜单绑定数据源的字段元数据与示例数据，供打印模板设计器字段面板与预览。
 * @param {string|number} menuId 菜单主键
 */
export const getPrintMenuSource = (menuId) => http.get(`/system/print-templates/menu-source/${menuId}`);
/**
 * 设计器即时预览：不保存模板，按菜单与结构化布局配置渲染 HTML。
 * @param {object} data { menuId, layoutConfig, recordId, variables }
 */
export const previewPrintDesign = (data) => http.post('/system/print-templates/design-preview', data);

// MQTT：查询 MQTT 服务连接与运行状态。
export const getMqttStatus = () => http.get('/system/mqtt/status');
/**
 * 向指定 MQTT 主题发布消息。
 * @param {object} data 主题与消息载荷
 */
export const publishMqtt = (data) => http.post('/system/mqtt/publish', data);

// 金蝶 K3Cloud：查询 K3Cloud 集成配置与连接状态。
export const getK3Status = () => http.get('/system/k3cloud/status');
/**
 * 测试金蝶 K3Cloud 服务连接是否可用。
 */
export const testK3Connection = () => http.post('/system/k3cloud/test');
/**
 * 调用金蝶 K3Cloud 执行指定业务操作（如单据查询、保存等）。
 * @param {object} data 操作标识与业务参数
 */
export const executeK3 = (data) => http.post('/system/k3cloud/execute', data);

// ReZero 报表：查询报表集成服务状态。
export const getReportStatus = () => http.get('/system/reports/status');
/**
 * 获取 ReZero 报表服务提供的报表清单。
 */
export const getReports = () => http.get('/system/reports/list');
/**
 * 按指定报表与参数渲染报表数据。
 * @param {object} data 报表编码与参数
 */
export const renderReport = (data) => http.post('/system/reports/render', data);

// 数据大屏：获取大屏总览统计数据。
export const getScreenOverview = () => http.get('/screen/overview');

// 插件市场：分页查询可安装插件列表。
export const getPluginMarket = (params) => http.get('/system/plugin-market', { params });
/**
 * 查询指定插件的可用版本列表。
 * @param {string} code 插件唯一编码
 */
export const getPluginVersions = (code) => http.get(`/system/plugin-market/${code}/versions`);
/**
 * 安装指定插件。
 * @param {string} code 插件唯一编码
 */
export const installPlugin = (code) => http.post(`/system/plugin-market/${code}/install`);
/**
 * 将指定插件升级到最新可用版本。
 * @param {string} code 插件唯一编码
 */
export const upgradePlugin = (code) => http.post(`/system/plugin-market/${code}/upgrade`);
/**
 * 卸载（移除）已安装的指定插件。
 * @param {string} code 插件唯一编码
 */
export const uninstallPlugin = (code) => http.delete(`/system/plugin-market/${code}`);
/**
 * 查询当前离线环境中已加载/已安装的插件包列表。
 */
export const getLoadedPlugins = () => http.get('/system/plugin-packages/loaded');
/**
 * 安装插件包（按包标识与配置部署扩展包）。
 * @param {object} data 插件包安装参数
 */
export const installPluginPackage = (data) => http.post('/system/plugin-packages/install', data);
/**
 * 调用已安装插件包暴露的能力（如执行插件命令或查询数据）。
 * @param {string} code 插件包编码
 * @param {object} data 调用参数
 */
export const invokePluginPackage = (code, data) => http.post(`/system/plugin-packages/${code}/invoke`, data);
/**
 * 卸载指定插件包。
 * @param {string} code 插件包编码
 */
export const uninstallPluginPackage = (code) => http.delete(`/system/plugin-packages/${code}`);
