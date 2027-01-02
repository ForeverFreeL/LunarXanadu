/**
 * 文件说明：src/LunarXanadu.Frontend/src/router/index.js
 * 模块职责：前端路由配置与全局导航守卫，支撑登录鉴权、动态菜单路由注册与页面标题元数据。
 * 主要功能：
 * - 定义无需登录即可访问的静态路由：登录页、OAuth 回调、扫码确认、404 与兜底 CatchAll；
 * - 根路由 / 挂载 BasicLayout 并重定向到 /dashboard，其子路由由后端菜单动态生成；
 * - installDynamicRoutes 将用户菜单中 type === 2 的菜单项映射为 ../views 下的页面组件并注册为 Root 子路由；
 * - beforeEach 守卫：放行白名单页面、已登录访问登录页时跳转首页、未登录时携带 redirect 跳转登录页，
 *   首次进入受保护页面时拉取用户上下文与菜单并注册动态路由，失败则清理登录态并跳转登录。
 */
import { createRouter, createWebHistory } from 'vue-router';
import { useUserStore } from '../stores/user';
import { setMenuSoftDelete } from '../utils/menuDeleteMode';

// 预扫描 views 目录下全部页面组件，构建“组件路径 -> 懒加载函数”映射，供动态路由按后端菜单的 component 字段解析组件。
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
    // 受保护页面统一挂载在基础布局下，子路由为空数组，运行时由 installDynamicRoutes 动态追加。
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
    path: '/doc/share/:code',
    name: 'DocPublicShare',
    component: () => import('../views/doc/share/index.vue'),
    meta: { title: '文档分享' },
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

// 创建基于 HTML5 History 的路由实例，使用常规无 # 路径。
const router = createRouter({
  history: createWebHistory(),
  routes,
});

/**
 * 将菜单树拍平为可访问页面的菜单列表。
 * 仅收集 type === 2（菜单型，而非目录/按钮）的节点，但仍会递归进入所有子节点，保证嵌套菜单不遗漏。
 * @param {Array} menus 菜单树
 * @param {Array} [result=[]] 收集结果数组
 * @returns {Array} 拍平后的菜单型节点列表
 */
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

/**
 * 将后端菜单配置的 component 字符串（如 'dashboard/index'）解析为 views 目录下已注册的懒加载组件函数。
 * 参数为空或对应文件不存在时返回 null，由调用方跳过该菜单并输出警告。
 * @param {string} component 相对 views 目录、不带 .vue 后缀的组件路径
 * @returns {Function|null} 懒加载组件函数或 null
 */
function resolveView(component) {
  if (!component) {
    return null;
  }
  const key = `../views/${component}.vue`;
  return viewModules[key] || null;
}

/**
 * 根据后端返回的菜单树动态注册业务路由。
 * 原理：遍历可访问菜单，解析其前端组件后以 Root（BasicLayout）为父路由调用 router.addRoute 追加子路由；
 * 路由 name 使用 Menu_<菜单ID> 保证唯一，meta 携带标题、图标、keepAlive、softDelete 与权限码供布局和鉴权使用。
 * 容错：缺少 path 的菜单直接跳过；后端配置了不存在的前端组件时输出警告并跳过，不影响其他菜单加载。
 * @param {Array} menus 后端下发的菜单树
 */
export function installDynamicRoutes(menus) {
  // 在线表单运行时页面组件：页面菜单关联在线表单时统一使用该组件并携带 formDefId 打开对应表单内容
  const onlineFormRuntime = resolveView('system/form/runtime/index');
  for (const menu of flattenMenus(menus)) {
    if (!menu.path) {
      continue;
    }
    const isFormBound = !!menu.formDefId && onlineFormRuntime;
    const component = isFormBound ? onlineFormRuntime : resolveView(menu.component);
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
        // 记录菜单主键，供通用数据表格打印弹窗按当前菜单加载已绑定的打印模板
        menuId: menu.id,
        title: menu.name,
        icon: menu.icon,
        keepAlive: menu.keepAlive,
        // 页面选项“是否软删除”：供业务页面判断删除数据时是否采用标记删除
        softDelete: !!menu.softDelete,
        permissionCode: menu.permissionCode,
        // 菜单关联的在线表单主键：存在时路由组件为在线表单运行时页面
        formDefId: menu.formDefId || null,
      },
    });
  }
}

/**
 * 全局前置守卫：控制页面访问权限与动态路由初始化时机。
 * 分支说明：
 * 1. /oauth/callback 与 /qr-confirm 为第三方登录/扫码确认落地页，始终放行；
 * 2. 已登录访问 /login 时重定向到首页 '/'，未登录则正常进入登录页；
 * 3. 未登录访问其他页面：仅显式 /404 放行，其余携带当前完整路径的 redirect 跳转登录页
 *    （此时动态路由尚未注册，深层路径会暂匹配 CatchAll，不能因此误判为 404）；
 * 4. 已登录但动态路由未加载：拉取用户上下文并注册动态路由，随后以 replace 方式重新进入目标路由，
 *    使新注册路由生效；加载失败则清理本地认证并跳转登录页；
 * 5. 其余情况（路由已就绪）直接放行。
 */
router.beforeEach(async (to) => {
  const userStore = useUserStore();
  const isLogin = to.path === '/login';
  const isExplicit404 = to.path === '/404';

  if (to.path === '/oauth/callback' || to.path === '/qr-confirm' || to.path.startsWith('/doc/share/')) {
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
      // 外部登录（如微信 Mock、OAuth）自动注册的新用户可能尚未分配角色/菜单；
      // 此时不能直接进入动态路由注册流程，否则会落到 404 且因令牌仍在而无法回到登录页。
      if (!userStore.hasPageMenu) {
        await userStore.logout();
        return { path: '/login', query: { reason: 'no-menu' } };
      }
      installDynamicRoutes(userStore.menus);
      // 重新导航到原目标地址，触发路由器按刚注册的动态路由重新匹配组件。
      return { path: to.path, query: to.query, hash: to.hash, replace: true };
    } catch {
      userStore.clearAuth();
      return { path: '/login', query: { redirect: to.fullPath } };
    }
  }

  return true;
});

// 路由完成后把当前菜单的软删除开关同步给请求层，后续 DELETE 请求据此携带 X-Menu-Soft-Delete 请求头。
router.afterEach((to) => {
  setMenuSoftDelete(!!to.meta?.softDelete);
});

// 默认导出路由实例，供 main.js 注册到应用。
export default router;
