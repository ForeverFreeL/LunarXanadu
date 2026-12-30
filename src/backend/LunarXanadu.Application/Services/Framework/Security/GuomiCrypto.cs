// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Security/GuomiCrypto.cs（国密 SM3/SM4 纯托管实现）
// 主要职责：提供不依赖第三方密码库的 SM3 杂凑算法（GB/T 32905-2016）与
//           SM4 分组密码算法（GB/T 32907-2016），支持单分组加解密以及 ECB/CBC 模式的 PKCS7 填充加解密。
// ------------------------------------------------------------
namespace LunarXanadu.Application.Services.Framework.Security;

/// <summary>
/// SM3 国密杂凑算法（GB/T 32905-2016）：对任意字节数组计算 256 位（32 字节）摘要。
/// 流程包含标准填充（追加 0x80、补零至 56 字节余数、末尾 8 字节大端比特长度）、
/// 64 字节分组扩展与 64 轮压缩迭代，输出固定 32 字节哈希值，供 SM2 签名/加密与完整性校验使用。
/// </summary>
public static class Sm3
{
    /// <summary>SM3 初始向量 IV（8 个 32 位常量，取自 GB/T 32905-2016），每个分组压缩前克隆为其工作状态。</summary>
    private static readonly uint[] InitialVector =
    [
        0x7380166fu, 0x4914b2b9u, 0x172442d7u, 0xda8a0600u,
        0xa96f30bcu, 0x163138aau, 0xe38dee4du, 0xb0fb0e4eu
    ];

    /// <summary>
    /// 32 位循环左移：先将位移量对 32 取模（n &amp;= 31），为 0 时直接返回原值，避免移位 32 位产生未定义结果。
    /// </summary>
    private static uint Rotl(uint x, int n)
    {
        n &= 31;
        return n == 0 ? x : (x << n) | (x >> (32 - n));
    }

    /// <summary>
    /// SM3 置换函数 P0(X) = X XOR (X&lt;&lt;&lt;9) XOR (X&lt;&lt;&lt;17)，用于压缩函数中更新状态字 e。
    /// </summary>
    private static uint P0(uint x) => x ^ Rotl(x, 9) ^ Rotl(x, 17);
    /// <summary>
    /// SM3 置换函数 P1(X) = X XOR (X&lt;&lt;&lt;15) XOR (X&lt;&lt;&lt;23)，用于消息扩展生成 W[16..67]。
    /// </summary>
    private static uint P1(uint x) => x ^ Rotl(x, 15) ^ Rotl(x, 23);

    /// <summary>
    /// 计算输入数据的 SM3 摘要：data 为 null 时抛出 ArgumentNullException；
    /// 按标准填充为 64 字节整数倍分组并逐块压缩，返回 32 字节（256 位）杂凑值，字节序为大端输出。
    /// 该方法为无状态纯计算，可安全并发调用。
    /// </summary>
    public static byte[] Hash(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var bitLength = (ulong)data.Length * 8;
        // 填充规则：至少追加 1 字节 0x80 与 8 字节长度字段，向上取整到 64 字节分组边界
        var paddedLength = ((data.Length + 9 + 63) / 64) * 64;
        var message = new byte[paddedLength];
        Buffer.BlockCopy(data, 0, message, 0, data.Length);
        message[data.Length] = 0x80;
        // 末尾 8 字节以大端写入原始消息比特长度（576 位以内不会溢出 ulong）
        for (var i = 0; i < 8; i++)
        {
            message[paddedLength - 1 - i] = (byte)(bitLength >> (8 * i));
        }

        var v = (uint[])InitialVector.Clone();
        var w = new uint[68];
        var w1 = new uint[64];
        for (var block = 0; block < paddedLength; block += 64)
        {
            // 将 64 字节分组按大端解析为 16 个 32 位字 W[0..15]
            for (var i = 0; i < 16; i++)
            {
                var offset = block + i * 4;
                w[i] = ((uint)message[offset] << 24) | ((uint)message[offset + 1] << 16)
                    | ((uint)message[offset + 2] << 8) | message[offset + 3];
            }

            // 消息扩展：生成 W[16..67]
            for (var j = 16; j < 68; j++)
            {
                w[j] = P1(w[j - 16] ^ w[j - 9] ^ Rotl(w[j - 3], 15)) ^ Rotl(w[j - 13], 7) ^ w[j - 6];
            }

            // 生成 W'[j] = W[j] XOR W[j+4]
            for (var j = 0; j < 64; j++) w1[j] = w[j] ^ w[j + 4];

            uint a = v[0], b = v[1], c = v[2], d = v[3], e = v[4], f = v[5], g = v[6], h = v[7];
            // 64 轮压缩：前 16 轮使用常量 Tj=0x79CC4519 与异或型 FF/GG，后 48 轮切换为 0x7A879D8A 与多数/选择函数
            for (var j = 0; j < 64; j++)
            {
                var tj = j < 16 ? 0x79cc4519u : 0x7a879d8au;
                var ss1 = Rotl(Rotl(a, 12) + e + Rotl(tj, j), 7);
                var ss2 = ss1 ^ Rotl(a, 12);
                var ff = j < 16 ? a ^ b ^ c : (a & b) | (a & c) | (b & c);
                var gg = j < 16 ? e ^ f ^ g : (e & f) | (~e & g);
                var tt1 = ff + d + ss2 + w1[j];
                var tt2 = gg + h + ss1 + w[j];
                d = c;
                c = Rotl(b, 9);
                b = a;
                a = tt1;
                h = g;
                g = Rotl(f, 19);
                f = e;
                e = P0(tt2);
            }

            // 压缩结果与当前状态向量异或（Davies-Meyer 结构）
            v[0] ^= a; v[1] ^= b; v[2] ^= c; v[3] ^= d;
            v[4] ^= e; v[5] ^= f; v[6] ^= g; v[7] ^= h;
        }

        // 将 8 个 32 位状态字按大端序列化为 32 字节摘要
        var result = new byte[32];
        for (var i = 0; i < 8; i++)
        {
            result[i * 4] = (byte)(v[i] >> 24);
            result[i * 4 + 1] = (byte)(v[i] >> 16);
            result[i * 4 + 2] = (byte)(v[i] >> 8);
            result[i * 4 + 3] = (byte)v[i];
        }

        return result;
    }
}

