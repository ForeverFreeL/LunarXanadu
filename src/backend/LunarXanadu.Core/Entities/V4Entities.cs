// ------------------------------------------------------------
// 文件说明：核心实体——V4 安全与通知扩展数据表模型（短信发送日志、第三方 OAuth 绑定、用户 TOTP 两步验证）。
// 主要职责：记录短信网关发送审计、维护第三方登录身份与本地用户的绑定关系、保存用户 TOTP 密钥与两步验证启用状态；均继承租户级 EntityBase 并支持软删除。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 短信发送日志（sys_sms_log）。记录每次短信发送的手机号、模板编码、最终内容、提供方模式与发送结果；发送前先落库失败态记录，按配置模式选择 log、http、aliyun 或 tencent 执行后回写状态，失败保留错误信息并抛出业务异常。
/// </summary>
[SugarTable("sys_sms_log")]
public class SysSmsLog : EntityBase
{
    /// <summary>
    /// 接收手机号（仅校验 6 到 20 位数字），最长 32 字符；列表展示时可按脱敏配置掩码显示。
    /// </summary>
    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = false)]
    public string Phone { get; set; } = string.Empty;
    /// <summary>
    /// 短信模板编码（可选）；阿里云和腾讯云模式可覆盖配置的默认模板 ID，HTTP 网关模式原样传递，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "template_code", Length = 64, IsNullable = true)]
    public string? TemplateCode { get; set; }
    /// <summary>
    /// 实际发送的短信文本（包含配置的短信签名前缀，最长 512 字符），发送失败时仍保留用于审计。
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 512, IsNullable = false)]
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// 发送提供方与模式，小写取值：log 仅记录不真实发送、http 调用自定义 HTTP 短信网关、aliyun 阿里云短信、tencent 腾讯云短信；由配置 Sms:Mode 归一化得到。
    /// </summary>
    [SugarColumn(ColumnName = "provider", Length = 32, IsNullable = false)]
    public string Provider { get; set; } = "log";
    /// <summary>
    /// 发送结果：1 发送成功（log 模式也记为成功），0 发送失败（新建初始状态为 0，失败时保持 0 并写入 Error）。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }
    /// <summary>
    /// 发送失败时的异常消息（截断到 1000 字符）；成功时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 1000, IsNullable = true)]
    public string? Error { get; set; }
    /// <summary>
    /// 发送成功的时间；发送失败或尚未完成发送时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "sent_time", IsNullable = true)]
    public DateTime? SentTime { get; set; }
}

/// <summary>
/// 第三方 OAuth 登录绑定（sys_oauth_user）。记录第三方提供方用户标识（OpenId）与本地用户的对应关系；首次 OAuth 登录且不存在绑定时自动创建本地用户并写入绑定，后续按 Provider 加 OpenId 复用已有绑定。
/// </summary>
[SugarTable("sys_oauth_user")]
public class SysOAuthUser : EntityBase
{
    /// <summary>
    /// 第三方 OAuth 提供方名称，统一转为小写（如 gitee、github 等，对应 OAuth:Providers 配置节键名）。
    /// </summary>
    [SugarColumn(ColumnName = "provider", Length = 32, IsNullable = false)]
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// 第三方提供方返回的用户唯一标识（字符串或数字的原始文本）；与 Provider 组合用于查找本地绑定用户。
    /// </summary>
    [SugarColumn(ColumnName = "open_id", Length = 128, IsNullable = false)]
    public string OpenId { get; set; } = string.Empty;
    /// <summary>
    /// 绑定的本地用户主键（SysUser.Id）；自动注册场景下指向新创建的默认租户用户。
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }
    /// <summary>
    /// 第三方返回的昵称或登录名，用于首次注册时填充本地用户姓名，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "nickname", Length = 128, IsNullable = true)]
    public string? Nickname { get; set; }
    /// <summary>
    /// 第三方返回的头像地址，用于首次注册时填充本地用户头像，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "avatar", Length = 512, IsNullable = true)]
    public string? Avatar { get; set; }
}

/// <summary>
/// 用户 TOTP 两步验证配置（sys_user_totp）。每个用户最多一条有效配置，保存 Base32 编码的共享密钥与启用状态；启用后校验 6 位动态码（SHA1、30 秒步长，允许前后各 1 个时间窗）。
/// </summary>
[SugarTable("sys_user_totp")]
public class SysUserTotp : EntityBase
{
    /// <summary>
    /// 所属用户主键（SysUser.Id），业务上按用户唯一查询（数据库未强制唯一索引）。
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }
    /// <summary>
    /// TOTP 共享密钥，Base32 编码字符串（初始化时使用 20 字节随机数生成），用于生成 otpauth 链接和校验动态验证码；重新 Setup 会覆盖旧密钥并保持未启用状态。
    /// </summary>
    [SugarColumn(ColumnName = "secret", Length = 128, IsNullable = false)]
    public string Secret { get; set; } = string.Empty;
    /// <summary>
    /// 两步验证是否已启用：true 表示验证码校验已生效；Setup 生成密钥后为 false，需输入正确动态码调用启用接口后才置为 true，禁用后回到 false。
    /// </summary>
    [SugarColumn(ColumnName = "enabled", IsNullable = false)]
    public bool Enabled { get; set; }
}
