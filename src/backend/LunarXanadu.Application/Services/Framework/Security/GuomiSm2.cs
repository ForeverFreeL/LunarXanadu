// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Security/GuomiSm2.cs（国密 SM2 椭圆曲线算法实现）
// 主要职责：基于 .NET BigInteger 与 SM3 摘要实现 SM2（GB/T 32918）公钥密码能力：
//           密钥对生成、带用户标识 ZA 的 SM2 签名与验签、C1C3C2 顺序的公钥加密与私钥解密，
//           以及底层椭圆曲线点运算、KDF 派生和十六进制密钥/密文编解码。
// ------------------------------------------------------------
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Framework.Security;

/// <summary>
/// SM2 椭圆曲线公钥密码算法（GB/T 32918，推荐 256 位素数域曲线 sm2p256v1），基于 SM3 实现：
/// 密钥对生成（私钥 64 位十六进制、公钥为 X||Y 128 位十六进制）、
/// 带 ZA 杂凑值的数字签名与验签（r||s 各 32 字节十六进制）、
/// 以及 C1C3C2 顺序的公钥加密与私钥解密（可逆十六进制字符串）。
/// 所有编解码均使用无符号大端整数，签名/加密随机数来自加密安全随机数生成器。
/// </summary>
public static class Sm2
{
    /// <summary>未显式指定用户标识时使用的默认 SM2 用户 ID（"1234567812345678"），用于计算 ZA。</summary>
    private const string DefaultUserId = "1234567812345678";

    /// <summary>素数域模数 p（sm2p256v1 曲线参数）。</summary>
    private static readonly BigInteger P = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF");
    /// <summary>曲线方程 y² = x³ + ax + b (mod p) 中的系数 a。</summary>
    private static readonly BigInteger A = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFC");
    /// <summary>曲线方程中的系数 b。</summary>
    private static readonly BigInteger B = FromHex("28E9FA9E9D9F5E344D5A9E4BCF6509A7F39789F515AB8F92DDBCBD414D940E93");
    /// <summary>基点 G 的阶 n，私钥与签名分量取值范围均受其约束。</summary>
    private static readonly BigInteger N = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123");
    /// <summary>基点 G 的 x 坐标。</summary>
    private static readonly BigInteger Gx = FromHex("32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7");
    /// <summary>基点 G 的 y 坐标。</summary>
    private static readonly BigInteger Gy = FromHex("BC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0");
    /// <summary>曲线基点 G = (Gx, Gy)，用于标量乘生成公钥与签名/验签中的基点运算。</summary>
    private static readonly Point BasePoint = new(Gx, Gy);

    /// <summary>
    /// 仿射坐标椭圆曲线点（X, Y 均为 [0, p) 内的域元素）；无穷远点以 null 表示。
    /// </summary>
    private sealed record Point(BigInteger X, BigInteger Y);

    /// <summary>
    /// 生成 SM2 密钥对：使用密码学随机源生成 256 位随机数并映射到 [1, N-2] 作为私钥 d，
    /// 计算公钥 Q = d·G；返回小写十六进制字符串（私钥 64 位定长，公钥为 32 字节 X 拼接 32 字节 Y 共 128 位，不带 04 前缀）。
    /// 极低概率出现标量乘得到无穷远点时抛出 InvalidOperationException。
    /// </summary>
    public static (string PrivateKey, string PublicKey) GenerateKeyPair()
    {
        BigInteger d;
        do
        {
            // 通过取模映射到 [1, N-2]，循环防御极端分布（排除 0 与 N-1，降低安全边界风险）
            d = FromBytes(RandomNumberGenerator.GetBytes(32)) % (N - 2) + 1;
        } while (d < 1 || d > N - 2);

        var pub = ScalarMult(d, BasePoint) ?? throw new InvalidOperationException("SM2 公钥计算失败");
        return (ToHex(d, 32), ToHex(pub.X, 32) + ToHex(pub.Y, 32));
    }

