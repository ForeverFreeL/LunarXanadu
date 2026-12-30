/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/operations.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import http from './http';

// 定时任务
export const getJobs = (params) => http.get('/system/jobs', { params });
// 方法说明：getJob —— 获取任务
export const getJob = (id) => http.get(`/system/jobs/${id}`);
// 方法说明：getJobHandlers —— 获取任务 Handlers
export const getJobHandlers = () => http.get('/system/jobs/handlers');
// 方法说明：previewJobCron —— 预览任务 Cron
export const previewJobCron = (data) => http.post('/system/jobs/cron/preview', data);
// 方法说明：createJob —— 创建任务
export const createJob = (data) => http.post('/system/jobs', data);
// 方法说明：updateJob —— 更新任务
export const updateJob = (id, data) => http.put(`/system/jobs/${id}`, data);
// 方法说明：deleteJob —— 删除任务
export const deleteJob = (id) => http.delete(`/system/jobs/${id}`);
// 方法说明：runJob —— 运行任务
export const runJob = (id) => http.post(`/system/jobs/${id}/run`);
// 方法说明：pauseJob —— pause 任务
export const pauseJob = (id) => http.post(`/system/jobs/${id}/pause`);
// 方法说明：resumeJob —— resume 任务
export const resumeJob = (id) => http.post(`/system/jobs/${id}/resume`);
// 方法说明：getJobLogs —— 获取任务日志
export const getJobLogs = (params) => http.get('/system/jobs/logs', { params });

// 后台任务
export const getBackgroundTasks = (params) => http.get('/monitor/tasks', { params });
// 方法说明：getBackgroundTask —— 获取后台任务
export const getBackgroundTask = (id) => http.get(`/monitor/tasks/${id}`);
// 方法说明：getTaskHandlers —— 获取任务 Handlers
export const getTaskHandlers = () => http.get('/monitor/tasks/handlers');
// 方法说明：createBackgroundTask —— 创建后台任务
export const createBackgroundTask = (data) => http.post('/monitor/tasks', data);
// 方法说明：cancelBackgroundTask —— 取消后台任务
export const cancelBackgroundTask = (id) => http.post(`/monitor/tasks/${id}/cancel`);
// 方法说明：retryBackgroundTask —— 重试后台任务
export const retryBackgroundTask = (id) => http.post(`/monitor/tasks/${id}/retry`);

// 服务监控
export const getServerMonitor = () => http.get('/monitor/server');

// 敏感词
export const getSensitiveWords = (params) => http.get('/system/sensitive-words', { params });
// 方法说明：getSensitiveWord —— 获取 Sensitive Word
export const getSensitiveWord = (id) => http.get(`/system/sensitive-words/${id}`);
// 方法说明：createSensitiveWord —— 创建 Sensitive Word
export const createSensitiveWord = (data) => http.post('/system/sensitive-words', data);
// 方法说明：updateSensitiveWord —— 更新 Sensitive Word
export const updateSensitiveWord = (id, data) => http.put(`/system/sensitive-words/${id}`, data);
// 方法说明：deleteSensitiveWord —— 删除 Sensitive Word
export const deleteSensitiveWord = (id) => http.delete(`/system/sensitive-words/${id}`);
// 方法说明：checkSensitiveText —— 检查 Sensitive Text
export const checkSensitiveText = (data) => http.post('/system/sensitive-words/check', data);

// 邮件发送
export const getEmailConfig = () => http.get('/system/emails/config');
// 方法说明：getEmailLogs —— 获取邮件日志
export const getEmailLogs = (params) => http.get('/system/emails', { params });
// 方法说明：sendEmail —— 发送邮件
export const sendEmail = (data) => http.post('/system/emails/send', data);

// 机器人通知
export const getRobotConfig = () => http.get('/system/robots/config');
// 方法说明：testRobotNotify —— 测试 Robot 通知
export const testRobotNotify = (data) => http.post('/system/robots/test', data);

// 短信发送
export const getSmsConfig = () => http.get('/system/sms/config');
// 方法说明：getSmsLogs —— 获取短信日志
export const getSmsLogs = (params) => http.get('/system/sms', { params });
// 方法说明：sendSms —— 发送短信
export const sendSms = (data) => http.post('/system/sms/send', data);

