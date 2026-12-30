import axios from 'axios';
import { message } from 'ant-design-vue';

const baseURL = import.meta.env.VITE_API_BASE_URL || '/api';
export const ACCESS_TOKEN_KEY = 'lunarxanadu_access_token';
export const REFRESH_TOKEN_KEY = 'lunarxanadu_refresh_token';
export const TENANT_ID_KEY = 'lunarxanadu_tenant_id';

const http = axios.create({ baseURL, timeout: 20000 });
const refreshClient = axios.create({ baseURL, timeout: 20000 });

let refreshPromise = null;

export function clearAuthStorage() {
  localStorage.removeItem(ACCESS_TOKEN_KEY);
  localStorage.removeItem(REFRESH_TOKEN_KEY);
}

function saveTokens(accessToken, refreshToken) {
  localStorage.setItem(ACCESS_TOKEN_KEY, accessToken || '');
  if (refreshToken) {
    localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
  }
}

function redirectToLogin() {
  if (window.location.pathname === '/login') {
    return;
  }
  const redirect = encodeURIComponent(window.location.pathname + window.location.search);
  window.location.href = `/login?redirect=${redirect}`;
}

async function refreshAccessToken() {
  const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY);
  if (!refreshToken) {
    return null;
  }

  if (!refreshPromise) {
    const refreshTenantId = localStorage.getItem(TENANT_ID_KEY);
    refreshPromise = refreshClient
      .post('/auth/refresh', { refreshToken }, refreshTenantId ? { headers: { 'X-Tenant-Id': refreshTenantId } } : undefined)
      .then((response) => {
        const body = response.data;
        if (body?.code === 200 && body.data?.accessToken) {
          saveTokens(body.data.accessToken, body.data.refreshToken);
          return body.data.accessToken;
        }
        return null;
      })
      .catch(() => null)
      .finally(() => {
        refreshPromise = null;
      });
  }

  return refreshPromise;
}

http.interceptors.request.use((config) => {
  const token = localStorage.getItem(ACCESS_TOKEN_KEY);
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  const tenantId = localStorage.getItem(TENANT_ID_KEY);
  if (token && tenantId) {
    config.headers['X-Tenant-Id'] = tenantId;
  }
  return config;
});

http.interceptors.response.use(
  (response) => {
    const body = response.data;
    if (body && typeof body === 'object' && 'code' in body) {
      if (body.code === 200) {
        return body.data;
      }
      const error = new Error(body.message || '请求失败');
      error.code = body.code;
      message.error(body.message || '请求失败');
      return Promise.reject(error);
    }
    return body;
  },
  async (error) => {
    const { response, config } = error;
    const status = response?.status;
    const body = response?.data;
    const isAuthRequest = config?.url?.includes('/auth/login') || config?.url?.includes('/auth/refresh');

    if (status === 401 && config && !config._retry && !isAuthRequest) {
      config._retry = true;
      const accessToken = await refreshAccessToken();
      if (accessToken) {
        config.headers = config.headers || {};
        config.headers.Authorization = `Bearer ${accessToken}`;
        return http(config);
      }
      clearAuthStorage();
      redirectToLogin();
      return Promise.reject(error);
    }

    if (status === 401 && !isAuthRequest) {
      clearAuthStorage();
      redirectToLogin();
    }

    const msg = body?.message || (status ? `请求失败（${status}）` : '网络异常，请检查后端服务是否启动');
    if (!config?.skipErrorMessage) {
      message.error(msg);
    }
    const normalized = new Error(msg);
    normalized.status = status;
    normalized.code = body?.code;
    return Promise.reject(normalized);
  },
);

export default http;
