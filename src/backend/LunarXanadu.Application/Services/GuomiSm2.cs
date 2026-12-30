// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/GuomiSm2.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

/// <summary>SM2 椭圆曲线公钥密码算法（GB/T 32918），基于 SM3 实现签名验签与 C1C3C2 加密。</summary>
public static class Sm2
{
    private const string DefaultUserId = "1234567812345678";

    private static readonly BigInteger P = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF");
    private static readonly BigInteger A = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFC");
    private static readonly BigInteger B = FromHex("28E9FA9E9D9F5E344D5A9E4BCF6509A7F39789F515AB8F92DDBCBD414D940E93");
    private static readonly BigInteger N = FromHex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123");
    private static readonly BigInteger Gx = FromHex("32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7");
    private static readonly BigInteger Gy = FromHex("BC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0");
    private static readonly Point BasePoint = new(Gx, Gy);

    /// <summary>
    /// Point：记录类型（src/backend/LunarXanadu.Application/Services/GuomiSm2.cs）
    /// </summary>
    private sealed record Point(BigInteger X, BigInteger Y);

    /// <summary>
    /// 处理 static 相关业务逻辑（Point.static）
    /// </summary>
    public static (string PrivateKey, string PublicKey) GenerateKeyPair()
    {
        BigInteger d;
        do
        {
            d = FromBytes(RandomNumberGenerator.GetBytes(32)) % (N - 2) + 1;
        } while (d < 1 || d > N - 2);

        var pub = ScalarMult(d, BasePoint) ?? throw new InvalidOperationException("SM2 公钥计算失败");
        return (ToHex(d, 32), ToHex(pub.X, 32) + ToHex(pub.Y, 32));
    }

    /// <summary>
    /// 签名（Point.Sign）
    /// </summary>
    public static string Sign(byte[] message, string privateKeyHex, string? userId = null)
    {
        var d = ParsePrivateKey(privateKeyHex);
        var pub = ScalarMult(d, BasePoint)!;
        var e = ComputeE(message, pub, userId);
        var onePlusD = Mod(1 + d, N);
        if (onePlusD.IsZero) throw new BusinessException("SM2 私钥无效");
        var inverse = BigInteger.ModPow(onePlusD, N - 2, N);
        while (true)
        {
            var k = RandomScalar();
            var p1 = ScalarMult(k, BasePoint)!;
            var r = Mod(e + p1.X, N);
            if (r.IsZero || r + k == N) continue;
            var s = Mod(inverse * Mod(k - r * d, N), N);
            if (s.IsZero) continue;
            return ToHex(r, 32) + ToHex(s, 32);
        }
    }