// 邮件模板
export const getEmailTemplates = (params) => http.get('/system/email-templates', { params });
// 方法说明：getEmailTemplate —— 获取邮件模板
export const getEmailTemplate = (id) => http.get(`/system/email-templates/${id}`);
// 方法说明：createEmailTemplate —— 创建邮件模板
export const createEmailTemplate = (data) => http.post('/system/email-templates', data);
// 方法说明：updateEmailTemplate —— 更新邮件模板
export const updateEmailTemplate = (id, data) => http.put(`/system/email-templates/${id}`, data);
// 方法说明：deleteEmailTemplate —— 删除邮件模板
export const deleteEmailTemplate = (id) => http.delete(`/system/email-templates/${id}`);
// 方法说明：previewEmailTemplate —— 预览邮件模板
export const previewEmailTemplate = (data) => http.post('/system/email-templates/preview', data);
// 方法说明：sendTemplateEmail —— 发送模板邮件
export const sendTemplateEmail = (data) => http.post('/system/emails/send-template', data);

// IP 归属地
export const getIpLocations = (params) => http.get('/system/ip-locations', { params });
// 方法说明：createIpLocation —— 创建 ip 位置
export const createIpLocation = (data) => http.post('/system/ip-locations', data);
// 方法说明：updateIpLocation —— 更新 ip 位置
export const updateIpLocation = (id, data) => http.put(`/system/ip-locations/${id}`, data);
// 方法说明：deleteIpLocation —— 删除 ip 位置
export const deleteIpLocation = (id) => http.delete(`/system/ip-locations/${id}`);
// 方法说明：lookupIpLocation —— lookup ip 位置
export const lookupIpLocation = (ip) => http.get('/system/ip-locations/lookup', { params: { ip } });

// 平台扩展：多租户、插件、集成配置
export const getTenants = (params) => http.get('/system/extensions/tenants', { params });
// 方法说明：createTenant —— 创建租户
export const createTenant = (data) => http.post('/system/extensions/tenants', data);
// 方法说明：updateTenant —— 更新租户
export const updateTenant = (id, data) => http.put(`/system/extensions/tenants/${id}`, data);
// 方法说明：deleteTenant —— 删除租户
export const deleteTenant = (id) => http.delete(`/system/extensions/tenants/${id}`);
// 方法说明：getTenantPackages —— 获取租户套餐
export const getTenantPackages = () => http.get('/system/extensions/packages');
// 方法说明：createTenantPackage —— 创建租户套餐
export const createTenantPackage = (data) => http.post('/system/extensions/packages', data);
// 方法说明：updateTenantPackage —— 更新租户套餐
export const updateTenantPackage = (id, data) => http.put(`/system/extensions/packages/${id}`, data);
// 方法说明：deleteTenantPackage —— 删除租户套餐
export const deleteTenantPackage = (id) => http.delete(`/system/extensions/packages/${id}`);
// 方法说明：getPlugins —— 获取插件
export const getPlugins = (params) => http.get('/system/extensions/plugins', { params });
// 方法说明：togglePlugin —— 切换插件
export const togglePlugin = (id, enabled) => http.post(`/system/extensions/plugins/${id}/toggle`, { enabled });
// 方法说明：getIntegrations —— 获取集成
export const getIntegrations = (params) => http.get('/system/extensions/integrations', { params });
// 方法说明：createIntegration —— 创建集成
export const createIntegration = (data) => http.post('/system/extensions/integrations', data);
// 方法说明：updateIntegration —— 更新集成
export const updateIntegration = (id, data) => http.put(`/system/extensions/integrations/${id}`, data);
// 方法说明：deleteIntegration —— 删除集成
export const deleteIntegration = (id) => http.delete(`/system/extensions/integrations/${id}`);

// 数据备份
export const getDbBackups = (params) => http.get('/monitor/backups', { params });
// 方法说明：createDbBackup —— 创建数据库 Backup
export const createDbBackup = (data) => http.post('/monitor/backups', data);
// 方法说明：downloadDbBackup —— 下载数据库 Backup
export const downloadDbBackup = (id) =>
  http.get(`/monitor/backups/${id}/download`, { responseType: 'blob' });
// 方法说明：restoreDbBackup —— restore 数据库 Backup
export const restoreDbBackup = (id) => http.post(`/monitor/backups/${id}/restore`);
// 方法说明：deleteDbBackup —— 删除数据库 Backup
export const deleteDbBackup = (id) => http.delete(`/monitor/backups/${id}`);

// 事件日志
export const getDomainEvents = (params) => http.get('/monitor/events', { params });
// 方法说明：getElasticsearchStatus —— 获取 Elasticsearch 状态
export const getElasticsearchStatus = () => http.get('/monitor/elasticsearch/status');
// 方法说明：searchElasticsearch —— 搜索 Elasticsearch
export const searchElasticsearch = (params) => http.get('/monitor/elasticsearch/search', { params });

