# LunarXanadu 移动端（uni-app Vue3）

基于 uni-app（Vue 3）的 LunarXanadu 移动端工程，提供登录、工作台概览、公告列表与个人中心，适配 H5、微信小程序与 App 构建。

## 目录结构

```text
mobile/
├─ App.vue                 # 应用入口与全局样式
├─ main.js                 # createSSRApp 入口
├─ manifest.json           # 应用配置（名称、版本、平台配置）
├─ pages.json              # 页面路由与导航栏配置
├─ config.js               # 后端 API 地址（按环境修改）
├─ common/
│  ├─ auth.js              # Token / 租户 ID 本地存储
│  └─ request.js           # uni.request 统一封装（JWT、X-Tenant-Id、401 跳转）
└─ pages/
   ├─ index/index.vue      # 工作台：统计概览、最近登录、快捷入口
   ├─ login/index.vue      # 登录（账号所属租户由后端自动解析，无需用户选择租户）
   ├─ notices/index.vue    # 公告列表（搜索、下拉刷新）
   └─ profile/index.vue    # 个人中心（资料、权限数量、退出登录）
```

## 运行方式

### 方式一：HBuilderX（推荐）

1. 使用 HBuilderX 3.9+ 导入 `mobile` 目录（uni-app Vue3 项目）。
2. 修改 `config.js` 中 `API_BASE_URL` 为可访问的后端地址（默认 `http://localhost:5080`）。
3. 运行到浏览器（H5）、微信开发者工具或真机/模拟器。

### 方式二：uni-app CLI

按 uni-app 官方文档创建同版本 CLI 工程后，将本目录源码复制到 `src/` 下并配置 `manifest.json` 的 `appid`（或在 HBuilderX 中重新获取）。

## 接口对接

- 登录：`POST /api/auth/login`（无需选择租户，后端按账号+密码自动解析所属租户并在结果中返回 `tenantId`；兼容显式 `X-Tenant-Id` 请求头）
- 个人资料：`GET /api/auth/profile`
- 工作台统计：`GET /api/dashboard/summary`
- 公告列表：`GET /api/system/notices`
- 退出登录：`POST /api/auth/logout`

请求封装自动携带 `Authorization: Bearer <accessToken>`，并持久化 Refresh Token 与租户 ID（`X-Tenant-Id`）。

## 结构校验

仓库提供 `scripts/check-mobile-project.cjs`，校验工程文件、`pages.json`/`manifest.json` 合法性、页面文件存在性与关键接口对接：

```powershell
node scripts/check-mobile-project.cjs
```

该校验已接入 `scripts/full-regression.ps1`。