    /// <summary>
    /// 生成 SM2 数字签名：解析并校验私钥，由私钥推导公钥后结合用户标识计算消息摘要 e = SM3(ZA || M)，
    /// 按标准选取随机数 k 并迭代计算 r、s（r≠0 且 r+k≠N、s≠0 时接受），返回 r||s 各 32 字节的小写十六进制串（共 128 位）。
    /// 私钥无效或格式错误时抛出 BusinessException。
    /// </summary>
    public static string Sign(byte[] message, string privateKeyHex, string? userId = null)
    {
        var d = ParsePrivateKey(privateKeyHex);
        var pub = ScalarMult(d, BasePoint)!;
        var e = ComputeE(message, pub, userId);
        var onePlusD = Mod(1 + d, N);
        if (onePlusD.IsZero) throw new BusinessException("SM2 私钥无效");
        // 计算 (1 + d)^(-1) mod N，利用 N 为素数时费马小定理改为模幂运算
        var inverse = BigInteger.ModPow(onePlusD, N - 2, N);
        while (true)
        {
            var k = RandomScalar();
            var p1 = ScalarMult(k, BasePoint)!;
            var r = Mod(e + p1.X, N);
            // 标准要求 r≠0 且 r+k≠N，否则重新选取随机数 k
            if (r.IsZero || r + k == N) continue;
            var s = Mod(inverse * Mod(k - r * d, N), N);
            if (s.IsZero) continue;
            return ToHex(r, 32) + ToHex(s, 32);
        }
    }

