/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/auth.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import http from './http';

// 方法说明：login —— 登录
export const login = (data, tenantId) =>
  http.post('/auth/login', data, tenantId ? { headers: { 'X-Tenant-Id': String(tenantId) } } : undefined);
// 方法说明：getCaptcha —— 获取验证码
export const getCaptcha = () => http.get('/auth/captcha');
// 方法说明：changePassword —— 修改密码
export const changePassword = (data) => http.post('/auth/change-password', data);
// 方法说明：refresh —— 刷新
export const refresh = (data) => http.post('/auth/refresh', data);
// 方法说明：logout —— 退出登录
export const logout = () => http.post('/auth/logout');
// 方法说明：getProfile —— 获取个人资料
export const getProfile = () => http.get('/auth/profile');
// 方法说明：getMenus —— 获取菜单
export const getMenus = () => http.get('/auth/menus');
// 方法说明：getOAuthProviders —— 获取 OAuth 提供方
export const getOAuthProviders = () => http.get('/auth/oauth/providers');
// 方法说明：getOAuthAuthorizeUrl —— 获取 OAuth 授权链接
export const getOAuthAuthorizeUrl = (provider) => http.get(`/auth/oauth/${provider}/authorize-url`);
// 方法说明：oauthCallback —— OAuth 回调
export const oauthCallback = (provider, params) => http.get(`/auth/oauth/${provider}/callback`, { params });
// 方法说明：getWechatConfig —— 获取微信配置
export const getWechatConfig = () => http.get('/auth/wechat/config');
// 方法说明：wechatLogin —— 微信登录
export const wechatLogin = (data) => http.post('/auth/wechat/login', data);
// 方法说明：createQrLogin —— 创建二维码登录
export const createQrLogin = () => http.post('/auth/qr');
// 方法说明：getQrLoginStatus —— 获取二维码登录状态
export const getQrLoginStatus = (ticket) => http.get(`/auth/qr/${ticket}/status`);
// 方法说明：confirmQrLogin —— 确认二维码登录
export const confirmQrLogin = (ticket) => http.post(`/auth/qr/${ticket}/confirm`);
// 方法说明：getLdapConfig —— 获取 LDAP 配置
export const getLdapConfig = () => http.get('/auth/ldap/config');
// 方法说明：ldapLogin —— LDAP 登录
export const ldapLogin = (data) => http.post('/auth/ldap/login', data);
