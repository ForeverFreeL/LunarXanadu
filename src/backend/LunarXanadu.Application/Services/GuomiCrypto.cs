// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/GuomiCrypto.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Application.Services;

/// <summary>SM3 国密杂凑算法（GB/T 32905-2016）。</summary>
public static class Sm3
{
    private static readonly uint[] InitialVector =
    [
        0x7380166fu, 0x4914b2b9u, 0x172442d7u, 0xda8a0600u,
        0xa96f30bcu, 0x163138aau, 0xe38dee4du, 0xb0fb0e4eu
    ];

    /// <summary>
    /// 处理 Rotl 相关业务逻辑（Sm3.Rotl）
    /// </summary>
    private static uint Rotl(uint x, int n)
    {
        n &= 31;
        return n == 0 ? x : (x << n) | (x >> (32 - n));
    }

    /// <summary>
    /// 处理 P0 相关业务逻辑（Sm3.P0）
    /// </summary>
    private static uint P0(uint x) => x ^ Rotl(x, 9) ^ Rotl(x, 17);
    /// <summary>
    /// 处理 P1 相关业务逻辑（Sm3.P1）
    /// </summary>
    private static uint P1(uint x) => x ^ Rotl(x, 15) ^ Rotl(x, 23);

    /// <summary>
    /// 哈希（Sm3.Hash）
    /// </summary>
    public static byte[] Hash(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var bitLength = (ulong)data.Length * 8;
        var paddedLength = ((data.Length + 9 + 63) / 64) * 64;
        var message = new byte[paddedLength];
        Buffer.BlockCopy(data, 0, message, 0, data.Length);
        message[data.Length] = 0x80;
        for (var i = 0; i < 8; i++)
        {
            message[paddedLength - 1 - i] = (byte)(bitLength >> (8 * i));
        }

        var v = (uint[])InitialVector.Clone();
        var w = new uint[68];
        var w1 = new uint[64];
        for (var block = 0; block < paddedLength; block += 64)
        {
            for (var i = 0; i < 16; i++)
            {
                var offset = block + i * 4;
                w[i] = ((uint)message[offset] << 24) | ((uint)message[offset + 1] << 16)
                    | ((uint)message[offset + 2] << 8) | message[offset + 3];
            }

            for (var j = 16; j < 68; j++)
            {
                w[j] = P1(w[j - 16] ^ w[j - 9] ^ Rotl(w[j - 3], 15)) ^ Rotl(w[j - 13], 7) ^ w[j - 6];
            }

            for (var j = 0; j < 64; j++) w1[j] = w[j] ^ w[j + 4];

            uint a = v[0], b = v[1], c = v[2], d = v[3], e = v[4], f = v[5], g = v[6], h = v[7];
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

            v[0] ^= a; v[1] ^= b; v[2] ^= c; v[3] ^= d;
            v[4] ^= e; v[5] ^= f; v[6] ^= g; v[7] ^= h;
        }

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

/// <summary>SM4 分组密码算法（GB/T 32907-2016），ECB/CBC + PKCS7 填充。</summary>
public static class Sm4
{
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

    private static readonly uint[] Fk = [0xa3b1bac6u, 0x56aa3350u, 0x677d9197u, 0xb27022dcu];
    private static readonly uint[] Ck = BuildCk();

    /// <summary>
    /// 构建 Ck（Sm4.BuildCk）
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
    /// 处理 Rotl 相关业务逻辑（Sm4.Rotl）
    /// </summary>
    private static uint Rotl(uint x, int n)
    {
        n &= 31;
        return n == 0 ? x : (x << n) | (x >> (32 - n));
    }

    /// <summary>
    /// 读取 U Int（Sm4.ReadUInt）
    /// </summary>
    private static uint ReadUInt(byte[] data, int offset)
        => ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3];

    /// <summary>
    /// 写入 U Int（Sm4.WriteUInt）
    /// </summary>
    private static void WriteUInt(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)(value >> 24);
        data[offset + 1] = (byte)(value >> 16);
        data[offset + 2] = (byte)(value >> 8);
        data[offset + 3] = (byte)value;
    }

    /// <summary>
    /// 处理 Tau 相关业务逻辑（Sm4.Tau）
    /// </summary>
    private static uint Tau(uint value)
        => ((uint)Sbox[(value >> 24) & 0xff] << 24) | ((uint)Sbox[(value >> 16) & 0xff] << 16)
            | ((uint)Sbox[(value >> 8) & 0xff] << 8) | Sbox[value & 0xff];

    /// <summary>
    /// 处理 L 相关业务逻辑（Sm4.L）
    /// </summary>
    private static uint L(uint value) => value ^ Rotl(value, 2) ^ Rotl(value, 10) ^ Rotl(value, 18) ^ Rotl(value, 24);
    /// <summary>
    /// 处理 Lp 相关业务逻辑（Sm4.Lp）
    /// </summary>
    private static uint Lp(uint value) => value ^ Rotl(value, 13) ^ Rotl(value, 23);

    /// <summary>
    /// Expand Round 密钥（Sm4.ExpandRoundKeys）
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
    /// 处理 CryptBlock 相关业务逻辑（Sm4.CryptBlock）
    /// </summary>
    private static void CryptBlock(byte[] input, byte[] output, uint[] roundKeys)
    {
        var x = new uint[36];
        for (var i = 0; i < 4; i++) x[i] = ReadUInt(input, i * 4);
        for (var i = 0; i < 32; i++) x[i + 4] = x[i] ^ L(Tau(x[i + 1] ^ x[i + 2] ^ x[i + 3] ^ roundKeys[i]));
        WriteUInt(output, 0, x[35]);
        WriteUInt(output, 4, x[34]);
        WriteUInt(output, 8, x[33]);
        WriteUInt(output, 12, x[32]);
    }

    /// <summary>
    /// 加密 Block（Sm4.EncryptBlock）
    /// </summary>
    public static byte[] EncryptBlock(byte[] block, byte[] key)
    {
        if (block is null || block.Length != 16) throw new ArgumentException("SM4 分组必须为 16 字节");
        var output = new byte[16];
        CryptBlock(block, output, ExpandRoundKeys(key));
        return output;
    }

    /// <summary>
    /// 解密 Block（Sm4.DecryptBlock）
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
    /// 加密 Ecb Pkcs7（Sm4.EncryptEcbPkcs7）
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
    /// 解密 Ecb Pkcs7（Sm4.DecryptEcbPkcs7）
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
    /// 加密 Cbc Pkcs7（Sm4.EncryptCbcPkcs7）
    /// </summary>
    public static byte[] EncryptCbcPkcs7(byte[] data, byte[] key, byte[] iv)
    {
        if (iv is null || iv.Length != 16) throw new ArgumentException("SM4 CBC 初始向量必须为 16 字节");
        var roundKeys = ExpandRoundKeys(key);
        var padded = PadPkcs7(data);
        var output = new byte[padded.Length];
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
    /// 解密 Cbc Pkcs7（Sm4.DecryptCbcPkcs7）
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
            previous = (byte[])block.Clone();
        }

        return UnpadPkcs7(plain);
    }

    /// <summary>
    /// 处理 PadPkcs7 相关业务逻辑（Sm4.PadPkcs7）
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
    /// 处理 UnpadPkcs7 相关业务逻辑（Sm4.UnpadPkcs7）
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
