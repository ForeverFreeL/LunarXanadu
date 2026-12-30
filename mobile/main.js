/**
 * mobile/main.js —— uni-app 移动端应用入口文件。
 *
 * 职责：创建 Vue 3 应用实例并交由 uni-app 各端运行时挂载，是移动端打包编译的起点。
 * 采用 createSSRApp 工厂形式返回 { app }，这是 uni-app Vue 3 项目约定的入口写法，
 * 便于编译到 H5、小程序、App 等不同平台时由各端运行时接管挂载流程。
 *
 * 当前未在此注册全局组件、插件、pinia store 或全局守卫：
 * 登录态保存在本地存储中，由页面 onShow 守卫与 common/request.js 的 401 处理共同维护。
 */
import App from './App';
import { createSSRApp } from 'vue';

/**
 * 创建并返回应用实例。
 * 各端运行时调用该工厂函数获取 app 实例后自行完成挂载；
 * 如果后续需要挂载全局插件或全局状态，应在这里通过 app.use(...) / app.provide(...) 注册。
 */
export function createApp() {
  const app = createSSRApp(App);
  return { app };
}
