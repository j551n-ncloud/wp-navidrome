using System;
using System.Text;

namespace WpNavidrome
{
    // Windows Phone 8 has no MD5 class, but the Subsonic token is
    // md5(password + salt). Plain RFC 1321.
    public static class Md5
    {
        static readonly int[] S =
        {
            7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22,
            5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20,
            4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23,
            6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21
        };

        static readonly uint[] K = new uint[64];

        static Md5()
        {
            for (int i = 0; i < 64; i++)
                K[i] = (uint)(long)Math.Floor(Math.Abs(Math.Sin(i + 1)) * 4294967296.0);
        }

        public static string HexOf(string text)
        {
            var hash = Hash(Encoding.UTF8.GetBytes(text));
            var sb = new StringBuilder(32);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        public static byte[] Hash(byte[] message)
        {
            int padded = ((message.Length + 8) / 64 + 1) * 64;
            var buf = new byte[padded];
            Array.Copy(message, buf, message.Length);
            buf[message.Length] = 0x80;
            ulong bits = (ulong)message.Length * 8;
            for (int i = 0; i < 8; i++) buf[padded - 8 + i] = (byte)(bits >> (8 * i));

            uint a0 = 0x67452301, b0 = 0xefcdab89, c0 = 0x98badcfe, d0 = 0x10325476;
            var m = new uint[16];
            for (int chunk = 0; chunk < padded; chunk += 64)
            {
                for (int i = 0; i < 16; i++)
                {
                    int p = chunk + i * 4;
                    m[i] = (uint)buf[p] | (uint)buf[p + 1] << 8 | (uint)buf[p + 2] << 16 | (uint)buf[p + 3] << 24;
                }
                uint a = a0, b = b0, c = c0, d = d0;
                for (int i = 0; i < 64; i++)
                {
                    uint f;
                    int g;
                    if (i < 16) { f = (b & c) | (~b & d); g = i; }
                    else if (i < 32) { f = (d & b) | (~d & c); g = (5 * i + 1) % 16; }
                    else if (i < 48) { f = b ^ c ^ d; g = (3 * i + 5) % 16; }
                    else { f = c ^ (b | ~d); g = (7 * i) % 16; }
                    f = f + a + K[i] + m[g];
                    a = d;
                    d = c;
                    c = b;
                    b = b + ((f << S[i]) | (f >> (32 - S[i])));
                }
                a0 += a; b0 += b; c0 += c; d0 += d;
            }

            var result = new byte[16];
            Put(result, 0, a0);
            Put(result, 4, b0);
            Put(result, 8, c0);
            Put(result, 12, d0);
            return result;
        }

        static void Put(byte[] dst, int offset, uint v)
        {
            dst[offset] = (byte)v;
            dst[offset + 1] = (byte)(v >> 8);
            dst[offset + 2] = (byte)(v >> 16);
            dst[offset + 3] = (byte)(v >> 24);
        }
    }
}
