using System;
using System.IO;

namespace GpxSkiTracker.Slopes
{
    /// <summary>
    /// gzip for the Slopes files (GPS.csv is stored and uploaded gzipped). Windows Phone Silverlight has no GZipStream, so this is a small own codec:
    /// <see cref="Gunzip"/> reads any gzip (stored, fixed and dynamic Huffman blocks), <see cref="Gzip"/> writes fixed-Huffman blocks with a greedy
    /// LZ77 search (CSV of GPS fixes shrinks to about a quarter). Pure C# 6, no platform types, so tools can test it.
    /// </summary>
    public static class GzipCodec
    {
        public static bool LooksGzipped(byte[] data)
        {
            return data != null && data.Length > 2 && data[0] == 0x1f && data[1] == 0x8b;
        }

        // ---- inflate (after zlib's puff.c) ----

        private static readonly short[] LenBase = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
        private static readonly short[] LenExtra = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };
        private static readonly short[] DistBase = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
        private static readonly short[] DistExtra = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };
        private static readonly byte[] CodeLengthOrder = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };

        private sealed class Huffman
        {
            public readonly short[] Count = new short[16];
            public readonly short[] Symbol;
            public Huffman(int symbols) { Symbol = new short[symbols]; }
        }

        private sealed class InflateState
        {
            public byte[] In;
            public int Pos;
            public int BitBuf;
            public int BitCount;
            public byte[] Out = new byte[1 << 16];
            public int OutLen;
        }

        public static byte[] Gunzip(byte[] data)
        {
            if (!LooksGzipped(data) || data[2] != 8) throw new InvalidDataException("Není to gzip.");
            var flags = data[3];
            var pos = 10;
            if ((flags & 4) != 0) pos += 2 + (data[pos] | (data[pos + 1] << 8));
            if ((flags & 8) != 0) { while (data[pos++] != 0) { } }
            if ((flags & 16) != 0) { while (data[pos++] != 0) { } }
            if ((flags & 2) != 0) pos += 2;
            return Inflate(data, pos);
        }

        public static byte[] Inflate(byte[] data, int start)
        {
            var s = new InflateState { In = data, Pos = start };
            int last;
            do
            {
                last = GetBits(s, 1);
                var type = GetBits(s, 2);
                if (type == 0) Stored(s);
                else if (type == 1) Codes(s, FixedLit, FixedDist);
                else if (type == 2) Dynamic(s);
                else throw new InvalidDataException("Neplatný blok deflate.");
            }
            while (last == 0);

            var result = new byte[s.OutLen];
            Array.Copy(s.Out, result, s.OutLen);
            return result;
        }

        private static Huffman FixedLit, FixedDist;

        static GzipCodec()
        {
            var lengths = new short[288];
            int i;
            for (i = 0; i < 144; i++) lengths[i] = 8;
            for (; i < 256; i++) lengths[i] = 9;
            for (; i < 280; i++) lengths[i] = 7;
            for (; i < 288; i++) lengths[i] = 8;
            FixedLit = new Huffman(288);
            Construct(FixedLit, lengths, 0, 288);
            var dist = new short[30];
            for (i = 0; i < 30; i++) dist[i] = 5;
            FixedDist = new Huffman(30);
            Construct(FixedDist, dist, 0, 30);
        }

        private static int GetBits(InflateState s, int need)
        {
            var val = s.BitBuf;
            while (s.BitCount < need)
            {
                if (s.Pos >= s.In.Length) throw new InvalidDataException("Konec dat.");
                val |= s.In[s.Pos++] << s.BitCount;
                s.BitCount += 8;
            }
            s.BitBuf = val >> need;
            s.BitCount -= need;
            return val & ((1 << need) - 1);
        }

        private static void Put(InflateState s, byte b)
        {
            if (s.OutLen == s.Out.Length) Array.Resize(ref s.Out, s.Out.Length * 2);
            s.Out[s.OutLen++] = b;
        }

        private static void Stored(InflateState s)
        {
            s.BitBuf = 0;
            s.BitCount = 0;
            if (s.Pos + 4 > s.In.Length) throw new InvalidDataException("Konec dat.");
            var len = s.In[s.Pos] | (s.In[s.Pos + 1] << 8);
            var nlen = s.In[s.Pos + 2] | (s.In[s.Pos + 3] << 8);
            s.Pos += 4;
            if (len != (~nlen & 0xffff)) throw new InvalidDataException("Poškozený blok.");
            if (s.Pos + len > s.In.Length) throw new InvalidDataException("Konec dat.");
            for (var i = 0; i < len; i++) Put(s, s.In[s.Pos + i]);
            s.Pos += len;
        }

        private static void Construct(Huffman h, short[] length, int offset, int n)
        {
            for (var len = 0; len <= 15; len++) h.Count[len] = 0;
            for (var sym = 0; sym < n; sym++) h.Count[length[offset + sym]]++;
            if (h.Count[0] == n) return;
            var offs = new short[16];
            for (var len = 1; len < 15; len++) offs[len + 1] = (short)(offs[len] + h.Count[len]);
            for (var sym = 0; sym < n; sym++)
            {
                if (length[offset + sym] != 0) h.Symbol[offs[length[offset + sym]]++] = (short)sym;
            }
        }

        private static int Decode(InflateState s, Huffman h)
        {
            var code = 0;
            var first = 0;
            var index = 0;
            for (var len = 1; len <= 15; len++)
            {
                code |= GetBits(s, 1);
                int count = h.Count[len];
                if (code - count < first) return h.Symbol[index + (code - first)];
                index += count;
                first += count;
                first <<= 1;
                code <<= 1;
            }
            throw new InvalidDataException("Neplatný kód Huffman.");
        }

        private static void Codes(InflateState s, Huffman lit, Huffman dist)
        {
            while (true)
            {
                var symbol = Decode(s, lit);
                if (symbol < 256) { Put(s, (byte)symbol); continue; }
                if (symbol == 256) return;
                symbol -= 257;
                if (symbol >= 29) throw new InvalidDataException("Neplatná délka.");
                var len = LenBase[symbol] + GetBits(s, LenExtra[symbol]);
                var ds = Decode(s, dist);
                if (ds >= 30) throw new InvalidDataException("Neplatná vzdálenost.");
                var d = DistBase[ds] + GetBits(s, DistExtra[ds]);
                if (d > s.OutLen) throw new InvalidDataException("Vzdálenost za začátkem.");
                for (var i = 0; i < len; i++) Put(s, s.Out[s.OutLen - d]);
            }
        }

        private static void Dynamic(InflateState s)
        {
            var nlen = GetBits(s, 5) + 257;
            var ndist = GetBits(s, 5) + 1;
            var ncode = GetBits(s, 4) + 4;
            if (nlen > 286 || ndist > 30) throw new InvalidDataException("Neplatná hlavička.");
            var lengths = new short[320];
            for (var i = 0; i < ncode; i++) lengths[CodeLengthOrder[i]] = (short)GetBits(s, 3);
            for (var i = ncode; i < 19; i++) lengths[CodeLengthOrder[i]] = 0;
            var lencode = new Huffman(19);
            Construct(lencode, lengths, 0, 19);

            var index = 0;
            var all = new short[320];
            while (index < nlen + ndist)
            {
                var symbol = Decode(s, lencode);
                if (symbol < 16) { all[index++] = (short)symbol; continue; }
                short prev = 0;
                int rep;
                if (symbol == 16)
                {
                    if (index == 0) throw new InvalidDataException("Neplatná délka.");
                    prev = all[index - 1];
                    rep = 3 + GetBits(s, 2);
                }
                else if (symbol == 17) rep = 3 + GetBits(s, 3);
                else rep = 11 + GetBits(s, 7);
                if (index + rep > nlen + ndist) throw new InvalidDataException("Neplatné opakování.");
                while (rep-- > 0) all[index++] = prev;
            }

            var lit = new Huffman(288);
            Construct(lit, all, 0, nlen);
            var dist = new Huffman(30);
            Construct(dist, all, nlen, ndist);
            Codes(s, lit, dist);
        }

        // ---- deflate (fixed Huffman, greedy LZ77) ----

        private sealed class BitWriter
        {
            private readonly MemoryStream _out;
            private int _buf;
            private int _count;

            public BitWriter(MemoryStream output) { _out = output; }

            public void Bits(int value, int n)
            {
                _buf |= value << _count;
                _count += n;
                while (_count >= 8)
                {
                    _out.WriteByte((byte)(_buf & 0xff));
                    _buf >>= 8;
                    _count -= 8;
                }
            }

            /// <summary>A Huffman code goes out most significant bit first.</summary>
            public void Code(int code, int len)
            {
                var rev = 0;
                for (var i = 0; i < len; i++) { rev = (rev << 1) | (code & 1); code >>= 1; }
                Bits(rev, len);
            }

            public void Flush()
            {
                if (_count > 0) { _out.WriteByte((byte)(_buf & 0xff)); _buf = 0; _count = 0; }
            }
        }

        private static void WriteLiteralOrLength(BitWriter w, int sym)
        {
            if (sym < 144) w.Code(0x30 + sym, 8);
            else if (sym < 256) w.Code(0x190 + (sym - 144), 9);
            else if (sym < 280) w.Code(sym - 256, 7);
            else w.Code(0xC0 + (sym - 280), 8);
        }

        public static byte[] Gzip(byte[] input)
        {
            var ms = new MemoryStream(input.Length / 3 + 64);
            ms.Write(new byte[] { 0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 0, 0xff }, 0, 10);
            var w = new BitWriter(ms);
            w.Bits(1, 1);   // last block
            w.Bits(1, 2);   // fixed Huffman

            var n = input.Length;
            var head = new int[1 << 15];
            for (var i = 0; i < head.Length; i++) head[i] = -1;
            var prev = new int[n];

            var p = 0;
            while (p < n)
            {
                var bestLen = 0;
                var bestDist = 0;
                if (p + 2 < n)
                {
                    var cand = head[Hash(input, p)];
                    var chain = 0;
                    var max = Math.Min(258, n - p);
                    while (cand >= 0 && p - cand <= 32768 && chain++ < 32)
                    {
                        var l = 0;
                        while (l < max && input[cand + l] == input[p + l]) l++;
                        if (l > bestLen)
                        {
                            bestLen = l;
                            bestDist = p - cand;
                            if (l == max) break;
                        }
                        cand = prev[cand];
                    }
                }

                var advance = 1;
                if (bestLen >= 3)
                {
                    var li = 28;
                    while (LenBase[li] > bestLen) li--;
                    WriteLiteralOrLength(w, 257 + li);
                    if (LenExtra[li] > 0) w.Bits(bestLen - LenBase[li], LenExtra[li]);
                    var di = 29;
                    while (DistBase[di] > bestDist) di--;
                    w.Code(di, 5);
                    if (DistExtra[di] > 0) w.Bits(bestDist - DistBase[di], DistExtra[di]);
                    advance = bestLen;
                }
                else
                {
                    WriteLiteralOrLength(w, input[p]);
                }

                for (var k = 0; k < advance; k++)
                {
                    var q = p + k;
                    if (q + 2 >= n) continue;
                    var h = Hash(input, q);
                    prev[q] = head[h];
                    head[h] = q;
                }
                p += advance;
            }

            WriteLiteralOrLength(w, 256);
            w.Flush();

            var crc = Crc32(input);
            ms.WriteByte((byte)crc); ms.WriteByte((byte)(crc >> 8)); ms.WriteByte((byte)(crc >> 16)); ms.WriteByte((byte)(crc >> 24));
            ms.WriteByte((byte)n); ms.WriteByte((byte)(n >> 8)); ms.WriteByte((byte)(n >> 16)); ms.WriteByte((byte)(n >> 24));
            return ms.ToArray();
        }

        private static int Hash(byte[] d, int i)
        {
            return ((d[i] << 10) ^ (d[i + 1] << 5) ^ d[i + 2]) & 0x7fff;
        }

        private static uint[] _crcTable;

        public static uint Crc32(byte[] data)
        {
            if (_crcTable == null)
            {
                var table = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    var c = i;
                    for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    table[i] = c;
                }
                _crcTable = table;
            }

            var crc = 0xFFFFFFFFu;
            for (var i = 0; i < data.Length; i++) crc = _crcTable[(crc ^ data[i]) & 0xff] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
