/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/menuDeleteMode.js
 * 模块职责：保存当前路由菜单的“软删除”开关，供 http 请求拦截器在 DELETE 请求中携带 X-Menu-Soft-Delete 请求头。
 * 数据流向：router.afterEach 写入当前路由 meta.softDelete -> http.js 读取并附加请求头 -> 后端 DeleteModeMiddleware 解析。
 */

// 当前页面菜单是否开启软删除；默认 false（关闭时业务数据执行真删除）
let currentSoftDelete = false;

/**
 * 更新当前路由菜单的软删除模式。
 * @param {boolean} enabled 是否开启软删除
 */
export function setMenuSoftDelete(enabled) {
  currentSoftDelete = !!enabled;
}

/**
 * 读取当前路由菜单的软删除模式。
 * @returns {boolean} true=逻辑删除，false=物理删除
 */
export function getMenuSoftDelete() {
  return currentSoftDelete;
}
