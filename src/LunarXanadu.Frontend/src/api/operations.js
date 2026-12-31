/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/operations.js
 * 模块职责：运维与平台运营类接口封装，覆盖定时任务、后台任务、服务监控、敏感词、邮件/短信/机器人通知、
 * 邮件模板、IP 归属地、平台扩展（多租户/套餐/插件/集成配置）、数据备份、事件日志与 Elasticsearch 检索、
 * 日志归档、在线小工具（编码/哈希/国密/ID/二维码/APIJSON）、数据库视图、企业通讯录及开放平台 API Key。
 * 说明：各函数直接透传分页/筛选参数并返回 http 拦截器解包后的业务数据；返回 blob 的接口用于文件下载。
 */
import http from './http';

// 定时任务：分页查询定时任务配置及运行状态。
export const getJobs = (params) => http.get('/system/jobs', { params });
/**
 * 查询单个定时任务详情。
 * @param {string|number} id 定时任务 ID
 */
export const getJob = (id) => http.get(`/system/jobs/${id}`);
/**
 * 获取后端已注册的定时任务处理器清单，供新建/编辑任务时选择执行逻辑。
 */
export const getJobHandlers = () => http.get('/system/jobs/handlers');
/**
 * 预览 Cron 表达式未来若干次触发时间，用于校验表达式并展示执行计划。
 * @param {object} data 包含 cron 表达式的请求体
 */
export const previewJobCron = (data) => http.post('/system/jobs/cron/preview', data);
/**
 * 新建定时任务。
 * @param {object} data 任务名称、Cron、处理器与参数等配置
 */
export const createJob = (data) => http.post('/system/jobs', data);
/**
 * 更新指定定时任务配置。
 * @param {string|number} id 定时任务 ID
 * @param {object} data 任务配置
 */
export const updateJob = (id, data) => http.put(`/system/jobs/${id}`, data);
/**
 * 删除指定定时任务。
 * @param {string|number} id 定时任务 ID
 */
export const deleteJob = (id) => http.delete(`/system/jobs/${id}`);
/**
 * 立即手动触发执行一次指定定时任务。
 * @param {string|number} id 定时任务 ID
 */
export const runJob = (id) => http.post(`/system/jobs/${id}/run`);
/**
 * 暂停指定定时任务调度。
 * @param {string|number} id 定时任务 ID
 */
export const pauseJob = (id) => http.post(`/system/jobs/${id}/pause`);
/**
 * 恢复已暂停的定时任务调度。
 * @param {string|number} id 定时任务 ID
 */
export const resumeJob = (id) => http.post(`/system/jobs/${id}/resume`);
/**
 * 分页查询定时任务执行日志。
 * @param {object} [params] 任务 ID、执行状态、时间范围等筛选参数
 */
export const getJobLogs = (params) => http.get('/system/jobs/logs', { params });
/**
 * 查询页面配置的自定义任务处理器列表。
 * @param {string} [keyword] 编码/名称/基础执行器/说明关键字
 */
export const getCustomJobHandlers = (keyword) => http.get('/system/jobs/custom-handlers', { params: keyword ? { keyword } : {} });
/**
 * 新增自定义任务处理器（基础执行器 + 参数字段 + 参数模板）。
 * @param {object} data 自定义处理器保存请求
 */
export const createCustomJobHandler = (data) => http.post('/system/jobs/custom-handlers', data);
/**
 * 编辑指定自定义任务处理器配置。
 * @param {string|number} id 处理器 ID
 * @param {object} data 自定义处理器保存请求
 */
export const updateCustomJobHandler = (id, data) => http.put(`/system/jobs/custom-handlers/${id}`, data);
/**
 * 删除指定自定义任务处理器配置。
 * @param {string|number} id 处理器 ID
 */
export const deleteCustomJobHandler = (id) => http.delete(`/system/jobs/custom-handlers/${id}`);

// 后台任务：分页查询异步后台任务（导入导出、批处理等）执行记录。
export const getBackgroundTasks = (params) => http.get('/monitor/tasks', { params });
/**
 * 查询单个后台任务详情与进度信息。
 * @param {string|number} id 后台任务 ID
 */
export const getBackgroundTask = (id) => http.get(`/monitor/tasks/${id}`);
/**
 * 获取可创建的后台任务处理器清单。
 */
export const getTaskHandlers = () => http.get('/monitor/tasks/handlers');
/**
 * 创建并提交一个后台任务。
 * @param {object} data 任务处理器与执行参数
 */