/// <summary>
/// SM4 分组密码算法（GB/T 32907-2016）：分组长度与密钥长度均为 128 位（16 字节），32 轮非线性迭代。
/// 提供单分组 EncryptBlock/DecryptBlock 原语，以及带 PKCS7 填充的 ECB、CBC 模式便捷加解密方法。
/// 属于纯托管无状态计算实现，调用方需自行保证密钥与 IV 的随机性和保密性。
/// </summary>
public static class Sm4
{
    /// <summary>SM4 官方 S 盒（256 项字节替换表，GB/T 32907-2016），用于 Tau 非线性变换。</summary>
    private static readonly byte[] Sbox =
    [
        0xd6, 0x90, 0xe9, 0xfe, 0xcc, 0xe1, 0x3d, 0xb7, 0x16, 0xb6, 0x14, 0xc2, 0x28, 0xfb, 0x2c, 0x05,
        0x2b, 0x67, 0x9a, 0x76, 0x2a, 0xbe, 0x04, 0xc3, 0xaa, 0x44, 0x13, 0x26, 0x49, 0x86, 0x06, 0x99,
        0x9c, 0x42, 0x50, 0xf4, 0x91, 0xef, 0x98, 0x7a, 0x33, 0x54, 0x0b, 0x43, 0xed, 0xcf, 0xac, 0x62,
        0xe4, 0xb3, 0x1c, 0xa9, 0xc9, 0x08, 0xe8, 0x95, 0x80, 0xdf, 0x94, 0xfa, 0x75, 0x8f, 0x3f, 0xa6,
        0x47, 0x07, 0xa7, 0xfc, 0xf3, 0x73, 0x17, 0xba, 0x83, 0x59, 0x3c, 0x19, 0xe6, 0x85, 0x4f, 0xa8,
        0x68, 0x6b, 0x81, 0xb2, 0x71, 0x64, 0xda, 0x8b, 0xf8, 0xeb, 0x0f, 0x4b, 0x70, 0x56, 0x9d, 0x35,
        0x1e, 0x24, 0x0e, 0x5e, 0x63, 0x58, 0xd1, 0xa2, 0x25, 0x22, 0x7c, 0x3b, 0x01, 0x21, 0x78, 0x87,
        0xd4, 0x00, 0x46, 0x57, 0x9f, 0xd3, 0x27, 0x52, 0x4c, 0x36, 0x02, 0xe7, 0xa0, 0xc4, 0xc8, 0x9e,
        0xea, 0xbf, 0x8a, 0xd2, 0x40, 0xc7, 0x38, 0xb5, 0xa3, 0xf7, 0xf2, 0xce, 0xf9, 0x61, 0x15, 0xa1,
        0xe0, 0xae, 0x5d, 0xa4, 0x9b, 0x34, 0x1a, 0x55, 0xad, 0x93, 0x32, 0x30, 0xf5, 0x8c, 0xb1, 0xe3,
        0x1d, 0xf6, 0xe2, 0x2e, 0x82, 0x66, 0xca, 0x60, 0xc0, 0x29, 0x23, 0xab, 0x0d, 0x53, 0x4e, 0x6f,
        0xd5, 0xdb, 0x37, 0x45, 0xde, 0xfd, 0x8e, 0x2f, 0x03, 0xff, 0x6a, 0x72, 0x6d, 0x6c, 0x5b, 0x51,
        0x8d, 0x1b, 0xaf, 0x92, 0xbb, 0xdd, 0xbc, 0x7f, 0x11, 0xd9, 0x5c, 0x41, 0x1f, 0x10, 0x5a, 0xd8,
        0x0a, 0xc1, 0x31, 0x88, 0xa5, 0xcd, 0x7b, 0xbd, 0x2d, 0x74, 0xd0, 0x12, 0xb8, 0xe5, 0xb4, 0xb0,
        0x89, 0x69, 0x97, 0x4a, 0x0c, 0x96, 0x77, 0x7e, 0x65, 0xb9, 0xf1, 0x09, 0xc5, 0x6e, 0xc6, 0x84,
        0x18, 0xf0, 0x7d, 0xec, 0x3a, 0xdc, 0x4d, 0x20, 0x79, 0xee, 0x5f, 0x3e, 0xd7, 0xcb, 0x39, 0x48
    ];

