/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/auth.js
 * 模块职责：认证与登录相关后端接口封装（对应后端 AuthController 等认证模块）。
 * 主要功能：账号密码登录、图形验证码、修改密码、令牌刷新、退出登录、当前用户资料与权限菜单，
 * 以及 OAuth 第三方登录、微信登录、扫码登录、LDAP 登录等扩展认证方式的接口调用。
 * 数据流：所有请求经 ./http 统一实例发出，响应已由 http 拦截器解包为业务 data。
 */
import http from './http';

/**
 * 账号密码登录。
 * @param {object} data 登录表单（账号、密码、验证码等）；无需传租户，后端按账号自动解析所属租户
 * @returns {Promise<object>} 登录结果（包含 accessToken、refreshToken、tenantId 等令牌与租户信息）
 */
export const login = (data) => http.post('/auth/login', data);
/**
 * 获取登录图形验证码（图片标识与 Base64 图片内容）。
 * @returns {Promise<object>} 验证码数据，供登录页渲染并回传校验
 */
export const getCaptcha = () => http.get('/auth/captcha');
/**
 * 获取当前租户品牌配置（匿名公开接口）：登录页与后台布局渲染 Logo、品牌名称、副标题与水印配置。
 * @returns {Promise<object>} 品牌配置对象
 */
export const getPublicBranding = () => http.get('/auth/branding', { skipErrorMessage: true });
/**
 * 修改当前登录用户密码，后端会校验原密码并按密码规则更新。
 * @param {object} data 包含 oldPassword、newPassword 的修改密码表单
 */
export const changePassword = (data) => http.post('/auth/change-password', data);
/**
 * 获取当前生效的密码策略（匿名只读），用于修改密码弹窗展示复杂度与密码历史防复用提示。
 * @returns {Promise<object>} 密码策略对象：最小长度、字符类别要求、历史次数与强制改密开关
 */
export const getPasswordPolicy = () => http.get('/auth/password-policy', { skipErrorMessage: true });
/**
 * 使用刷新令牌换取新的访问令牌（通常在 http 拦截器自动刷新之外的手动调用场景使用）。
 * @param {object} data 包含 refreshToken 的请求体
 */
export const refresh = (data) => http.post('/auth/refresh', data);
/**
 * 在线心跳：已登录布局每分钟调用一次，后端在校验会话有效的同时刷新 LastActiveTime，
 * 用于区分当前在线与离线会话；网络异常不弹出全局错误提示。
 */
export const heartbeat = () => http.post('/auth/heartbeat', undefined, { skipErrorMessage: true });
/**
 * 退出当前登录会话（后端注销令牌/清理在线会话），前端随后仍需清理本地 store 与存储。
 */
export const logout = () => http.post('/auth/logout');
/**
 * 获取当前登录用户的个人资料、角色与权限码集合，用于布局展示和前端权限判断。
 */
export const getProfile = () => http.get('/auth/profile');
/**
 * 获取当前用户有权访问的菜单树，供动态路由注册与侧边栏渲染。
 */
export const getMenus = () => http.get('/auth/menus');
/**
 * 获取系统已启用的第三方 OAuth 登录提供方列表（如 GitHub、Gitee 等）。
 */
export const getOAuthProviders = () => http.get('/auth/oauth/providers');
/**
 * 获取指定 OAuth 提供方的授权跳转地址。
 * @param {string} provider 提供方标识
 */
export const getOAuthAuthorizeUrl = (provider) => http.get(`/auth/oauth/${provider}/authorize-url`);
/**
 * 使用授权回调参数向指定 OAuth 提供方完成本地登录换取令牌。
 * @param {string} provider 提供方标识
 * @param {object} params OAuth 回调查询参数（如 code、state）
 */
export const oauthCallback = (provider, params) => http.get(`/auth/oauth/${provider}/callback`, { params });
/**
 * 获取后端微信登录配置（是否启用、AppId、回调地址等），供登录页决定是否展示微信登录入口。
 */
export const getWechatConfig = () => http.get('/auth/wechat/config');
/**
 * 使用微信授权 code 登录系统。
 * @param {object} data 微信登录请求数据
 */
export const wechatLogin = (data) => http.post('/auth/wechat/login', data);
/**
 * 创建扫码登录会话，返回用于生成二维码的票据（ticket）与过期时间。
 */
export const createQrLogin = () => http.post('/auth/qr');
/**
 * 轮询查询扫码登录票据的当前状态（待扫码/已扫码待确认/已确认/已过期等）。
 * @param {string} ticket 扫码登录票据
 */
export const getQrLoginStatus = (ticket) => http.get(`/auth/qr/${ticket}/status`);
/**
 * 已登录用户在手机端确认某次扫码登录请求。
 * @param {string} ticket 扫码登录票据
 */
export const confirmQrLogin = (ticket) => http.post(`/auth/qr/${ticket}/confirm`);
/**
 * 获取 LDAP 登录配置（是否启用及登录提示信息等）。
 */
export const getLdapConfig = () => http.get('/auth/ldap/config');
/**
 * 使用 LDAP 目录账号密码登录系统。
 * @param {object} data LDAP 登录表单
 */
export const ldapLogin = (data) => http.post('/auth/ldap/login', data);
// 两步验证（TOTP）：查询启用状态、生成绑定密钥、输入动态码启用、输入动态码关闭
export const getTotpStatus = () => http.get('/auth/totp/status');
export const setupTotp = () => http.post('/auth/totp/setup');
export const enableTotp = (data) => http.post('/auth/totp/enable', data);
export const disableTotp = (data) => http.post('/auth/totp/disable', data);