export const createBackgroundTask = (data) => http.post('/monitor/tasks', data);
/**
 * 取消正在排队或执行中的后台任务。
 * @param {string|number} id 后台任务 ID
 */
export const cancelBackgroundTask = (id) => http.post(`/monitor/tasks/${id}/cancel`);
/**
 * 重试失败的后台任务。
 * @param {string|number} id 后台任务 ID
 */
export const retryBackgroundTask = (id) => http.post(`/monitor/tasks/${id}/retry`);

// 服务监控：获取服务器运行指标（CPU、内存、磁盘、运行时信息等）。
export const getServerMonitor = () => http.get('/monitor/server');

// 敏感词：分页查询敏感词库。
export const getSensitiveWords = (params) => http.get('/system/sensitive-words', { params });
/**
 * 查询单条敏感词记录。
 * @param {string|number} id 敏感词 ID
 */
export const getSensitiveWord = (id) => http.get(`/system/sensitive-words/${id}`);
/**
 * 新增敏感词。
 * @param {object} data 敏感词文本、分类与替换策略等
 */
export const createSensitiveWord = (data) => http.post('/system/sensitive-words', data);
/**
 * 更新指定敏感词。
 * @param {string|number} id 敏感词 ID
 * @param {object} data 敏感词配置
 */
export const updateSensitiveWord = (id, data) => http.put(`/system/sensitive-words/${id}`, data);
/**
 * 删除指定敏感词。
 * @param {string|number} id 敏感词 ID
 */
export const deleteSensitiveWord = (id) => http.delete(`/system/sensitive-words/${id}`);
/**
 * 检测一段文本是否命中敏感词，用于内容合规预检。
 * @param {object} data 待检测文本内容
 */
export const checkSensitiveText = (data) => http.post('/system/sensitive-words/check', data);

// 邮件发送：查询 SMTP 邮件发送配置。
export const getEmailConfig = () => http.get('/system/emails/config');
/**
 * 分页查询邮件发送日志（收件人、主题、发送状态等）。
 * @param {object} [params] 分页与筛选参数
 */
export const getEmailLogs = (params) => http.get('/system/emails', { params });
/**
 * 直接发送一封邮件。
 * @param {object} data 收件人、主题、正文等邮件内容
 */
export const sendEmail = (data) => http.post('/system/emails/send', data);

// 机器人通知：查询钉钉/企业微信等机器人通知配置。
export const getRobotConfig = () => http.get('/system/robots/config');
/**
 * 向指定机器人发送测试消息，验证 Webhook 配置是否有效。
 * @param {object} data 机器人类型与测试消息内容
 */
export const testRobotNotify = (data) => http.post('/system/robots/test', data);

// 短信发送：查询短信服务商配置。
export const getSmsConfig = () => http.get('/system/sms/config');
/**
 * 分页查询短信发送日志。
 * @param {object} [params] 分页与筛选参数
 */
export const getSmsLogs = (params) => http.get('/system/sms', { params });
/**
 * 发送短信。
 * @param {object} data 手机号、模板与模板参数
 */
export const sendSms = (data) => http.post('/system/sms/send', data);

// 邮件模板：分页查询邮件模板。
export const getEmailTemplates = (params) => http.get('/system/email-templates', { params });
/**
 * 查询单个邮件模板详情（主题与正文模板）。
 * @param {string|number} id 邮件模板 ID
 */
export const getEmailTemplate = (id) => http.get(`/system/email-templates/${id}`);
/**
 * 新建邮件模板。
 * @param {object} data 模板编码、主题与正文内容
 */
export const createEmailTemplate = (data) => http.post('/system/email-templates', data);
/**
 * 更新指定邮件模板。
 * @param {string|number} id 邮件模板 ID
 * @param {object} data 模板内容
 */
export const updateEmailTemplate = (id, data) => http.put(`/system/email-templates/${id}`, data);
/**
 * 删除指定邮件模板。
 * @param {string|number} id 邮件模板 ID
 */
export const deleteEmailTemplate = (id) => http.delete(`/system/email-templates/${id}`);
/**
 * 使用示例变量渲染邮件模板预览内容。
 * @param {object} data 模板内容与变量参数
 */
export const previewEmailTemplate = (data) => http.post('/system/email-templates/preview', data);
/**
 * 使用指定模板向收件人发送邮件。
 * @param {object} data 模板标识、收件人与模板变量
 */
export const sendTemplateEmail = (data) => http.post('/system/emails/send-template', data);