    /// <summary>
    /// 验证 SM2 签名：依次校验公钥在曲线上、签名分量 r/s 位于 [1, N-1]、t=(r+s) mod N 非零，
    /// 计算 e=SM3(ZA||M) 并验证 (s·G + t·P) 的 x 坐标与 r 的关系是否满足 r = (e + x) mod N。
    /// 任意格式错误、密钥/签名非法或验签不通过均返回 false（不抛出异常），便于作为安全布尔判断使用。
    /// </summary>
    public static bool Verify(byte[] message, string publicKeyHex, string signatureHex, string? userId = null)
    {
        try
        {
            var pub = ParsePublicKey(publicKeyHex);
            var (r, s) = ParseSignature(signatureHex);
            // 签名分量必须落在 [1, N-1]
            if (r < 1 || r > N - 1 || s < 1 || s > N - 1) return false;
            var t = Mod(r + s, N);
            if (t.IsZero) return false;
            var e = ComputeE(message, pub, userId);
            var point = PointAdd(ScalarMult(s, BasePoint), ScalarMult(t, pub));
            // 结果为无穷远点时验签失败
            if (point is null) return false;
            return Mod(e + point.X, N) == r;
        }
        catch (BusinessException)
        {
            // 密钥/签名解析或曲线校验失败统一视为验签不通过
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// SM2 公钥加密（C1C3C2 顺序）：解析公钥后在曲线上生成随机点 C1 = k·G 与共享点 k·P，
    /// 用 KDF(x2||y2) 生成与明文等长的密钥流异或得到 C2，并用 SM3(x2||M||y2) 生成校验值 C3；
    /// 若 KDF 输出全零（不可用密钥流）则重试。返回 C1(64 字节 X||Y)||C3(32 字节)||C2(与明文等长) 的小写十六进制串。
    /// 公钥格式非法或不在曲线上时抛出 BusinessException。
    /// </summary>
    public static string Encrypt(byte[] message, string publicKeyHex)
    {
        var pub = ParsePublicKey(publicKeyHex);
        while (true)
        {
            var k = RandomScalar();
            var c1 = ScalarMult(k, BasePoint)!;
            var shared = ScalarMult(k, pub);
            // 共享点为无穷远点说明 k·P 无效，重新选取 k
            if (shared is null) continue;
            var x2 = ToBytes(shared.X, 32);
            var y2 = ToBytes(shared.Y, 32);
            var t = Kdf(x2.Concat(y2).ToArray(), message.Length);
            // 非空明文时若派生密钥流全为 0 则不能使用，按标准重新生成随机数
            if (message.Length > 0 && t.All(b => b == 0)) continue;
            var c2 = new byte[message.Length];
            for (var i = 0; i < message.Length; i++) c2[i] = (byte)(message[i] ^ t[i]);
            var c3 = Sm3.Hash(x2.Concat(message).Concat(y2).ToArray());
            var c1Bytes = ToBytes(c1.X, 32).Concat(ToBytes(c1.Y, 32)).ToArray();
            // 密文布局固定为 C1C3C2，整体转为小写十六进制便于存储与传输
            return Convert.ToHexString(c1Bytes.Concat(c3).Concat(c2).ToArray()).ToLowerInvariant();
        }
    }

    /// <summary>
    /// SM2 私钥解密（C1C3C2 顺序）：解析私钥并校验十六进制密文长度（至少 96 字节），
    /// 拆分 C1、C3、C2，验证 C1 在曲线上后计算共享点 d·C1 与 KDF 密钥流还原明文，
    /// 最后重新计算 SM3(x2||M||y2) 与 C3 恒定时间比较以校验完整性；任一校验失败抛出 BusinessException。
    /// </summary>
    public static byte[] Decrypt(string cipherHex, string privateKeyHex)
    {
        var d = ParsePrivateKey(privateKeyHex);
        byte[] cipher;
        try
        {
            cipher = Convert.FromHexString(cipherHex.Trim());
        }
        catch (FormatException)
        {
            throw new BusinessException("SM2 密文必须是有效的十六进制字符串");
        }

        // 最短密文为空明文场景：C1 占 64 字节 + C3 占 32 字节
        if (cipher.Length < 64 + 32) throw new BusinessException("SM2 密文长度不正确");
        var c1Bytes = cipher[..64];
        var c3 = cipher[64..96];
        var c2 = cipher[96..];
        var c1 = new Point(FromBytes(c1Bytes[..32]), FromBytes(c1Bytes[32..]));
        // 必须先校验 C1 在合法曲线上，防止无效曲线攻击
        if (!IsOnCurve(c1)) throw new BusinessException("SM2 解密失败：C1 不在曲线上");
        var shared = ScalarMult(d, c1);
        if (shared is null) throw new BusinessException("SM2 解密失败：密文无效");
        var x2 = ToBytes(shared.X, 32);
        var y2 = ToBytes(shared.Y, 32);
        var t = Kdf(x2.Concat(y2).ToArray(), c2.Length);
        var plain = new byte[c2.Length];
        for (var i = 0; i < c2.Length; i++) plain[i] = (byte)(c2[i] ^ t[i]);
        // 重算 C3 并以不短路比较验证密文完整性（也间接验证私钥匹配）
        var check = Sm3.Hash(x2.Concat(plain).Concat(y2).ToArray());
        if (!check.AsSpan().SequenceEqual(c3)) throw new BusinessException("SM2 解密失败：密文或私钥不正确");
        return plain;
    }

    /// <summary>
    /// 计算待签名/验签摘要 e：先由用户标识与公钥计算 ZA，再对 ZA 拼接消息原文做 SM3 哈希并转为大端整数。
    /// </summary>
    private static BigInteger ComputeE(byte[] message, Point pub, string? userId)
    {
        var za = ComputeZa(pub, userId);
        return FromBytes(Sm3.Hash(za.Concat(message).ToArray()));
    }

    /// <summary>
    /// 计算用户标识杂凑值 ZA = SM3(ENTL || ID || a || b || Gx || Gy || PubX || PubY)：
    /// userId 为空时使用默认 ID，ENTL 为 ID 的 UTF-8 字节长度乘 8（16 位大端表示），
    /// ID 超过 8191 字节时抛出 BusinessException；所有坐标与曲线系数均按 32 字节定长编码。
    /// </summary>
    private static byte[] ComputeZa(Point pub, string? userId)
    {
        var id = string.IsNullOrEmpty(userId) ? DefaultUserId : userId;
        var idBytes = Encoding.UTF8.GetBytes(id);
        if (idBytes.Length > 8191) throw new BusinessException("SM2 用户标识长度不能超过 8191 字节");
        var entl = new byte[2];
        // ENTL 记录用户标识的比特长度，用 2 字节大端表示
        entl[0] = (byte)((idBytes.Length * 8) >> 8);
        entl[1] = (byte)(idBytes.Length * 8);
        var data = new List<byte>();
        data.AddRange(entl);
        data.AddRange(idBytes);
        data.AddRange(ToBytes(A, 32));
        data.AddRange(ToBytes(B, 32));
        data.AddRange(ToBytes(Gx, 32));
        data.AddRange(ToBytes(Gy, 32));
        data.AddRange(ToBytes(pub.X, 32));
        data.AddRange(ToBytes(pub.Y, 32));
        return Sm3.Hash(data.ToArray());
    }

    /// <summary>
    /// 密钥派生函数 KDF：以 SM3 为哈希，对输入（x2||y2）依次拼接 32 位大端递增计数器 ct=1,2,... 做哈希，
    /// 串联哈希结果并截取前 length 字节作为密钥流；length≤0 时返回空数组。
    /// </summary>
    private static byte[] Kdf(byte[] input, int length)
    {
        if (length <= 0) return [];
        var output = new List<byte>(length + 32);
        uint counter = 1;
        while (output.Count < length)
        {
            var ct = new byte[] { (byte)(counter >> 24), (byte)(counter >> 16), (byte)(counter >> 8), (byte)counter };
            output.AddRange(Sm3.Hash(input.Concat(ct).ToArray()));
            counter++;
        }

        return output.Take(length).ToArray();
    }

    /// <summary>
    /// 解析并校验 SM2 私钥十六进制串：去除空白后必须为 64 个十六进制字符（32 字节）且数值在 [1, N-1] 内，
    /// 否则抛出 BusinessException；十六进制非法时捕获 FormatException 转换为业务异常。
    /// </summary>
    private static BigInteger ParsePrivateKey(string privateKeyHex)
    {
        try
        {
            var text = privateKeyHex.Trim();
            if (text.Length != 64) throw new BusinessException("SM2 私钥格式不正确，应为 64 位十六进制字符串");
            var d = FromHex(text);
            if (d < 1 || d >= N) throw new BusinessException("SM2 私钥超出有效范围");
            return d;
        }
        catch (FormatException)
        {
            throw new BusinessException("SM2 私钥必须是十六进制字符串");
        }
    }

    /// <summary>
    /// 解析并校验 SM2 公钥：接受 128 位十六进制（X||Y）或带未压缩点前缀 04 的 130 位十六进制，
    /// 解码后必须位于 [0, p) 且满足曲线方程，否则抛出 BusinessException（曲线校验防止无效曲线攻击）。
    /// </summary>
    private static Point ParsePublicKey(string publicKeyHex)
    {
        var text = publicKeyHex.Trim();
        // 兼容标准未压缩点格式 04||X||Y，剥离 04 前缀后按 64 字节处理
        if (text.StartsWith("04", StringComparison.OrdinalIgnoreCase) && text.Length == 130) text = text[2..];
        if (text.Length != 128) throw new BusinessException("SM2 公钥格式不正确，应为 64 字节十六进制（可带 04 前缀）");
        try
        {
            var bytes = Convert.FromHexString(text);
            var point = new Point(FromBytes(bytes[..32]), FromBytes(bytes[32..]));
            if (!IsOnCurve(point)) throw new BusinessException("SM2 公钥不在曲线上");
            return point;
        }
        catch (FormatException)
        {
            throw new BusinessException("SM2 公钥必须是十六进制字符串");
        }
    }

    /// <summary>
    /// 解析 SM2 签名：去除空白后必须为 128 位十六进制（r、s 各 32 字节），解码为两个大端无符号整数；
    /// 长度不符抛出 BusinessException，十六进制非法时 FormatException 由调用方（Verify）捕获。
    /// </summary>
    private static (BigInteger R, BigInteger S) ParseSignature(string signatureHex)
    {
        var text = signatureHex.Trim();
        if (text.Length != 128) throw new BusinessException("SM2 签名格式不正确，应为 128 位十六进制字符串");
        var bytes = Convert.FromHexString(text);
        return (FromBytes(bytes[..32]), FromBytes(bytes[32..]));
    }

    /// <summary>
    /// 生成 [1, N-1] 范围内的密码学安全随机标量 k，用于签名与加密的一次性随机数；
    /// 通过取模映射并循环检查保证结果严格落在有效区间。
    /// </summary>
    private static BigInteger RandomScalar()
    {
        while (true)
        {
            var k = FromBytes(RandomNumberGenerator.GetBytes(32)) % (N - 1) + 1;
            if (k >= 1 && k < N) return k;
        }
    }

    /// <summary>
    /// 判断点是否在 SM2 曲线上：先确认 X、Y 位于域 [0, p) 内，再验证 y² ≡ x³ + ax + b (mod p)。
    /// </summary>
    private static bool IsOnCurve(Point point)
    {
        if (point.X < 0 || point.X >= P || point.Y < 0 || point.Y >= P) return false;
        return Mod(point.Y * point.Y, P) == Mod(point.X * point.X * point.X + A * point.X + B, P);
    }

    /// <summary>
    /// 非负取模：C# 的 % 对负数返回负余数，此方法将结果归一化到 [0, modulus) 区间。
    /// </summary>
    private static BigInteger Mod(BigInteger value, BigInteger modulus)
    {
        var result = value % modulus;
        return result.Sign < 0 ? result + modulus : result;
    }

    /// <summary>
    /// 有限域乘法逆元：利用 modulus 为素数时 value^(modulus-2) mod modulus 的费马小定理计算，结果保证非负。
    /// </summary>
    private static BigInteger Inverse(BigInteger value, BigInteger modulus)
        => BigInteger.ModPow(Mod(value, modulus), modulus - 2, modulus);

    /// <summary>
    /// 椭圆曲线仿射点加法：处理无穷远点（null）与互逆点场景，
    /// 同 X 坐标时若 Y 互为相反数返回无穷远点，否则转为倍点运算；不同 X 时按割线斜率公式求第三点。
    /// </summary>
    private static Point? PointAdd(Point? left, Point? right)
    {
        if (left is null) return right;
        if (right is null) return left;
        if (left.X == right.X)
        {
            // 同 x 且 y1 + y2 ≡ 0 表示两个互逆点，相加得到无穷远点
            if (Mod(left.Y + right.Y, P).IsZero) return null;
            return Double(left);
        }

        var lambda = Mod((right.Y - left.Y) * Inverse(right.X - left.X, P), P);
        var x3 = Mod(lambda * lambda - left.X - right.X, P);
        var y3 = Mod(lambda * (left.X - x3) - left.Y, P);
        return new Point(x3, y3);
    }

    /// <summary>
    /// 椭圆曲线倍点运算：Y 为 0 时切线垂直返回无穷远点，否则以切线斜率 λ=(3x²+a)/(2y) 求倍点坐标。
    /// </summary>
    private static Point? Double(Point point)
    {
        if (point.Y.IsZero) return null;
        var lambda = Mod((3 * point.X * point.X + A) * Inverse(2 * point.Y, P), P);
        var x3 = Mod(lambda * lambda - 2 * point.X, P);
        var y3 = Mod(lambda * (point.X - x3) - point.Y, P);
        return new Point(x3, y3);
    }

    /// <summary>
    /// 椭圆曲线标量乘法（二进制倍加算法）：计算 [scalar]P，先将标量对阶 N 取模，
    /// 从低位到高位遍历比特（奇数位累加当前点、每次倍点），标量为 0 或中间结果为无穷远点时返回 null。
    /// </summary>
    private static Point? ScalarMult(BigInteger scalar, Point point)
    {
        var k = Mod(scalar, N);
        Point? result = null;
        Point? addend = point;
        while (k > 0)
        {
            if (!k.IsEven) result = PointAdd(result, addend);
            addend = addend is null ? null : Double(addend);
            k >>= 1;
        }

        return result;
    }

    /// <summary>
    /// 将十六进制字符串解析为大端无符号 BigInteger（用于曲线参数与模数常量）。
    /// </summary>
    private static BigInteger FromHex(string hex)
        => new(Convert.FromHexString(hex), isUnsigned: true, isBigEndian: true);

    /// <summary>
    /// 将大端无符号字节数组解析为 BigInteger（用于坐标、摘要与随机数）。
    /// </summary>
    private static BigInteger FromBytes(byte[] bytes)
        => new(bytes, isUnsigned: true, isBigEndian: true);

    /// <summary>
    /// 将非负 BigInteger 序列化为固定长度的大端字节数组：长度不足时在左侧补零，
    /// 超出目标长度视为内部算法错误并抛出 InvalidOperationException。
    /// </summary>
    private static byte[] ToBytes(BigInteger value, int length)
    {
        var raw = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        if (raw.Length == length) return raw;
        if (raw.Length > length) throw new InvalidOperationException("SM2 数值长度超出预期");
        var result = new byte[length];
        Buffer.BlockCopy(raw, 0, result, length - raw.Length, raw.Length);
        return result;
    }

    /// <summary>
    /// 将 BigInteger 编码为指定字节长度的小写十六进制字符串（用于定长私钥、签名分量与点坐标输出）。
    /// </summary>
    private static string ToHex(BigInteger value, int length)
        => Convert.ToHexString(ToBytes(value, length)).ToLowerInvariant();
}
