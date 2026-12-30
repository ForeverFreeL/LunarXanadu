/**
 * 文件说明：src/LunarXanadu.Frontend/src/main.js
 * 模块职责：前端应用入口，负责创建 Vue 应用实例并装配全局依赖。
 * 主要功能：
 * - 引入 Ant Design Vue、vxe-pc-ui/vxe-table 组件库及其样式；
 * - 注册 vxe 官方 XLSX 导入导出插件并注入 ExcelJS，使所有业务表格工具栏支持 xlsx 文件；
 * - 全局注册数据表格封装组件 AppDataTable，统一承载 vxe-grid 工具栏、导入导出、打印与放大能力；
 * - 初始化 dayjs 中文语言环境（列表与消息时间格式化依赖）；
 * - 注册 Pinia 状态仓库、Vue Router 动态路由、Ant Design 与 vxe 表格组件；
 * - 将根组件 App 挂载到 index.html 的 #app 节点。
 */
import { createApp } from 'vue';
import { createPinia } from 'pinia';
import Antd from 'ant-design-vue';
import 'ant-design-vue/dist/reset.css';
import VxeUIBase from 'vxe-pc-ui';
import 'vxe-pc-ui/lib/style.css';
import { VxeUI } from '@vxe-ui/core';
import VxeUITable from 'vxe-table';
import 'vxe-table/lib/style.css';
import VxeUIPluginExportXLSX from '@vxe-ui/plugin-export-xlsx';
import ExcelJS from 'exceljs';
import dayjs from 'dayjs';
import 'dayjs/locale/zh-cn';
import App from './App.vue';
import AppDataTable from './components/AppDataTable.vue';
import router from './router';
import './assets/style.css';

// 全局默认使用中文日期格式（如“星期”“月份”等 dayjs 本地化文本）。
dayjs.locale('zh-cn');

// 创建 Vue 应用实例。
const app = createApp(App);
// 注册 Pinia，使各页面/布局可访问 user/theme/locale/notification 等状态仓库。
app.use(createPinia());
// 注册路由（含登录鉴权与动态菜单路由守卫）。
app.use(router);
// 注册 Ant Design Vue 全量组件。
app.use(Antd);
// 注册 vxe 基础组件与表格组件，用于复杂数据表格场景。
app.use(VxeUIBase);
app.use(VxeUITable);
// 注册 XLSX 导入导出插件并注入 ExcelJS 实例，供 vxe 表格工具栏生成与解析 .xlsx 文件。
VxeUI.use(VxeUIPluginExportXLSX, { ExcelJS });
// 全局注册通用数据表格组件，使所有业务页面统一使用 vxe-grid 及内置工具栏能力。
app.component('AppDataTable', AppDataTable);
// 挂载到页面 #app 容器，启动应用。
app.mount('#app');
