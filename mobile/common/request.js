/**
 * 文件说明：mobile/common/request.js
 * 功能概述：uni-app 移动端页面与公共请求封装。
 */
import { API_BASE_URL } from '../config';
import { clearAuth, getAccessToken, getTenantId } from './auth';

/**
 * 统一请求封装：自动携带 JWT 与 X-Tenant-Id（独立库租户），401 时清理登录态并跳转登录页。
 */
export function request(options) {
  const { url, method = 'GET', data, header = {}, auth = true, showError = true } = options;
  return new Promise((resolve, reject) => {
    const headers = { 'Content-Type': 'application/json', ...header };
    if (auth) {
      const token = getAccessToken();
      if (token) {
        headers.Authorization = `Bearer ${token}`;
      }
      const tenantId = getTenantId();
      if (token && tenantId) {
        headers['X-Tenant-Id'] = tenantId;
      }
    }

    uni.request({
      url: `${API_BASE_URL}${url}`,
      method,
      data,
      header: headers,
      timeout: 20000,
      success: (response) => {
        const body = response.data;
        const status = response.statusCode;
        if (status === 401) {
          if (auth && !url.includes('/auth/login') && !url.includes('/auth/refresh')) {
            clearAuth();
            uni.reLaunch({ url: '/pages/login/index' });
          }
          if (showError) {
            uni.showToast({ title: (body && body.message) || '登录已失效', icon: 'none' });
          }
          reject({ status, message: (body && body.message) || '未登录或登录已失效' });
          return;
        }

        if (status >= 200 && status < 300 && body && typeof body === 'object' && 'code' in body) {
          if (body.code === 200) {
            resolve(body.data);
            return;
          }
          if (showError) {
            uni.showToast({ title: body.message || '请求失败', icon: 'none' });
          }
          reject({ status, code: body.code, message: body.message || '请求失败' });
          return;
        }

        const message = (body && body.message) || `请求失败（${status}）`;
        if (showError) {
          uni.showToast({ title: message, icon: 'none' });
        }
        reject({ status, message });
      },
      fail: (error) => {
        const message = '网络异常，请检查后端服务地址';
        if (showError) {
          uni.showToast({ title: message, icon: 'none' });
        }
        reject({ status: 0, message, error });
      },
    });
  });
}

// 方法说明：httpGet —— http 获取
export const httpGet = (url, data, options = {}) => request({ url, method: 'GET', data, ...options });
// 方法说明：httpPost —— httpPost 的业务/交互处理
export const httpPost = (url, data, options = {}) => request({ url, method: 'POST', data, ...options });
