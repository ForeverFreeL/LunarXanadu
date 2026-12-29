<template>
  <div>
    <a-card title="LunarXanadu 通用权限开发框架" class="page-card">
      <a-descriptions :column="2" bordered>
        <a-descriptions-item label="项目名称">LunarXanadu</a-descriptions-item>
        <a-descriptions-item label="当前版本">1.0.0（V1 核心权限后台）</a-descriptions-item>
        <a-descriptions-item label="后端技术栈">.NET 10 + ASP.NET Core + SqlSugar + SQLite</a-descriptions-item>
        <a-descriptions-item label="前端技术栈">Vue 3 + Ant Design Vue + Vite + JavaScript</a-descriptions-item>
        <a-descriptions-item label="认证方式">JWT Access Token + Refresh Token</a-descriptions-item>
        <a-descriptions-item label="授权模型">RBAC（用户-角色-菜单/按钮权限）</a-descriptions-item>
        <a-descriptions-item label="项目许可证">MIT</a-descriptions-item>
        <a-descriptions-item label="文档目录">docs/</a-descriptions-item>
      </a-descriptions>
    </a-card>

    <a-card title="设计原则" class="page-card">
      <a-list :data-source="principles" size="small">
        <template #renderItem="{ item }">
          <a-list-item>{{ item }}</a-list-item>
        </template>
      </a-list>
    </a-card>

    <a-card title="依赖许可证说明">
      <p>
        本项目完全自研，不引入 Furion、SixLabors.ImageSharp 等存在额外授权注意事项的依赖。
        所有第三方依赖均选择 MIT / Apache-2.0 / BSD / ISC 等宽松许可证，详见
        <code>docs/09-安全与许可证合规.md</code>。
      </p>
    </a-card>
  </div>
</template>

<script setup>
const principles = [
  '代码结构清晰：Core / Application / Infrastructure / Api 四层分离',
  '许可证可控：只选择宽松开源许可证依赖',
  '安全默认：密码 PBKDF2 哈希，后端强制权限校验，操作日志审计',
  '分阶段交付：先做好核心权限后台，再按文档规划扩展全量功能',
  '可观测：TraceId 贯穿请求，统一响应与异常处理',
];
</script>
