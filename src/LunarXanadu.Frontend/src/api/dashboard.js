/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/dashboard.js
 * 模块职责：工作台首页仪表盘接口封装（对应后端 DashboardController）。
 * 主要功能：一次性拉取首页汇总统计数据（用户、任务、消息/公告等概览卡片与图表数据）。
 */
import http from './http';

/**
 * 获取工作台仪表盘汇总数据，供首页概览卡片与统计图表渲染。
 * @returns {Promise<object>} 仪表盘汇总统计对象
 */
export const getDashboardSummary = () => http.get('/dashboard/summary');
