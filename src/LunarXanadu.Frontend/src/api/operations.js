import http from './http';

// 定时任务
export const getJobs = (params) => http.get('/system/jobs', { params });
export const getJob = (id) => http.get(`/system/jobs/${id}`);
export const getJobHandlers = () => http.get('/system/jobs/handlers');
export const previewJobCron = (data) => http.post('/system/jobs/cron/preview', data);
export const createJob = (data) => http.post('/system/jobs', data);
export const updateJob = (id, data) => http.put(`/system/jobs/${id}`, data);
export const deleteJob = (id) => http.delete(`/system/jobs/${id}`);
export const runJob = (id) => http.post(`/system/jobs/${id}/run`);
export const pauseJob = (id) => http.post(`/system/jobs/${id}/pause`);
export const resumeJob = (id) => http.post(`/system/jobs/${id}/resume`);
export const getJobLogs = (params) => http.get('/system/jobs/logs', { params });

// 后台任务
export const getBackgroundTasks = (params) => http.get('/monitor/tasks', { params });
export const getBackgroundTask = (id) => http.get(`/monitor/tasks/${id}`);
export const getTaskHandlers = () => http.get('/monitor/tasks/handlers');
export const createBackgroundTask = (data) => http.post('/monitor/tasks', data);
export const cancelBackgroundTask = (id) => http.post(`/monitor/tasks/${id}/cancel`);
export const retryBackgroundTask = (id) => http.post(`/monitor/tasks/${id}/retry`);

// 服务监控
export const getServerMonitor = () => http.get('/monitor/server');

// 敏感词
export const getSensitiveWords = (params) => http.get('/system/sensitive-words', { params });
export const getSensitiveWord = (id) => http.get(`/system/sensitive-words/${id}`);
export const createSensitiveWord = (data) => http.post('/system/sensitive-words', data);
export const updateSensitiveWord = (id, data) => http.put(`/system/sensitive-words/${id}`, data);
export const deleteSensitiveWord = (id) => http.delete(`/system/sensitive-words/${id}`);
export const checkSensitiveText = (data) => http.post('/system/sensitive-words/check', data);

// 邮件发送
export const getEmailConfig = () => http.get('/system/emails/config');
export const getEmailLogs = (params) => http.get('/system/emails', { params });
export const sendEmail = (data) => http.post('/system/emails/send', data);

// 机器人通知
export const getRobotConfig = () => http.get('/system/robots/config');
export const testRobotNotify = (data) => http.post('/system/robots/test', data);

// 短信发送
export const getSmsConfig = () => http.get('/system/sms/config');
export const getSmsLogs = (params) => http.get('/system/sms', { params });
export const sendSms = (data) => http.post('/system/sms/send', data);

// 邮件模板
export const getEmailTemplates = (params) => http.get('/system/email-templates', { params });
export const getEmailTemplate = (id) => http.get(`/system/email-templates/${id}`);
export const createEmailTemplate = (data) => http.post('/system/email-templates', data);
export const updateEmailTemplate = (id, data) => http.put(`/system/email-templates/${id}`, data);
export const deleteEmailTemplate = (id) => http.delete(`/system/email-templates/${id}`);
export const previewEmailTemplate = (data) => http.post('/system/email-templates/preview', data);
export const sendTemplateEmail = (data) => http.post('/system/emails/send-template', data);

// IP 归属地
export const getIpLocations = (params) => http.get('/system/ip-locations', { params });
export const createIpLocation = (data) => http.post('/system/ip-locations', data);
export const updateIpLocation = (id, data) => http.put(`/system/ip-locations/${id}`, data);
export const deleteIpLocation = (id) => http.delete(`/system/ip-locations/${id}`);
export const lookupIpLocation = (ip) => http.get('/system/ip-locations/lookup', { params: { ip } });

