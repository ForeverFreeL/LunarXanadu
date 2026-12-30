/**
 * mobile/common/auth.js —— 移动端登录态与本地用户资料存储模块。
 *
 * 职责：
 * 1. 以 uni-app 同步本地存储（getStorageSync/setStorageSync/removeStorageSync）持久化：
 *    - 访问令牌（Access Token，用于请求头 Authorization: Bearer xxx）；
 *    - 刷新令牌（Refresh Token，由登录接口返回并保存，当前移动端请求封装尚未实现自动刷新）；
 *    - 租户 ID（后端按账号自动解析返回的租户标识，用于请求头 X-Tenant-Id）；
 *    - 当前登录用户资料（供首页/个人中心先展示缓存再请求最新数据）。
 * 2. 向页面与请求封装提供读写、清理、登录态判断等纯函数接口。
 *
 * 关键约定：
 * - 所有 key 统一使用 lunarxanadu_ 前缀，避免与第三方 SDK 或宿主页面存储冲突；
 * - 访问令牌为空字符串表示未登录；isLoggedIn 只判断令牌是否存在，不解析过期时间，
 *   令牌过期后由后端返回 401，再由 request.js 清理登录态并跳转登录页；
 * - 移动端没有自动刷新令牌流程，refreshToken 仅作为后续扩展或其它端能力保留。
 */
const ACCESS_TOKEN_KEY = 'lunarxanadu_access_token';
const REFRESH_TOKEN_KEY = 'lunarxanadu_refresh_token';
const TENANT_ID_KEY = 'lunarxanadu_tenant_id';
const USER_INFO_KEY = 'lunarxanadu_mobile_user';

/**
 * 读取当前访问令牌。
 * 返回值：令牌字符串；从未登录或已被 clearAuth 清理时返回空字符串。
 * 副作用：只读本地存储，不发起网络请求，也不校验令牌是否过期。
 */
export function getAccessToken() {
  return uni.getStorageSync(ACCESS_TOKEN_KEY) || '';
}

/**
 * 读取刷新令牌。
 * 返回值：刷新令牌字符串；未保存时返回空字符串。
 * 当前 request.js 不会自动使用该令牌换取新访问令牌，此处提供读取能力供后续扩展。
 */
export function getRefreshToken() {
  return uni.getStorageSync(REFRESH_TOKEN_KEY) || '';
}

/**
 * 读取当前登录会话所属的租户 ID（字符串形式）。
 * 返回值：登录时写入的独立库租户 ID；未设置时返回空字符串，表示使用后端默认平台租户。
 * 用途：请求封装在携带访问令牌时把该值附加到 X-Tenant-Id 请求头；
 * 首页/个人中心用它展示当前租户标签。
 */
export function getTenantId() {
  return uni.getStorageSync(TENANT_ID_KEY) || '';
}

/**
 * 登录成功后写入登录态（由登录页调用）。
 * 参数：
 * - accessToken：后端签发的访问令牌，总是覆盖写入；传空时写入空串（等效于无令牌）；
 * - refreshToken：刷新令牌，仅传入非空值时才写入，传空时保留旧值不被清除；
 * - tenantId：后端按账号自动解析返回的账号所属租户 ID，非空时转成字符串保存，为空时移除本地租户记录；
 *   后续请求封装携带访问令牌时会把该值附加到 X-Tenant-Id 请求头，实现独立库租户数据路由。
 * 副作用：同步写入或移除本地存储，不触发任何请求。
 */
export function setAuth(accessToken, refreshToken, tenantId) {
  uni.setStorageSync(ACCESS_TOKEN_KEY, accessToken || '');
  if (refreshToken) {
    uni.setStorageSync(REFRESH_TOKEN_KEY, refreshToken);
  }
  if (tenantId) {
    uni.setStorageSync(TENANT_ID_KEY, String(tenantId));
  } else {
    uni.removeStorageSync(TENANT_ID_KEY);
  }
}

/**
 * 缓存当前用户资料（首页/个人中心/登录后展示用）。
 * 参数 info：用户资料对象；传空值时缓存为空对象 {}，保证读取方拿到的始终是对象。
 * 副作用：仅写本地存储，不校验字段结构。
 */
export function setUserInfo(info) {
  uni.setStorageSync(USER_INFO_KEY, info || {});
}

/**
 * 读取本地缓存的用户资料。
 * 返回值：缓存的用户资料对象；未缓存时返回 null，调用方需用 `|| {}` 或空值判断兜底。
 */
export function getUserInfo() {
  return uni.getStorageSync(USER_INFO_KEY) || null;
}

/**
 * 清理登录态（主动退出登录、接口 401 失效时调用）。
 * 行为：移除访问令牌、刷新令牌和缓存的用户资料；
 * 注意：租户 ID（lunarxanadu_tenant_id）不在此处移除，会继续保留在本地存储中，
 * 下次登录时由 setAuth 根据新登录填写的租户情况覆盖或清除。
 * 副作用：只清理本地存储，不调用后端退出接口，也不负责页面跳转。
 */
export function clearAuth() {
  uni.removeStorageSync(ACCESS_TOKEN_KEY);
  uni.removeStorageSync(REFRESH_TOKEN_KEY);
  uni.removeStorageSync(USER_INFO_KEY);
}

/**
 * 判断当前是否处于“已登录”状态。
 * 判定规则：本地存在非空访问令牌即视为已登录；不校验令牌有效期或刷新令牌。
 * 案例：令牌已过期但未清理时此处仍返回 true，随后接口请求返回 401，
 * 由 request.js 统一清理并跳转登录页。
 */
export function isLoggedIn() {
  return !!getAccessToken();
}
