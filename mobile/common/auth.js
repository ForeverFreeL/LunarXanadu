const ACCESS_TOKEN_KEY = 'lunarxanadu_access_token';
const REFRESH_TOKEN_KEY = 'lunarxanadu_refresh_token';
const TENANT_ID_KEY = 'lunarxanadu_tenant_id';
const USER_INFO_KEY = 'lunarxanadu_mobile_user';

export function getAccessToken() {
  return uni.getStorageSync(ACCESS_TOKEN_KEY) || '';
}

export function getRefreshToken() {
  return uni.getStorageSync(REFRESH_TOKEN_KEY) || '';
}

export function getTenantId() {
  return uni.getStorageSync(TENANT_ID_KEY) || '';
}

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

export function setUserInfo(info) {
  uni.setStorageSync(USER_INFO_KEY, info || {});
}

export function getUserInfo() {
  return uni.getStorageSync(USER_INFO_KEY) || null;
}

export function clearAuth() {
  uni.removeStorageSync(ACCESS_TOKEN_KEY);
  uni.removeStorageSync(REFRESH_TOKEN_KEY);
  uni.removeStorageSync(USER_INFO_KEY);
}

export function isLoggedIn() {
  return !!getAccessToken();
}
