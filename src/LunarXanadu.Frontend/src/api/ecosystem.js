import http from './http';

// 支付管理
export const getPayConfig = () => http.get('/pay/config');
export const getPayOrders = (params) => http.get('/pay/orders', { params });
export const createPayOrder = (data) => http.post('/pay/orders', data);
export const mockPayOrder = (id) => http.post(`/pay/orders/${id}/mock-pay`);
export const refundPayOrder = (id) => http.post(`/pay/orders/${id}/refund`);

// 打印模板
export const getPrintTemplates = (params) => http.get('/system/print-templates', { params });
export const createPrintTemplate = (data) => http.post('/system/print-templates', data);
export const updatePrintTemplate = (id, data) => http.put(`/system/print-templates/${id}`, data);
export const deletePrintTemplate = (id) => http.delete(`/system/print-templates/${id}`);
export const renderPrintTemplate = (data) => http.post('/system/print-templates/render', data);
export const renderPrintPdf = (data) => http.post('/system/print-templates/render-pdf', data, { responseType: 'blob' });

// MQTT
export const getMqttStatus = () => http.get('/system/mqtt/status');
export const publishMqtt = (data) => http.post('/system/mqtt/publish', data);

// 金蝶 K3Cloud
export const getK3Status = () => http.get('/system/k3cloud/status');
export const testK3Connection = () => http.post('/system/k3cloud/test');
export const executeK3 = (data) => http.post('/system/k3cloud/execute', data);

// ReZero 报表
export const getReportStatus = () => http.get('/system/reports/status');
export const getReports = () => http.get('/system/reports/list');
export const renderReport = (data) => http.post('/system/reports/render', data);

// 数据大屏
export const getScreenOverview = () => http.get('/screen/overview');

// 插件市场
export const getPluginMarket = (params) => http.get('/system/plugin-market', { params });
export const getPluginVersions = (code) => http.get(`/system/plugin-market/${code}/versions`);
export const installPlugin = (code) => http.post(`/system/plugin-market/${code}/install`);
export const upgradePlugin = (code) => http.post(`/system/plugin-market/${code}/upgrade`);
export const uninstallPlugin = (code) => http.delete(`/system/plugin-market/${code}`);
export const getLoadedPlugins = () => http.get('/system/plugin-packages/loaded');
export const installPluginPackage = (data) => http.post('/system/plugin-packages/install', data);
export const invokePluginPackage = (code, data) => http.post(`/system/plugin-packages/${code}/invoke`, data);
export const uninstallPluginPackage = (code) => http.delete(`/system/plugin-packages/${code}`);
