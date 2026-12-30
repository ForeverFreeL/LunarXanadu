/**
 * 文件说明：mobile/main.js
 * 功能概述：uni-app 移动端页面与公共请求封装。
 */
import App from './App';
import { createSSRApp } from 'vue';

// 方法说明：createApp —— 创建应用
export function createApp() {
  const app = createSSRApp(App);
  return { app };
}