    /// <summary>SM4 系统参数 FK（4 个 32 位常量），在密钥扩展初始化时与原始密钥字异或。</summary>
    private static readonly uint[] Fk = [0xa3b1bac6u, 0x56aa3350u, 0x677d9197u, 0xb27022dcu];
    /// <summary>SM4 固定参数 CK（32 个 32 位常量），在密钥扩展轮函数中参与运算，由 BuildCk 按标准公式生成。</summary>
    private static readonly uint[] Ck = BuildCk();

    /// <summary>
    /// 按 GB/T 32907-2016 公式生成 32 个轮常量 CK：ck[i] 的 4 个字节依次取 (4i+k)*7 mod 256（k=0..3），大端拼接。
    /// </summary>
    private static uint[] BuildCk()
    {
        var ck = new uint[32];
        for (var i = 0; i < 32; i++)
        {
            ck[i] = ((uint)((4 * i * 7) & 0xff) << 24) | ((uint)(((4 * i + 1) * 7) & 0xff) << 16)
                | ((uint)(((4 * i + 2) * 7) & 0xff) << 8) | (uint)(((4 * i + 3) * 7) & 0xff);
        }

        return ck;
    }

    /// <summary>
    /// 32 位循环左移：位移量先对 32 取模，为 0 时直接返回原值，避免移位 32 位导致结果异常。
    /// </summary>
    private static uint Rotl(uint x, int n)
    {
        n &= 31;
        return n == 0 ? x : (x << n) | (x >> (32 - n));
    }

