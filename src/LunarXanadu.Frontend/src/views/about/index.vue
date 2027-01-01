<!--
  关于页面（about/index.vue）
  业务定位：以只读方式展示 LunarXanadu 通用权限开发框架的项目概况、技术栈、已交付能力清单与许可证说明。
  页面内容：顶部为项目元信息描述列表，中部按 V3/V2 分组列出功能交付项与设计原则，底部说明第三方依赖许可证策略。
  交互流程：本页为纯静态展示页，无接口请求与用户操作，数据全部来自脚本内定义的常量数组。
-->
<template>
  <div>
    <!-- 项目概况区：展示框架版本、前后端技术栈、认证与授权模型等基础信息 -->
    <a-card title="LunarXanadu 通用权限开发框架" class="page-card">
      <a-descriptions :column="isMobile ? 1 : 2" bordered>
        <a-descriptions-item label="项目名称">LunarXanadu</a-descriptions-item>
        <a-descriptions-item label="当前版本">5.6.0（V5 企业级：菜单按权限与组织/系统设置/消息与通知/业务模块/开发与扩展分组，LDAP、企业通讯录、数据库视图、APIJSON、PDF 与插件包）</a-descriptions-item>
        <a-descriptions-item label="后端技术栈">.NET 10 + ASP.NET Core + SignalR + SqlSugar + SQLite + MiniExcel + StackExchange.Redis</a-descriptions-item>
        <a-descriptions-item label="前端技术栈">Vue 3 + Ant Design Vue + Vite + JavaScript + @microsoft/signalr</a-descriptions-item>
        <a-descriptions-item label="认证方式">JWT Access Token + Refresh Token + 会话级撤销</a-descriptions-item>
        <a-descriptions-item label="授权模型">RBAC（用户-角色-菜单/按钮权限 + 数据权限）</a-descriptions-item>
        <a-descriptions-item label="项目许可证">MIT</a-descriptions-item>
        <a-descriptions-item label="文档目录">docs/</a-descriptions-item>
      </a-descriptions>
    </a-card>

    <!-- V3 能力清单：展示实时通信、运维监控、安全与生态集成等已交付特性 -->
    <a-card title="V3 已交付能力（实时通信 + 系统运维）" class="page-card">
      <a-list :data-source="v3Features" size="small">
        <template #renderItem="{ item }">
          <a-list-item>{{ item }}</a-list-item>
        </template>
      </a-list>
    </a-card>

    <!-- V2 能力清单：展示数据库迁移、账号安全、文件与代码生成等平台增强能力 -->
    <a-card title="V2 已交付能力" class="page-card">
      <a-list :data-source="v2Features" size="small">
        <template #renderItem="{ item }">
          <a-list-item>{{ item }}</a-list-item>
        </template>
      </a-list>
    </a-card>

    <!-- 设计原则：说明分层架构、许可证控制、默认安全与可观测性约定 -->
    <a-card title="设计原则" class="page-card">
      <a-list :data-source="principles" size="small">
        <template #renderItem="{ item }">
          <a-list-item>{{ item }}</a-list-item>
        </template>
      </a-list>
    </a-card>

    <!-- 许可证说明区：强调项目仅使用 MIT/Apache-2.0/BSD/ISC 等宽松开源许可证依赖 -->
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
// 本页除手机端描述列表列数切换外不包含其他响应式逻辑，主要维护三组静态说明文案供模板列表渲染。
import { useIsMobile } from '../../composables/useResponsive';

// 是否手机视口（≤768px）：项目概况描述列表在手机端改为单列，避免两列文字挤在一起。
const isMobile = useIsMobile();