    /// <summary>
    /// 验证（Point.Verify）
    /// </summary>
    public static bool Verify(byte[] message, string publicKeyHex, string signatureHex, string? userId = null)
    {
        try
        {
            var pub = ParsePublicKey(publicKeyHex);
            var (r, s) = ParseSignature(signatureHex);
            if (r < 1 || r > N - 1 || s < 1 || s > N - 1) return false;
            var t = Mod(r + s, N);
            if (t.IsZero) return false;
            var e = ComputeE(message, pub, userId);
            var point = PointAdd(ScalarMult(s, BasePoint), ScalarMult(t, pub));
            if (point is null) return false;
            return Mod(e + point.X, N) == r;
        }
        catch (BusinessException)
        {
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// 加密（Point.Encrypt）
    /// </summary>
    public static string Encrypt(byte[] message, string publicKeyHex)
    {
        var pub = ParsePublicKey(publicKeyHex);
        while (true)
        {
            var k = RandomScalar();
            var c1 = ScalarMult(k, BasePoint)!;
            var shared = ScalarMult(k, pub);
            if (shared is null) continue;
            var x2 = ToBytes(shared.X, 32);
            var y2 = ToBytes(shared.Y, 32);
            var t = Kdf(x2.Concat(y2).ToArray(), message.Length);
            if (message.Length > 0 && t.All(b => b == 0)) continue;
            var c2 = new byte[message.Length];
            for (var i = 0; i < message.Length; i++) c2[i] = (byte)(message[i] ^ t[i]);
            var c3 = Sm3.Hash(x2.Concat(message).Concat(y2).ToArray());
            var c1Bytes = ToBytes(c1.X, 32).Concat(ToBytes(c1.Y, 32)).ToArray();
            return Convert.ToHexString(c1Bytes.Concat(c3).Concat(c2).ToArray()).ToLowerInvariant();
        }
    }

    /// <summary>
    /// 解密（Point.Decrypt）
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

        if (cipher.Length < 64 + 32) throw new BusinessException("SM2 密文长度不正确");
        var c1Bytes = cipher[..64];
        var c3 = cipher[64..96];
        var c2 = cipher[96..];
        var c1 = new Point(FromBytes(c1Bytes[..32]), FromBytes(c1Bytes[32..]));
        if (!IsOnCurve(c1)) throw new BusinessException("SM2 解密失败：C1 不在曲线上");
        var shared = ScalarMult(d, c1);
        if (shared is null) throw new BusinessException("SM2 解密失败：密文无效");
        var x2 = ToBytes(shared.X, 32);
        var y2 = ToBytes(shared.Y, 32);
        var t = Kdf(x2.Concat(y2).ToArray(), c2.Length);
        var plain = new byte[c2.Length];
        for (var i = 0; i < c2.Length; i++) plain[i] = (byte)(c2[i] ^ t[i]);
        var check = Sm3.Hash(x2.Concat(plain).Concat(y2).ToArray());
        if (!check.AsSpan().SequenceEqual(c3)) throw new BusinessException("SM2 解密失败：密文或私钥不正确");
        return plain;
    }

    /// <summary>
    /// 处理 ComputeE 相关业务逻辑（Point.ComputeE）
    /// </summary>
    private static BigInteger ComputeE(byte[] message, Point pub, string? userId)
    {
        var za = ComputeZa(pub, userId);
        return FromBytes(Sm3.Hash(za.Concat(message).ToArray()));
    }

    /// <summary>
    /// 处理 ComputeZa 相关业务逻辑（Point.ComputeZa）
    /// </summary>
    private static byte[] ComputeZa(Point pub, string? userId)
    {
        var id = string.IsNullOrEmpty(userId) ? DefaultUserId : userId;
        var idBytes = Encoding.UTF8.GetBytes(id);
        if (idBytes.Length > 8191) throw new BusinessException("SM2 用户标识长度不能超过 8191 字节");
        var entl = new byte[2];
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
    /// 处理 Kdf 相关业务逻辑（Point.Kdf）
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
    /// 解析 Private 密钥（Point.ParsePrivateKey）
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
    /// 解析 Public 密钥（Point.ParsePublicKey）
    /// </summary>
    private static Point ParsePublicKey(string publicKeyHex)
    {
        var text = publicKeyHex.Trim();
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
    /// 处理 static 相关业务逻辑（Point.static）
    /// </summary>
    private static (BigInteger R, BigInteger S) ParseSignature(string signatureHex)
    {
        var text = signatureHex.Trim();
        if (text.Length != 128) throw new BusinessException("SM2 签名格式不正确，应为 128 位十六进制字符串");
        var bytes = Convert.FromHexString(text);
        return (FromBytes(bytes[..32]), FromBytes(bytes[32..]));
    }

    /// <summary>
    /// 随机 Scalar（Point.RandomScalar）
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
    /// Is 事件 Curve（Point.IsOnCurve）
    /// </summary>
    private static bool IsOnCurve(Point point)
    {
        if (point.X < 0 || point.X >= P || point.Y < 0 || point.Y >= P) return false;
        return Mod(point.Y * point.Y, P) == Mod(point.X * point.X * point.X + A * point.X + B, P);
    }

    /// <summary>
    /// 处理 Mod 相关业务逻辑（Point.Mod）
    /// </summary>
    private static BigInteger Mod(BigInteger value, BigInteger modulus)
    {
        var result = value % modulus;
        return result.Sign < 0 ? result + modulus : result;
    }

    /// <summary>
    /// 处理 Inverse 相关业务逻辑（Point.Inverse）
    /// </summary>
    private static BigInteger Inverse(BigInteger value, BigInteger modulus)
        => BigInteger.ModPow(Mod(value, modulus), modulus - 2, modulus);

    /// <summary>
    /// Point 新增（Point.PointAdd）
    /// </summary>
    private static Point? PointAdd(Point? left, Point? right)
    {
        if (left is null) return right;
        if (right is null) return left;
        if (left.X == right.X)
        {
            if (Mod(left.Y + right.Y, P).IsZero) return null;
            return Double(left);
        }

        var lambda = Mod((right.Y - left.Y) * Inverse(right.X - left.X, P), P);
        var x3 = Mod(lambda * lambda - left.X - right.X, P);
        var y3 = Mod(lambda * (left.X - x3) - left.Y, P);
        return new Point(x3, y3);
    }

    /// <summary>
    /// 处理 Double 相关业务逻辑（Point.Double）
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
    /// 处理 ScalarMult 相关业务逻辑（Point.ScalarMult）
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
    /// 从 Hex（Point.FromHex）
    /// </summary>
    private static BigInteger FromHex(string hex)
        => new(Convert.FromHexString(hex), isUnsigned: true, isBigEndian: true);

    /// <summary>
    /// 从 Bytes（Point.FromBytes）
    /// </summary>
    private static BigInteger FromBytes(byte[] bytes)
        => new(bytes, isUnsigned: true, isBigEndian: true);

    /// <summary>
    /// 转 Bytes（Point.ToBytes）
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
    /// 转 Hex（Point.ToHex）
    /// </summary>
    private static string ToHex(BigInteger value, int length)
        => Convert.ToHexString(ToBytes(value, length)).ToLowerInvariant();
}
