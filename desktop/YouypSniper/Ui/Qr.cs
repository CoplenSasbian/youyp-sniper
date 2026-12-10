using System.Text;
using System;

namespace YouypSniper.Ui;

/// <summary>零依赖 QR 编码器（byte 模式，版本 1..10，先 M 后 L 级纠错，固定掩码 0——规范允许）。
/// 按 Nayuki QR-Code-generator 的算法重写，供扫码登录用。</summary>
public static class Qr
{
    static readonly int[] EclFormatBits = { 1, 0, 3, 2 }; // L=1 M=0 Q=3 H=2
    static readonly int[,] EccPerBlock = {
        {  7, 10, 15, 20, 26, 18, 20, 24, 30, 18 }, // L
        { 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 }, // M
        { 13, 22, 18, 26, 18, 24, 18, 22, 20, 24 }, // Q
        { 17, 28, 22, 16, 22, 28, 26, 26, 24, 28 }, // H
    };
    static readonly int[,] NumBlocks = {
        { 1, 1, 1, 1, 1, 2, 2, 2, 2, 4 },
        { 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 },
        { 1, 1, 2, 2, 4, 4, 6, 6, 8, 8 },
        { 1, 1, 2, 4, 4, 4, 5, 6, 8, 8 },
    };
    static readonly int[] TotalCw = { 26, 44, 70, 100, 134, 172, 196, 242, 292, 346 };
    static readonly int[][] AlignPos = {
        Array.Empty<int>(), new[]{6,18}, new[]{6,22}, new[]{6,26}, new[]{6,30},
        new[]{6,34}, new[]{6,22,38}, new[]{6,24,42}, new[]{6,26,46}, new[]{6,28,50},
    };
    const int Mask = 0;