    /// <summary>
    /// 从字节数组指定偏移按大端读取 4 字节组成一个 32 位无符号整数。
    /// </summary>
    private static uint ReadUInt(byte[] data, int offset)
        => ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3];

    /// <summary>
    /// 将一个 32 位无符号整数按大端写入字节数组指定偏移的 4 个字节。
    /// </summary>
    private static void WriteUInt(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)(value >> 24);
        data[offset + 1] = (byte)(value >> 16);
        data[offset + 2] = (byte)(value >> 8);
        data[offset + 3] = (byte)value;
    }

    /// <summary>
    /// 非线性字节代换 Tau：将 32 位字的 4 个字节分别通过 Sbox 替换后按原位置重组。
    /// </summary>
    private static uint Tau(uint value)
        => ((uint)Sbox[(value >> 24) & 0xff] << 24) | ((uint)Sbox[(value >> 16) & 0xff] << 16)
            | ((uint)Sbox[(value >> 8) & 0xff] << 8) | Sbox[value & 0xff];

    /// <summary>
    /// 轮函数线性变换 L(B) = B XOR (B&lt;&lt;&lt;2) XOR (B&lt;&lt;&lt;10) XOR (B&lt;&lt;&lt;18) XOR (B&lt;&lt;&lt;24)，用于 32 轮加密迭代。
    /// </summary>
    private static uint L(uint value) => value ^ Rotl(value, 2) ^ Rotl(value, 10) ^ Rotl(value, 18) ^ Rotl(value, 24);
    /// <summary>
    /// 密钥扩展线性变换 L'(B) = B XOR (B&lt;&lt;&lt;13) XOR (B&lt;&lt;&lt;23)，用于由主密钥派生 32 个轮密钥。
    /// </summary>
    private static uint Lp(uint value) => value ^ Rotl(value, 13) ^ Rotl(value, 23);

    /// <summary>
    /// 扩展 SM4 轮密钥：主密钥必须为 16 字节（否则抛出 ArgumentException），
    /// 先与系统参数 FK 异或得到 K[0..3]，再经 32 轮含 CK 与 L' 的迭代得到轮密钥 rk[0..31]。
    /// </summary>
    private static uint[] ExpandRoundKeys(byte[] key)
    {
        if (key is null || key.Length != 16) throw new ArgumentException("SM4 密钥必须为 16 字节");
        var k = new uint[36];
        for (var i = 0; i < 4; i++) k[i] = ReadUInt(key, i * 4) ^ Fk[i];
        for (var i = 0; i < 32; i++) k[i + 4] = k[i] ^ Lp(Tau(k[i + 1] ^ k[i + 2] ^ k[i + 3] ^ Ck[i]));
        var roundKeys = new uint[32];
        Array.Copy(k, 4, roundKeys, 0, 32);
        return roundKeys;
    }

    /// <summary>
    /// 对单个 16 字节分组执行 32 轮 SM4 核心变换：轮密钥顺序决定加密（正序）或解密（逆序），
    /// 最后反转 4 个输出字顺序写入 output，体现 SM4 加解密结构相同的设计。
    /// </summary>
    private static void CryptBlock(byte[] input, byte[] output, uint[] roundKeys)
    {
        var x = new uint[36];
        for (var i = 0; i < 4; i++) x[i] = ReadUInt(input, i * 4);
        for (var i = 0; i < 32; i++) x[i + 4] = x[i] ^ L(Tau(x[i + 1] ^ x[i + 2] ^ x[i + 3] ^ roundKeys[i]));
        // 输出为 (X35, X34, X33, X32) 逆序，即标准定义的反序变换
        WriteUInt(output, 0, x[35]);
        WriteUInt(output, 4, x[34]);
        WriteUInt(output, 8, x[33]);
        WriteUInt(output, 12, x[32]);
    }

    /// <summary>
    /// 使用 16 字节密钥加密单个 16 字节明文分组，返回 16 字节密文；分组或密钥长度不合法时抛出 ArgumentException。
    /// </summary>
    public static byte[] EncryptBlock(byte[] block, byte[] key)
    {
        if (block is null || block.Length != 16) throw new ArgumentException("SM4 分组必须为 16 字节");
        var output = new byte[16];
        CryptBlock(block, output, ExpandRoundKeys(key));
        return output;
    }

    /// <summary>
    /// 使用 16 字节密钥解密单个 16 字节密文分组，返回 16 字节明文；
    /// 解密通过将轮密钥逆序排列后复用 CryptBlock 实现。
    /// </summary>
    public static byte[] DecryptBlock(byte[] block, byte[] key)
    {
        if (block is null || block.Length != 16) throw new ArgumentException("SM4 分组必须为 16 字节");
        var reversed = ExpandRoundKeys(key).Reverse().ToArray();
        var output = new byte[16];
        CryptBlock(block, output, reversed);
        return output;
    }

    /// <summary>
    /// ECB 模式加密并填充：先对明文执行 PKCS7 填充到 16 字节整数倍，再逐分组独立加密，
    /// 相同明文分组会得到相同密文分组（仅适用于兼容旧协议或短随机数据场景）。
    /// </summary>
    public static byte[] EncryptEcbPkcs7(byte[] data, byte[] key)
    {
        var roundKeys = ExpandRoundKeys(key);
        var padded = PadPkcs7(data);
        var output = new byte[padded.Length];
        var block = new byte[16];
        var encrypted = new byte[16];
        for (var offset = 0; offset < padded.Length; offset += 16)
        {
            Buffer.BlockCopy(padded, offset, block, 0, 16);
            CryptBlock(block, encrypted, roundKeys);
            Buffer.BlockCopy(encrypted, 0, output, offset, 16);
        }

        return output;
    }

    /// <summary>
    /// ECB 模式解密并去填充：校验密文非空且长度为 16 的倍数后逐分组解密，
    /// 最后执行并校验 PKCS7 填充；密文长度非法或填充损坏时抛出 ArgumentException。
    /// </summary>
    public static byte[] DecryptEcbPkcs7(byte[] data, byte[] key)
    {
        if (data.Length == 0 || data.Length % 16 != 0) throw new ArgumentException("SM4 密文长度必须为 16 的倍数");
        var keySchedule = ExpandRoundKeys(key).Reverse().ToArray();
        var plain = new byte[data.Length];
        var block = new byte[16];
        var output = new byte[16];
        for (var offset = 0; offset < data.Length; offset += 16)
        {
            Buffer.BlockCopy(data, offset, block, 0, 16);
            CryptBlock(block, output, keySchedule);
            Buffer.BlockCopy(output, 0, plain, offset, 16);
        }

        return UnpadPkcs7(plain);
    }

    /// <summary>
    /// CBC 模式加密并填充：校验 IV 必须为 16 字节，PKCS7 填充后每个明文分组先与前一密文分组（首块为 IV）异或再加密，
    /// 使相同明文分组产生不同密文并具备错误传播特性；输出不附加 IV，调用方需自行保存和管理 IV。
    /// </summary>
    public static byte[] EncryptCbcPkcs7(byte[] data, byte[] key, byte[] iv)
    {
        if (iv is null || iv.Length != 16) throw new ArgumentException("SM4 CBC 初始向量必须为 16 字节");
        var roundKeys = ExpandRoundKeys(key);
        var padded = PadPkcs7(data);
        var output = new byte[padded.Length];
        // previous 保存前一密文分组用于链式异或，初始为 IV 的副本避免修改调用方数组
        var previous = (byte[])iv.Clone();
        var block = new byte[16];
        var encrypted = new byte[16];
        for (var offset = 0; offset < padded.Length; offset += 16)
        {
            for (var i = 0; i < 16; i++) block[i] = (byte)(padded[offset + i] ^ previous[i]);
            CryptBlock(block, encrypted, roundKeys);
            Buffer.BlockCopy(encrypted, 0, output, offset, 16);
            previous = (byte[])encrypted.Clone();
        }

        return output;
    }

    /// <summary>
    /// CBC 模式解密并去填充：校验 IV 为 16 字节且密文非空、长度为 16 的倍数；
    /// 逐分组解密后与前一密文分组（首块为 IV）异或还原明文，最后校验并移除 PKCS7 填充。
    /// </summary>
    public static byte[] DecryptCbcPkcs7(byte[] data, byte[] key, byte[] iv)
    {
        if (iv is null || iv.Length != 16) throw new ArgumentException("SM4 CBC 初始向量必须为 16 字节");
        if (data.Length == 0 || data.Length % 16 != 0) throw new ArgumentException("SM4 密文长度必须为 16 的倍数");
        var keySchedule = ExpandRoundKeys(key).Reverse().ToArray();
        var plain = new byte[data.Length];
        var previous = (byte[])iv.Clone();
        var block = new byte[16];
        var decrypted = new byte[16];
        for (var offset = 0; offset < data.Length; offset += 16)
        {
            Buffer.BlockCopy(data, offset, block, 0, 16);
            CryptBlock(block, decrypted, keySchedule);
            for (var i = 0; i < 16; i++) plain[offset + i] = (byte)(decrypted[i] ^ previous[i]);
            // 解密下一块需使用当前密文块作为链值，block 已被读入密文，克隆保存避免后续覆盖
            previous = (byte[])block.Clone();
        }

        return UnpadPkcs7(plain);
    }

    /// <summary>
    /// PKCS7 填充：计算需补齐的字节数（1~16，明文恰为整块时补满一整块 16 字节），
    /// 在明文末尾追加该数量个相同字节值，使总长度为 16 的倍数。
    /// </summary>
    private static byte[] PadPkcs7(byte[] data)
    {
        var padding = 16 - data.Length % 16;
        var padded = new byte[data.Length + padding];
        Buffer.BlockCopy(data, 0, padded, 0, data.Length);
        for (var i = data.Length; i < padded.Length; i++) padded[i] = (byte)padding;
        return padded;
    }

    /// <summary>
    /// PKCS7 去填充并严格校验：取出末字节作为填充长度，要求其在 1~16 且不超过数据长度，
    /// 并检查末尾所有填充字节值一致，任一条件不满足即抛出 ArgumentException 防止填充预言类错误被忽略。
    /// </summary>
    private static byte[] UnpadPkcs7(byte[] data)
    {
        if (data.Length == 0 || data.Length % 16 != 0) throw new ArgumentException("SM4 密文长度必须为 16 的倍数");
        var padding = data[^1];
        if (padding < 1 || padding > 16 || padding > data.Length) throw new ArgumentException("SM4 填充无效");
        for (var i = data.Length - padding; i < data.Length; i++)
        {
            if (data[i] != padding) throw new ArgumentException("SM4 填充无效");
        }

        return data[..^padding];
    }
}
