/**
 * 文件说明：src/LunarXanadu.Frontend/src/router/index.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import { createRouter, createWebHistory } from 'vue-router';
import { useUserStore } from '../stores/user';

const viewModules = import.meta.glob('../views/**/*.vue');

const routes = [
  {
    path: '/login',
    name: 'Login',
    component: () => import('../views/login/index.vue'),
    meta: { title: '登录' },
  },
  {
    path: '/',
    name: 'Root',
    component: () => import('../layouts/BasicLayout.vue'),
    redirect: '/dashboard',
    children: [],
  },
  {
    path: '/oauth/callback',
    name: 'OAuthCallback',
    component: () => import('../views/oauth/callback.vue'),
    meta: { title: '第三方登录' },
  },
  {
    path: '/qr-confirm',
    name: 'QrConfirm',
    component: () => import('../views/qr/confirm.vue'),
    meta: { title: '扫码登录确认' },
  },
  {
    path: '/404',
    name: 'NotFound',
    component: () => import('../views/error/404.vue'),
    meta: { title: '页面不存在' },
  },
  {
    // 初始占位，动态路由注册后优先匹配具体路径；未匹配的路径最终落到 404 页面。
    path: '/:pathMatch(.*)*',
    name: 'CatchAll',
    component: () => import('../views/error/404.vue'),
    meta: { title: '页面不存在' },
  },
];

// 初始化组件/模块：router —— router 的业务/交互处理
const router = createRouter({
  history: createWebHistory(),
  routes,
});

// 方法说明：flattenMenus —— flatten 菜单
function flattenMenus(menus, result = []) {
  for (const menu of menus || []) {
    if (menu.type === 2) {
      result.push(menu);
    }
    if (menu.children?.length) {
      flattenMenus(menu.children, result);
    }
  }
  return result;
}

// 方法说明：resolveView —— 解析视图
function resolveView(component) {
  if (!component) {
    return null;
  }
  const key = `../views/${component}.vue`;
  return viewModules[key] || null;
}

// 方法说明：installDynamicRoutes —— 安装 Dynamic Routes
export function installDynamicRoutes(menus) {
  for (const menu of flattenMenus(menus)) {
    if (!menu.path) {
      continue;
    }
    const component = resolveView(menu.component);
    if (!component) {
      // 后端配置了不存在的前端组件时跳过，不影响其他菜单加载。
      console.warn('[router] view component not found:', menu.component);
      continue;
    }
    router.addRoute('Root', {
      path: menu.path,
      name: `Menu_${menu.id}`,
      component,
      meta: {
        title: menu.name,
        icon: menu.icon,
        keepAlive: menu.keepAlive,
        permissionCode: menu.permissionCode,
      },
    });
  }
}

router.beforeEach(async (to) => {
  const userStore = useUserStore();
  const isLogin = to.path === '/login';
  const isExplicit404 = to.path === '/404';

  if (to.path === '/oauth/callback' || to.path === '/qr-confirm') {
    return true;
  }

  if (isLogin) {
    return userStore.accessToken ? '/' : true;
  }

  if (!userStore.accessToken) {
    // 未登录时，除显式 /404 外一律跳转登录。
    // 动态路由尚未注册时，/dashboard 等深层路径会暂时匹配 CatchAll，
    // 不能因此直接放行 404 页面。
    return isExplicit404 ? true : { path: '/login', query: { redirect: to.fullPath } };
  }

  if (!userStore.routesLoaded) {
    try {
      await userStore.loadUserContext();
      installDynamicRoutes(userStore.menus);
      return { path: to.path, query: to.query, hash: to.hash, replace: true };
    } catch {
      userStore.clearAuth();
      return { path: '/login', query: { redirect: to.fullPath } };
    }
  }

  return true;
});

// 默认导出：模块入口配置
export default router;
