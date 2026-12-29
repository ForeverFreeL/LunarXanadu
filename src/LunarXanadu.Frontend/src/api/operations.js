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

// 事件日志
export const getDomainEvents = (params) => http.get('/monitor/events', { params });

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
export const getUuids = (count = 1) => http.get('/tools/uuid', { params: { count } });
export const getSnowflakeIds = (count = 1) => http.get('/tools/snowflake', { params: { count } });
