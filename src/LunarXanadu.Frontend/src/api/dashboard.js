/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/dashboard.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import http from './http';

// 方法说明：getDashboardSummary —— 获取仪表盘汇总
export const getDashboardSummary = () => http.get('/dashboard/summary');