// 平台扩展：多租户、插件、集成配置
export const getTenants = (params) => http.get('/system/extensions/tenants', { params });
export const createTenant = (data) => http.post('/system/extensions/tenants', data);
export const updateTenant = (id, data) => http.put(`/system/extensions/tenants/${id}`, data);
export const deleteTenant = (id) => http.delete(`/system/extensions/tenants/${id}`);
export const getTenantPackages = () => http.get('/system/extensions/packages');
export const createTenantPackage = (data) => http.post('/system/extensions/packages', data);
export const updateTenantPackage = (id, data) => http.put(`/system/extensions/packages/${id}`, data);
export const deleteTenantPackage = (id) => http.delete(`/system/extensions/packages/${id}`);
export const getPlugins = (params) => http.get('/system/extensions/plugins', { params });
export const togglePlugin = (id, enabled) => http.post(`/system/extensions/plugins/${id}/toggle`, { enabled });
export const getIntegrations = (params) => http.get('/system/extensions/integrations', { params });
export const createIntegration = (data) => http.post('/system/extensions/integrations', data);
export const updateIntegration = (id, data) => http.put(`/system/extensions/integrations/${id}`, data);
export const deleteIntegration = (id) => http.delete(`/system/extensions/integrations/${id}`);

// 数据备份
export const getDbBackups = (params) => http.get('/monitor/backups', { params });
export const createDbBackup = (data) => http.post('/monitor/backups', data);
export const downloadDbBackup = (id) =>
  http.get(`/monitor/backups/${id}/download`, { responseType: 'blob' });
export const restoreDbBackup = (id) => http.post(`/monitor/backups/${id}/restore`);
export const deleteDbBackup = (id) => http.delete(`/monitor/backups/${id}`);

// 事件日志
export const getDomainEvents = (params) => http.get('/monitor/events', { params });
export const getElasticsearchStatus = () => http.get('/monitor/elasticsearch/status');
export const searchElasticsearch = (params) => http.get('/monitor/elasticsearch/search', { params });

// 日志归档
export const archiveLogs = (data) => http.post('/system/logs/archive', data);
export const getLogArchives = (params) => http.get('/system/logs/archives', { params });
export const downloadLogArchive = (id) =>
  http.get(`/system/logs/archives/${id}/download`, { responseType: 'blob' });

// 小工具
export const encodeBase64 = (data) => http.post('/tools/base64/encode', data);
export const decodeBase64 = (data) => http.post('/tools/base64/decode', data);
export const encodeUrl = (data) => http.post('/tools/url/encode', data);
export const decodeUrl = (data) => http.post('/tools/url/decode', data);
export const hashText = (data) => http.post('/tools/hash', data);
export const sm3Hash = (data) => http.post('/tools/sm3', data);
export const sm4Encrypt = (data) => http.post('/tools/sm4/encrypt', data);
export const sm4Decrypt = (data) => http.post('/tools/sm4/decrypt', data);
export const sm2KeyPair = () => http.post('/tools/sm2/keypair');
export const sm2Sign = (data) => http.post('/tools/sm2/sign', data);
export const sm2Verify = (data) => http.post('/tools/sm2/verify', data);
export const sm2Encrypt = (data) => http.post('/tools/sm2/encrypt', data);
export const sm2Decrypt = (data) => http.post('/tools/sm2/decrypt', data);
export const getUuids = (count = 1) => http.get('/tools/uuid', { params: { count } });
export const getSnowflakeIds = (count = 1) => http.get('/tools/snowflake', { params: { count } });
export const generateQrCode = (text, size = 240) => http.get('/tools/qrcode', { params: { text, size } });
export const apiJsonQuery = (data) => http.post('/apijson', data);

// 数据库视图
export const getDbViews = (params) => http.get('/system/db-views', { params });
export const getDbView = (id) => http.get(`/system/db-views/${id}`);
export const createDbView = (data) => http.post('/system/db-views', data);
export const updateDbView = (id, data) => http.put(`/system/db-views/${id}`, data);
export const deleteDbView = (id) => http.delete(`/system/db-views/${id}`);
export const previewDbView = (id) => http.post(`/system/db-views/${id}/preview`);

// 企业通讯录
export const getContactsStatus = () => http.get('/system/contacts/status');
export const fetchContacts = (provider) => http.get(`/system/contacts/${provider}`);
export const syncContacts = (provider) => http.post(`/system/contacts/${provider}/sync`);

// 开放平台 API Key
export const getApiKeys = (params) => http.get('/system/api-keys', { params });
export const createApiKey = (data) => http.post('/system/api-keys', data);
export const updateApiKey = (id, data) => http.put(`/system/api-keys/${id}`, data);
export const resetApiKeySecret = (id) => http.post(`/system/api-keys/${id}/reset-secret`);
export const deleteApiKey = (id) => http.delete(`/system/api-keys/${id}`);