// IP 归属地：分页查询 IP 归属地库记录。
export const getIpLocations = (params) => http.get('/system/ip-locations', { params });
/**
 * 新增 IP 归属地记录。
 * @param {object} data 网段/起始 IP、结束 IP 与归属地信息
 */
export const createIpLocation = (data) => http.post('/system/ip-locations', data);
/**
 * 更新指定 IP 归属地记录。
 * @param {string|number} id IP 归属地记录 ID
 * @param {object} data 归属地配置
 */
export const updateIpLocation = (id, data) => http.put(`/system/ip-locations/${id}`, data);
/**
 * 删除指定 IP 归属地记录。
 * @param {string|number} id IP 归属地记录 ID
 */
export const deleteIpLocation = (id) => http.delete(`/system/ip-locations/${id}`);
/**
 * 根据 IP 地址解析其归属地信息。
 * @param {string} ip 待查询的 IP 地址
 */
export const lookupIpLocation = (ip) => http.get('/system/ip-locations/lookup', { params: { ip } });

// 平台扩展：多租户、插件、集成配置（默认平台租户由超级管理员管理）。
// 分页查询租户列表。
export const getTenants = (params) => http.get('/system/extensions/tenants', { params });
/**
 * 创建新租户。
 * @param {object} data 租户名称、编码与套餐等配置
 */
export const createTenant = (data) => http.post('/system/extensions/tenants', data);
/**
 * 更新指定租户信息。
 * @param {string|number} id 租户 ID
 * @param {object} data 租户配置
 */
export const updateTenant = (id, data) => http.put(`/system/extensions/tenants/${id}`, data);
/**
 * 删除指定租户。
 * @param {string|number} id 租户 ID
 */
export const deleteTenant = (id) => http.delete(`/system/extensions/tenants/${id}`);
// 初始化租户独立 SQLite 数据库：后端创建独立库文件、执行迁移与种子，并返回初始管理员账号密码
export const initTenantDatabase = (id, data) => http.post(`/system/extensions/tenants/${id}/database/init`, data);
// 测试租户数据库连接：按数据库类型与连接参数尝试连接，返回成功标记与错误原因，不保存配置
export const testTenantDatabase = (id, data) => http.post(`/system/extensions/tenants/${id}/database/test`, data);
// 关闭租户独立数据库配置：清空租户数据库路径/加密连接串并回退共享库，磁盘数据文件保留
export const disableTenantDatabase = (id) => http.delete(`/system/extensions/tenants/${id}/database`);
// 测试租户级 Redis 缓存连接：shared 返回共享缓存提示，dedicated 按连接串执行 Ping
export const testTenantRedis = (id, data) => http.post(`/system/extensions/tenants/${id}/redis/test`, data);
// 保存租户级 Redis 缓存配置：shared 清空独立连接，dedicated 加密保存连接串并立即生效
export const saveTenantRedisConfig = (id, data) => http.put(`/system/extensions/tenants/${id}/redis`, data);
/**
 * 获取全部租户套餐定义，用于租户开通时选择功能额度。
 */
export const getTenantPackages = () => http.get('/system/extensions/packages');
/**
 * 创建租户套餐。
 * @param {object} data 套餐名称与功能配额配置
 */
export const createTenantPackage = (data) => http.post('/system/extensions/packages', data);
/**
 * 更新指定租户套餐。
 * @param {string|number} id 套餐 ID
 * @param {object} data 套餐配置
 */
export const updateTenantPackage = (id, data) => http.put(`/system/extensions/packages/${id}`, data);
/**
 * 删除指定租户套餐。
 * @param {string|number} id 套餐 ID
 */
export const deleteTenantPackage = (id) => http.delete(`/system/extensions/packages/${id}`);
/**
 * 分页查询平台扩展插件列表。
 * @param {object} [params] 分页与筛选参数
 */
export const getPlugins = (params) => http.get('/system/extensions/plugins', { params });
/**
 * 启用或停用指定扩展插件。
 * @param {string|number} id 插件 ID
 * @param {boolean} enabled 目标启用状态
 */
export const togglePlugin = (id, enabled) => http.post(`/system/extensions/plugins/${id}/toggle`, { enabled });
/**
 * 分页查询第三方集成配置列表（如 MQTT、K3Cloud 等连接配置）。
 * @param {object} [params] 分页与筛选参数
 */
export const getIntegrations = (params) => http.get('/system/extensions/integrations', { params });
/**
 * 新增第三方集成配置。
 * @param {object} data 集成类型与连接参数
 */
