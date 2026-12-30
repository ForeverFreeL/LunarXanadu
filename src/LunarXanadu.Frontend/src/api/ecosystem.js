/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/ecosystem.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import http from './http';

// 支付管理
export const getPayConfig = () => http.get('/pay/config');
// 方法说明：getPayOrders —— 获取支付订单
export const getPayOrders = (params) => http.get('/pay/orders', { params });
// 方法说明：createPayOrder —— 创建支付订单
export const createPayOrder = (data) => http.post('/pay/orders', data);
// 方法说明：mockPayOrder —— 模拟支付订单
export const mockPayOrder = (id) => http.post(`/pay/orders/${id}/mock-pay`);
// 方法说明：refundPayOrder —— 退款支付订单
export const refundPayOrder = (id) => http.post(`/pay/orders/${id}/refund`);

// 打印模板
export const getPrintTemplates = (params) => http.get('/system/print-templates', { params });
// 方法说明：createPrintTemplate —— 创建打印模板
export const createPrintTemplate = (data) => http.post('/system/print-templates', data);
// 方法说明：updatePrintTemplate —— 更新打印模板
export const updatePrintTemplate = (id, data) => http.put(`/system/print-templates/${id}`, data);
// 方法说明：deletePrintTemplate —— 删除打印模板
export const deletePrintTemplate = (id) => http.delete(`/system/print-templates/${id}`);
// 方法说明：renderPrintTemplate —— 渲染打印模板
export const renderPrintTemplate = (data) => http.post('/system/print-templates/render', data);
// 方法说明：renderPrintPdf —— 渲染打印 PDF
export const renderPrintPdf = (data) => http.post('/system/print-templates/render-pdf', data, { responseType: 'blob' });

// MQTT
export const getMqttStatus = () => http.get('/system/mqtt/status');
// 方法说明：publishMqtt —— 发布 MQTT
export const publishMqtt = (data) => http.post('/system/mqtt/publish', data);

// 金蝶 K3Cloud
export const getK3Status = () => http.get('/system/k3cloud/status');
// 方法说明：testK3Connection —— 测试 K3 Connection
export const testK3Connection = () => http.post('/system/k3cloud/test');
// 方法说明：executeK3 —— 执行 K3
export const executeK3 = (data) => http.post('/system/k3cloud/execute', data);

// ReZero 报表
export const getReportStatus = () => http.get('/system/reports/status');
// 方法说明：getReports —— 获取 Reports
export const getReports = () => http.get('/system/reports/list');
// 方法说明：renderReport —— 渲染 Report
export const renderReport = (data) => http.post('/system/reports/render', data);

// 数据大屏
export const getScreenOverview = () => http.get('/screen/overview');

// 插件市场
export const getPluginMarket = (params) => http.get('/system/plugin-market', { params });
// 方法说明：getPluginVersions —— 获取插件 Versions
export const getPluginVersions = (code) => http.get(`/system/plugin-market/${code}/versions`);
// 方法说明：installPlugin —— 安装插件
export const installPlugin = (code) => http.post(`/system/plugin-market/${code}/install`);
// 方法说明：upgradePlugin —— upgrade 插件
export const upgradePlugin = (code) => http.post(`/system/plugin-market/${code}/upgrade`);
// 方法说明：uninstallPlugin —— 卸载插件
export const uninstallPlugin = (code) => http.delete(`/system/plugin-market/${code}`);
// 方法说明：getLoadedPlugins —— 获取 Loaded 插件
export const getLoadedPlugins = () => http.get('/system/plugin-packages/loaded');
// 方法说明：installPluginPackage —— 安装插件套餐
export const installPluginPackage = (data) => http.post('/system/plugin-packages/install', data);
// 方法说明：invokePluginPackage —— 调用插件套餐
export const invokePluginPackage = (code, data) => http.post(`/system/plugin-packages/${code}/invoke`, data);
// 方法说明：uninstallPluginPackage —— 卸载插件套餐
export const uninstallPluginPackage = (code) => http.delete(`/system/plugin-packages/${code}`);