// V3 版本已交付能力清单：覆盖实时通知、定时任务、审批流、开放平台、多租户等企业级功能。
const v3Features = [
  '公告管理：草稿、编辑、发布、关闭、删除，支持置顶与类型筛选',
  '站内消息：个人消息列表、未读计数、标记已读、全部已读、定向发送',
  'SignalR 实时通知：公告发布与站内消息实时推送，顶栏消息抽屉与未读数徽标',
  '在线用户与强制下线：会话列表、强制下线实时通知，撤销令牌并立即使访问令牌失效',
  '定时任务：Cron 调度、暂停/恢复、立即执行、执行日志',
  '后台任务队列：持久化状态、异步执行、失败重试、取消与处理器扩展',
  '服务监控：CPU、内存、磁盘、进程与运行时信息',
  '敏感词管理：词库 CRUD、文本检测与公告/消息内容校验',
  '小工具集：Base64、URL 编解码、哈希、UUID 与雪花 ID',
  '进程内事件总线：领域事件持久化与订阅分发，覆盖登录、公告、消息、任务与邮件事件',
  '邮件发送：SMTP/日志模拟双模式、发送记录与页面发送/查询',
  '邮件模板：模板 CRUD、变量占位符渲染与按模板发送测试',
  'IP 归属地：自研 CIDR 网段库、IP 查询、内置私有/回环网段，并展示在线用户归属地',
  '页面水印：按系统配置开启，叠加当前用户与自定义水印文本',
  '日志归档：登录/操作日志按天归档为 JSON 文件、支持列表与下载',
  '数据备份恢复：SQLite 在线备份、下载、删除与恢复',
  '平台扩展：租户与套餐管理、内置插件自动发现与启停、对象存储/MQ/ES 集成配置中心',
  '对象存储：IFileStorageProvider 抽象，本地磁盘与 MinIO（S3 兼容）上传/下载/删除',
  '短信发送：Log 模拟 / HTTP 短信网关适配、发送日志与前端发送页面',
  'TOTP 双因素认证：密钥生成、otpauth URI、启用/关闭与登录动态验证码校验',
  '第三方登录：GitHub/Gitee OAuth2 授权码流程',
  '钉钉/企业微信机器人通知：Log 模拟 / Webhook 真实调用、钉钉加签',
  '审批流：可视化流程设计器、或签/会签/比例通过、条件分支与自动跳过、转交/加签、抄送与站内消息通知',
  '在线表单：字段构建器（文本/多行/数字/下拉/日期/开关）、动态填写、数据查看/编辑/删除/CSV 导出',
  '国密小工具：SM2 密钥对/签名验签/加解密、SM3 摘要与 SM4 ECB/CBC 加解密',
  '微信生态与支付宝：小程序登录（Mock/Real code2session）、公众号签名校验、微信支付 V3 与支付宝 RSA2 下单/退款/回调',
  'MQTT 适配：自研 MQTT 3.1.1 发布/订阅（Log 模拟与 Real Broker 后台消费）',
  '打印模板：HTML 模板与 {{变量}} 渲染、浏览器打印/另存为 PDF',
  '生态集成：金蝶 K3Cloud WebAPI 适配、ReZero 报表集成与 Mock 内置报表',
  '数据大屏：运营指标、ECharts 登录趋势与 GoView 大屏 URL 嵌入',
  '开放平台：API Key 管理、HMAC-SHA256 签名鉴权、时间窗口与 Nonce 防重放、/api/open 开放接口',
  '插件市场：目录浏览、安装/升级/卸载、版本历史与内置插件版本同步',
  '安全与性能：CSV 公式注入防护、Swagger 生产环境默认关闭、安全响应头增强、安全基线扫描脚本与 HTTP 压测脚本',
  '移动端适配：手机端抽屉菜单、顶栏精简、弹窗/表格/筛选栏响应式布局与移动端 E2E 验证',
  '独立库多租户：按租户初始化独立 SQLite 数据库（完整迁移与种子）、独立登录/刷新与会话隔离，共享库与独立库双模式',
  '水平分表：领域事件按月分表 sys_domain_event_yyyyMM，自动建表与跨分表合并分页查询，RabbitMQ/MQTT 消费统一写入',
  '移动端：uni-app Vue3 工程 mobile/（登录、工作台、公告、个人中心），校验脚本纳入全量回归',
  '安全合规：19 项安全基线扫描、OWASP Top 10 对照与渗透测试自测报告 docs/12',
  '租户套餐菜单权限：按租户套餐 menu_ids 过滤菜单树与权限码，套餐/租户变更实时失效权限缓存',
  '接口脱敏与密码策略：用户列表/导出与短信日志手机号邮箱脱敏；密码过期天数配置与登录过期提示改密',
  '扫码登录：登录页生成二维码、已登录用户确认、轮询换取 JWT（前端与移动端确认页）',
  '短信厂商适配：阿里云短信（RPC HMAC-SHA1 签名）与腾讯云短信（TC3-HMAC-SHA256）真实协议实现',
  'LDAP / AD 登录：真实 LDAPv3 Bind/Search（System.DirectoryServices.Protocols），支持自动创建本地用户',
  '企业通讯录：钉钉、企业微信真实通讯录接口拉取与本地机构/用户同步',
  '数据库视图：SQL 安全校验、真实 CREATE VIEW / 预览（最多 100 行）/ 更新与删除',
  'APIJSON 查询：白名单表与字段、参数化过滤、排序分页、字段脱敏',
  '拖拽式表单设计器：组件库拖入/点击添加、画布拖拽排序、字段属性面板',
  '服务端 PDF：PDFsharp 6.1.1 + 中文字体解析器，打印模板 HTML 转 PDF 下载',
  '真实插件包机制：ZIP（plugin.json + DLL）上传安装、AssemblyLoadContext 加载/卸载、启停与动作调用',
  '接口文档切换为 Swagger UI，数据库迁移 V003-V013 与菜单权限幂等补齐',
];

// V2 版本已交付能力清单：覆盖迁移脚本、账号安全增强、Excel 导入导出与代码生成器等基础能力。
const v2Features = [
  '数据库迁移脚本体系（V001、V002）与迁移历史校验',
  '账号安全增强：修改密码、密码策略、登录失败锁定、图形验证码、接口限流、安全响应头',
  '职位管理、用户职位与数据权限（角色数据范围 + 查询过滤）',
  '文件管理：本地存储、上传、下载、列表、删除',
  '用户 Excel 导出导入（成功/失败明细）',
  '通用缓存抽象（内存 / Redis）、HttpClient 远程请求封装、雪花 ID、对象映射封装',
  '代码生成器：单表生成后端 + 前端 + 菜单 SQL，支持预览与历史记录',
  '前端主题设置（暗色模式、主题色、紧凑模式）与中英文多语言基础框架',
];

// 项目设计原则清单：用于向使用者说明架构分层、许可证策略、安全基线与分阶段交付思路。
const principles = [
  '代码结构清晰：Core / Application / Infrastructure / Api 四层分离',
  '许可证可控：只选择宽松开源许可证依赖',
  '安全默认：密码 PBKDF2 哈希，后端强制权限校验，操作日志审计',
  '分阶段交付：V1 核心权限后台、V2 平台增强、V3 实时通信与运维能力已交付',
  '可观测：TraceId 贯穿请求，统一响应与异常处理',
];
</script>