export const createIntegration = (data) => http.post('/system/extensions/integrations', data);
/**
 * 更新指定集成配置。
 * @param {string|number} id 集成配置 ID
 * @param {object} data 连接参数
 */
export const updateIntegration = (id, data) => http.put(`/system/extensions/integrations/${id}`, data);
/**
 * 删除指定集成配置。
 * @param {string|number} id 集成配置 ID
 */
export const deleteIntegration = (id) => http.delete(`/system/extensions/integrations/${id}`);

// 数据备份：分页查询数据库备份记录。
export const getDbBackups = (params) => http.get('/monitor/backups', { params });
/**
 * 创建一次数据库备份任务。
 * @param {object} data 备份说明或命名等参数
 */
export const createDbBackup = (data) => http.post('/monitor/backups', data);
/**
 * 下载指定备份文件（返回二进制 blob 流）。
 * @param {string|number} id 备份记录 ID
 */
export const downloadDbBackup = (id) =>
  http.get(`/monitor/backups/${id}/download`, { responseType: 'blob' });
/**
 * 使用指定备份恢复数据库（高危操作，由后端校验并发与权限）。
 * @param {string|number} id 备份记录 ID
 */
export const restoreDbBackup = (id) => http.post(`/monitor/backups/${id}/restore`);
/**
 * 删除指定数据库备份文件及记录。
 * @param {string|number} id 备份记录 ID
 */
export const deleteDbBackup = (id) => http.delete(`/monitor/backups/${id}`);

// 事件日志：分页查询领域事件日志（业务事件溯源记录）。
export const getDomainEvents = (params) => http.get('/monitor/events', { params });
/**
 * 查询 Elasticsearch 日志检索服务的运行状态。
 */
export const getElasticsearchStatus = () => http.get('/monitor/elasticsearch/status');
/**
 * 按条件检索 Elasticsearch 中的事件/业务日志。
 * @param {object} params 关键词、时间范围、分页等检索条件
 */
export const searchElasticsearch = (params) => http.get('/monitor/elasticsearch/search', { params });

// 日志归档：触发一次日志归档任务（将历史日志归档为文件）。
export const archiveLogs = (data) => http.post('/system/logs/archive', data);
/**
 * 分页查询历史日志归档记录。
 * @param {object} [params] 分页与筛选参数
 */
export const getLogArchives = (params) => http.get('/system/logs/archives', { params });
/**
 * 下载指定日志归档文件（返回二进制 blob 流）。
 * @param {string|number} id 日志归档记录 ID
 */
export const downloadLogArchive = (id) =>
  http.get(`/system/logs/archives/${id}/download`, { responseType: 'blob' });

// 小工具：Base64/URL 编解码、摘要哈希、国密 SM2/SM3/SM4、UUID/雪花 ID、二维码与 APIJSON 查询。
/**
 * 对文本执行 Base64 编码。
 * @param {object} data 待编码内容
 */
export const encodeBase64 = (data) => http.post('/tools/base64/encode', data);
/**
 * 对 Base64 字符串执行解码。
 * @param {object} data 待解码内容
 */
export const decodeBase64 = (data) => http.post('/tools/base64/decode', data);
/**
 * 对文本执行 URL 编码。
 * @param {object} data 待编码内容
 */
export const encodeUrl = (data) => http.post('/tools/url/encode', data);
/**
 * 对 URL 编码字符串执行解码。
 * @param {object} data 待解码内容
 */
export const decodeUrl = (data) => http.post('/tools/url/decode', data);
/**
 * 计算文本的哈希摘要（支持 MD5/SHA 系列等算法）。
 * @param {object} data 文本内容与算法类型
 */
export const hashText = (data) => http.post('/tools/hash', data);
/**
 * 计算文本的国密 SM3 摘要。
 * @param {object} data 待计算文本
 */
export const sm3Hash = (data) => http.post('/tools/sm3', data);
/**
 * 使用国密 SM4 对称算法加密数据。
 * @param {object} data 明文、密钥与加密模式等参数
 */
export const sm4Encrypt = (data) => http.post('/tools/sm4/encrypt', data);
/**
 * 使用国密 SM4 对称算法解密数据。
 * @param {object} data 密文、密钥与解密参数
 */
export const sm4Decrypt = (data) => http.post('/tools/sm4/decrypt', data);
/**
 * 生成一对国密 SM2 公私钥。
 */
export const sm2KeyPair = () => http.post('/tools/sm2/keypair');
/**
 * 使用 SM2 私钥对数据签名。
 * @param {object} data 原文与私钥等签名参数
 */
