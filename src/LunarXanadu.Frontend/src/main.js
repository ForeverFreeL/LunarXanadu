/**
 * 文件说明：src/LunarXanadu.Frontend/src/main.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import { createApp } from 'vue';
import { createPinia } from 'pinia';
import Antd from 'ant-design-vue';
import 'ant-design-vue/dist/reset.css';
import VxeUIBase from 'vxe-pc-ui';
import 'vxe-pc-ui/lib/style.css';
import VxeUITable from 'vxe-table';
import 'vxe-table/lib/style.css';
import dayjs from 'dayjs';
import 'dayjs/locale/zh-cn';
import App from './App.vue';
import router from './router';
import './assets/style.css';

dayjs.locale('zh-cn');

// 初始化组件/模块：app —— 应用
const app = createApp(App);
app.use(createPinia());
app.use(router);
app.use(Antd);
app.use(VxeUIBase);
app.use(VxeUITable);
app.mount('#app');
