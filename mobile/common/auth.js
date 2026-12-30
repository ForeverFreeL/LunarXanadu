/**
 * 文件说明：mobile/common/auth.js
 * 功能概述：uni-app 移动端页面与公共请求封装。
 */
const ACCESS_TOKEN_KEY = 'lunarxanadu_access_token';
const REFRESH_TOKEN_KEY = 'lunarxanadu_refresh_token';
const TENANT_ID_KEY = 'lunarxanadu_tenant_id';
const USER_INFO_KEY = 'lunarxanadu_mobile_user';

// 方法说明：getAccessToken —— 获取 Access 令牌
export function getAccessToken() {
  return uni.getStorageSync(ACCESS_TOKEN_KEY) || '';
}

// 方法说明：getRefreshToken —— 获取刷新令牌
export function getRefreshToken() {
  return uni.getStorageSync(REFRESH_TOKEN_KEY) || '';
}

// 方法说明：getTenantId —— 获取租户编号
export function getTenantId() {
  return uni.getStorageSync(TENANT_ID_KEY) || '';
}

// 方法说明：setAuth —— 设置认证
export function setAuth(accessToken, refreshToken, tenantId) {
  uni.setStorageSync(ACCESS_TOKEN_KEY, accessToken || '');
  if (refreshToken) {
    uni.setStorageSync(REFRESH_TOKEN_KEY, refreshToken);
  }
  if (tenantId) {
    uni.setStorageSync(TENANT_ID_KEY, String(tenantId));
  } else {
    uni.removeStorageSync(TENANT_ID_KEY);
  }
}

// 方法说明：setUserInfo —— 设置用户信息
export function setUserInfo(info) {
  uni.setStorageSync(USER_INFO_KEY, info || {});
}

// 方法说明：getUserInfo —— 获取用户信息
export function getUserInfo() {
  return uni.getStorageSync(USER_INFO_KEY) || null;
}

// 方法说明：clearAuth —— 清空认证
export function clearAuth() {
  uni.removeStorageSync(ACCESS_TOKEN_KEY);
  uni.removeStorageSync(REFRESH_TOKEN_KEY);
  uni.removeStorageSync(USER_INFO_KEY);
}

// 方法说明：isLoggedIn —— is Logged 内
export function isLoggedIn() {
  return !!getAccessToken();
}