export const sm2Sign = (data) => http.post('/tools/sm2/sign', data);
/**
 * 使用 SM2 公钥验证签名结果。
 * @param {object} data 原文、签名值与公钥
 */
export const sm2Verify = (data) => http.post('/tools/sm2/verify', data);
/**
 * 使用 SM2 公钥加密数据。
 * @param {object} data 明文与公钥
 */
export const sm2Encrypt = (data) => http.post('/tools/sm2/encrypt', data);
/**
 * 使用 SM2 私钥解密数据。
 * @param {object} data 密文与私钥
 */
export const sm2Decrypt = (data) => http.post('/tools/sm2/decrypt', data);
/**
 * 批量生成指定数量的 UUID。
 * @param {number} count 生成数量，默认 1
 */
export const getUuids = (count = 1) => http.get('/tools/uuid', { params: { count } });
/**
 * 批量生成指定数量的雪花算法分布式 ID。
 * @param {number} count 生成数量，默认 1
 */
export const getSnowflakeIds = (count = 1) => http.get('/tools/snowflake', { params: { count } });
/**
 * 根据文本生成二维码图片。
 * @param {string} text 二维码承载内容
 * @param {number} size 二维码边长像素，默认 240
 */
export const generateQrCode = (text, size = 240) => http.get('/tools/qrcode', { params: { text, size } });
/**
 * 通过 APIJSON 协议执行通用接口查询/操作。
 * @param {object} data APIJSON 请求结构
 */
export const apiJsonQuery = (data) => http.post('/apijson', data);
/**
 * 获取 APIJSON 查询白名单元数据（可查询的表、中文名称及允许的列），
 * 供小工具页可视化查询构造器渲染数据表、列、排序字段与条件字段下拉。
 */
export const getApiJsonSchema = () => http.get('/apijson/schema');

// 数据库视图：分页查询数据库视图配置。
export const getDbViews = (params) => http.get('/system/db-views', { params });
/**
 * 查询单个数据库视图配置详情（SQL、字段映射等）。
 * @param {string|number} id 数据库视图 ID
 */
export const getDbView = (id) => http.get(`/system/db-views/${id}`);
/**
 * 新建数据库视图配置。
 * @param {object} data 视图名称、SQL 与字段定义
 */
export const createDbView = (data) => http.post('/system/db-views', data);
/**
 * 更新指定数据库视图配置。
 * @param {string|number} id 数据库视图 ID
 * @param {object} data 视图配置
 */
export const updateDbView = (id, data) => http.put(`/system/db-views/${id}`, data);
/**
 * 删除指定数据库视图配置。
 * @param {string|number} id 数据库视图 ID
 */
export const deleteDbView = (id) => http.delete(`/system/db-views/${id}`);
/**
 * 预览指定数据库视图的执行结果（按视图 SQL 查询样例数据）。
 * @param {string|number} id 数据库视图 ID
 */
export const previewDbView = (id) => http.post(`/system/db-views/${id}/preview`);

// 企业通讯录：查询各通讯录服务商配置与同步状态。
export const getContactsStatus = () => http.get('/system/contacts/status');
/**
 * 从指定通讯录服务商拉取组织/人员数据（预览或读取）。
 * @param {string} provider 通讯录服务商标识（如 dingtalk、wecom）
 */
export const fetchContacts = (provider) => http.get(`/system/contacts/${provider}`);
/**
 * 触发从指定通讯录服务商同步组织与用户到本系统。
 * @param {string} provider 通讯录服务商标识
 */
export const syncContacts = (provider) => http.post(`/system/contacts/${provider}/sync`);

// 开放平台 API Key：分页查询开放接口密钥。
export const getApiKeys = (params) => http.get('/system/api-keys', { params });
/**
 * 创建新的开放平台 API Key。
 * @param {object} data 名称、关联用户与权限范围等
 */
export const createApiKey = (data) => http.post('/system/api-keys', data);
/**
 * 更新指定 API Key 的配置信息。
 * @param {string|number} id API Key 记录 ID
 * @param {object} data 更新内容
 */
export const updateApiKey = (id, data) => http.put(`/system/api-keys/${id}`, data);
/**
 * 重置指定 API Key 的密钥凭证（仅重置时返回一次新 secret）。
 * @param {string|number} id API Key 记录 ID
 */
export const resetApiKeySecret = (id) => http.post(`/system/api-keys/${id}/reset-secret`);
/**
 * 删除指定 API Key。
 * @param {string|number} id API Key 记录 ID
 */
export const deleteApiKey = (id) => http.delete(`/system/api-keys/${id}`);
