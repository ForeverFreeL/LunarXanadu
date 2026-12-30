import http from './http';

export const login = (data, tenantId) =>
  http.post('/auth/login', data, tenantId ? { headers: { 'X-Tenant-Id': String(tenantId) } } : undefined);
export const getCaptcha = () => http.get('/auth/captcha');
export const changePassword = (data) => http.post('/auth/change-password', data);
export const refresh = (data) => http.post('/auth/refresh', data);
export const logout = () => http.post('/auth/logout');
export const getProfile = () => http.get('/auth/profile');
export const getMenus = () => http.get('/auth/menus');
export const getOAuthProviders = () => http.get('/auth/oauth/providers');
export const getOAuthAuthorizeUrl = (provider) => http.get(`/auth/oauth/${provider}/authorize-url`);
export const oauthCallback = (provider, params) => http.get(`/auth/oauth/${provider}/callback`, { params });
export const getWechatConfig = () => http.get('/auth/wechat/config');
export const wechatLogin = (data) => http.post('/auth/wechat/login', data);
export const createQrLogin = () => http.post('/auth/qr');
export const getQrLoginStatus = (ticket) => http.get(`/auth/qr/${ticket}/status`);
export const confirmQrLogin = (ticket) => http.post(`/auth/qr/${ticket}/confirm`);
export const getLdapConfig = () => http.get('/auth/ldap/config');
export const ldapLogin = (data) => http.post('/auth/ldap/login', data);