// 日志归档
export const archiveLogs = (data) => http.post('/system/logs/archive', data);
// 方法说明：getLogArchives —— 获取日志 Archives
export const getLogArchives = (params) => http.get('/system/logs/archives', { params });
// 方法说明：downloadLogArchive —— 下载日志 Archive
export const downloadLogArchive = (id) =>
  http.get(`/system/logs/archives/${id}/download`, { responseType: 'blob' });

// 小工具
export const encodeBase64 = (data) => http.post('/tools/base64/encode', data);
// 方法说明：decodeBase64 —— decodeBase64 的业务/交互处理
export const decodeBase64 = (data) => http.post('/tools/base64/decode', data);
// 方法说明：encodeUrl —— encode 链接
export const encodeUrl = (data) => http.post('/tools/url/encode', data);
// 方法说明：decodeUrl —— decode 链接
export const decodeUrl = (data) => http.post('/tools/url/decode', data);
// 方法说明：hashText —— 哈希 Text
export const hashText = (data) => http.post('/tools/hash', data);
// 方法说明：sm3Hash —— SM 3 哈希
export const sm3Hash = (data) => http.post('/tools/sm3', data);
// 方法说明：sm4Encrypt —— SM 4 加密
export const sm4Encrypt = (data) => http.post('/tools/sm4/encrypt', data);
// 方法说明：sm4Decrypt —— SM 4 解密
export const sm4Decrypt = (data) => http.post('/tools/sm4/decrypt', data);
// 方法说明：sm2KeyPair —— SM 2 密钥 Pair
export const sm2KeyPair = () => http.post('/tools/sm2/keypair');
// 方法说明：sm2Sign —— SM 2 签名
export const sm2Sign = (data) => http.post('/tools/sm2/sign', data);
// 方法说明：sm2Verify —— SM 2 验证
export const sm2Verify = (data) => http.post('/tools/sm2/verify', data);
// 方法说明：sm2Encrypt —— SM 2 加密
export const sm2Encrypt = (data) => http.post('/tools/sm2/encrypt', data);
// 方法说明：sm2Decrypt —— SM 2 解密
export const sm2Decrypt = (data) => http.post('/tools/sm2/decrypt', data);
// 方法说明：getUuids —— 获取 Uuids
export const getUuids = (count = 1) => http.get('/tools/uuid', { params: { count } });
// 方法说明：getSnowflakeIds —— 获取 Snowflake 编号列表
export const getSnowflakeIds = (count = 1) => http.get('/tools/snowflake', { params: { count } });
// 方法说明：generateQrCode —— 生成二维码编码
export const generateQrCode = (text, size = 240) => http.get('/tools/qrcode', { params: { text, size } });
// 方法说明：apiJsonQuery —— 接口 json 查询
export const apiJsonQuery = (data) => http.post('/apijson', data);

// 数据库视图
export const getDbViews = (params) => http.get('/system/db-views', { params });
// 方法说明：getDbView —— 获取数据库视图
export const getDbView = (id) => http.get(`/system/db-views/${id}`);
// 方法说明：createDbView —— 创建数据库视图
export const createDbView = (data) => http.post('/system/db-views', data);
// 方法说明：updateDbView —— 更新数据库视图
export const updateDbView = (id, data) => http.put(`/system/db-views/${id}`, data);
// 方法说明：deleteDbView —— 删除数据库视图
export const deleteDbView = (id) => http.delete(`/system/db-views/${id}`);
// 方法说明：previewDbView —— 预览数据库视图
export const previewDbView = (id) => http.post(`/system/db-views/${id}/preview`);

// 企业通讯录
export const getContactsStatus = () => http.get('/system/contacts/status');
// 方法说明：fetchContacts —— 拉取通讯录
export const fetchContacts = (provider) => http.get(`/system/contacts/${provider}`);
// 方法说明：syncContacts —— 同步通讯录
export const syncContacts = (provider) => http.post(`/system/contacts/${provider}/sync`);

// 开放平台 API Key
export const getApiKeys = (params) => http.get('/system/api-keys', { params });
// 方法说明：createApiKey —— 创建接口密钥
export const createApiKey = (data) => http.post('/system/api-keys', data);
// 方法说明：updateApiKey —— 更新接口密钥
export const updateApiKey = (id, data) => http.put(`/system/api-keys/${id}`, data);
// 方法说明：resetApiKeySecret —— 重置接口密钥凭证
export const resetApiKeySecret = (id) => http.post(`/system/api-keys/${id}/reset-secret`);
// 方法说明：deleteApiKey —— 删除接口密钥
export const deleteApiKey = (id) => http.delete(`/system/api-keys/${id}`);