    public static bool[,]? EncodeUtf8(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);
        foreach (int ecl in new[] { 1, 0 }) // 先 M 后 L
            for (int v = 1; v <= 10; v++)
            {
                int countBits = v <= 9 ? 8 : 16;
                if (4 + countBits + data.Length * 8 <= DataCw(v, ecl) * 8)
                    return Draw(AddEccAndInterleave(Assemble(data, v, ecl), v, ecl), v, ecl);
            }
        return null;
    }

    static int DataCw(int v, int ecl) => TotalCw[v - 1] - EccPerBlock[ecl, v - 1] * NumBlocks[ecl, v - 1];

    static void AppendBits(List<byte> buf, int val, int len, ref int bitLen)
    {
        for (int i = len - 1; i >= 0; i--)
        {
            if (bitLen % 8 == 0) buf.Add(0);
            if (((val >> i) & 1) != 0) buf[bitLen / 8] |= (byte)(0x80 >> (bitLen % 8));
            bitLen++;
        }
    }

    static byte[] Assemble(byte[] data, int v, int ecl)
    {
        int dataCw = DataCw(v, ecl);
        var buf = new List<byte>(dataCw + 4);
        int bitLen = 0;
        AppendBits(buf, 4, 4, ref bitLen);                              // 0100 = byte 模式
        AppendBits(buf, data.Length, v <= 9 ? 8 : 16, ref bitLen);
        foreach (byte b in data) AppendBits(buf, b, 8, ref bitLen);
        int capBits = dataCw * 8;
        AppendBits(buf, 0, Math.Min(4, capBits - bitLen), ref bitLen);  // 终止符
        if (bitLen % 8 != 0) AppendBits(buf, 0, 8 - bitLen % 8, ref bitLen);
        bool alt = true;
        while (buf.Count < dataCw) { buf.Add(alt ? (byte)0xEC : (byte)0x11); alt = !alt; }
        return buf.ToArray();
    }

    static byte[] AddEccAndInterleave(byte[] data, int v, int ecl)
    {
        int nb = NumBlocks[ecl, v - 1], eccLen = EccPerBlock[ecl, v - 1];
        int dc = data.Length;
        int numShort = nb - dc % nb;
        int shortLen = dc / nb;
        var blocks = new byte[nb][];
        var eccs = new byte[nb][];
        var divisor = RsDivisor(eccLen);
        int k = 0;
        for (int i = 0; i < nb; i++)
        {
            int len = shortLen + (i >= numShort ? 1 : 0);
            var b = new byte[len];
            Array.Copy(data, k, b, 0, len);
            k += len;
            blocks[i] = b;
            eccs[i] = RsRemainder(b, divisor);
        }
        var result = new List<byte>(TotalCw[v - 1]);
        for (int j = 0; j < shortLen + 1; j++)
            for (int i = 0; i < nb; i++)
                if (j < blocks[i].Length) result.Add(blocks[i][j]);
        for (int j = 0; j < eccLen; j++)
            for (int i = 0; i < nb; i++) result.Add(eccs[i][j]);
        return result.ToArray();
    }

    static byte[] RsDivisor(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = GfMul(result[j], root);
                if (j + 1 < degree) result[j] ^= result[j + 1];
            }
            root = GfMul(root, 2);
        }
        return result;
    }

    static byte[] RsRemainder(byte[] data, byte[] divisor)
    {
        var result = new byte[divisor.Length];
        foreach (byte b in data)
        {
            int factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (int i = 0; i < result.Length; i++) result[i] ^= GfMul(divisor[i], factor);
        }
        return result;
    }

    static byte GfMul(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    static bool GetBit(int x, int i) => ((x >> i) & 1) != 0;

    static bool[,] Draw(byte[] codewords, int v, int ecl)
    {
        int size = 17 + 4 * v;
        var modules = new bool[size, size];
        var isFunc = new bool[size, size];
        void Set(int x, int y, bool dark) { modules[y, x] = dark; isFunc[y, x] = true; }

        void Finder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || x >= size || y < 0 || y >= size) continue;
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Set(x, y, dist != 2 && dist != 4);
                }
        }
        Finder(3, 3); Finder(size - 4, 3); Finder(3, size - 4);

        for (int i = 8; i < size - 8; i++) { Set(i, 6, i % 2 == 0); Set(6, i, i % 2 == 0); }

        var pos = AlignPos[v - 1];
        foreach (int cy in pos)
            foreach (int cx in pos)
            {
                if ((cx == 6 && cy == 6) || (cx == 6 && cy == size - 7) || (cx == size - 7 && cy == 6)) continue;
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }

        int data5 = EclFormatBits[ecl] << 3 | Mask;
        int rem = data5;
        for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        int bits = ((data5 << 10) | rem) ^ 0x5412;
        for (int i = 0; i <= 5; i++) Set(8, i, GetBit(bits, i));
        Set(8, 7, GetBit(bits, 6));
        Set(8, 8, GetBit(bits, 7));
        Set(7, 8, GetBit(bits, 8));
        for (int i = 9; i < 15; i++) Set(14 - i, 8, GetBit(bits, i));
        for (int i = 0; i < 8; i++) Set(size - 1 - i, 8, GetBit(bits, i));
        for (int i = 8; i < 15; i++) Set(8, size - 15 + i, GetBit(bits, i));
        Set(8, size - 8, true);   // 固定暗模块

        if (v >= 7)
        {
            int vrem = v;
            for (int i = 0; i < 12; i++) vrem = (vrem << 1) ^ ((vrem >> 11) * 0x1F25);
            int vbits = (v << 12) | vrem;
            for (int i = 0; i < 18; i++)
            {
                bool bit = GetBit(vbits, i);
                int a = size - 11 + i % 3, b = i / 3;
                Set(a, b, bit);
                Set(b, a, bit);
            }
        }

        {
            int i = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? size - 1 - vert : vert;
                        if (!isFunc[y, x] && i < codewords.Length * 8)
                        {
                            modules[y, x] = GetBit(codewords[i >> 3], 7 - (i & 7));
                            i++;
                        }
                    }
            }
        }

        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (!isFunc[y, x] && (x + y) % 2 == 0)
                    modules[y, x] = !modules[y, x];

        return modules;
    }

    public static string RsSelfTest()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("Gf11=").Append(GfMul(1, 1));
        sb.Append(" Gf22=").Append(GfMul(2, 2));
        sb.Append(" Gf53CA=").Append(GfMul(0x53, 0xCA));
        var d2 = RsDivisor(2);
        sb.Append(" div2=[").Append(d2[0]).Append(",").Append(d2[1]).Append("]");
        var d26 = RsDivisor(26);
        sb.Append(" div26[0..5]=");
        for (int i = 0; i < 6; i++) sb.Append(d26[i]).Append(i < 5 ? "," : "");
        sb.Append(" [20..25]=");
        for (int i = 20; i < 26; i++) sb.Append(d26[i]).Append(i < 25 ? "," : "");
        var e10 = RsRemainder(new byte[] { 0x40 }, RsDivisor(10));
        sb.Append(" ecc10(0x40)=");
        for (int i = 0; i < e10.Length; i++) sb.Append(e10[i]).Append(i < e10.Length - 1 ? "," : "");
        return sb.ToString();
    }
}
