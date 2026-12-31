using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace BrimDeck.Core;

// Cache compatibility with Aeri translate.rs::lines_hash on Windows x64.
// Rust DefaultHasher uses SipHash-1-3 with zero keys. Hash the original line
// count (usize), then UTF-8 strings, each terminated by 0xff.
public static partial class AeriLyrics
{
    private static ulong LinesHash(Line?[] lines)
    {
        ulong a = 0x736f6d6570736575, b = 0x646f72616e646f6d,
              c = 0x6c7967656e657261, d = 0x7465646279746573;
        void Round()
        {
            unchecked
            {
                a += b; b = BitOperations.RotateLeft(b, 13) ^ a; a = BitOperations.RotateLeft(a, 32);
                c += d; d = BitOperations.RotateLeft(d, 16) ^ c;
                a += d; d = BitOperations.RotateLeft(d, 21) ^ a;
                c += b; b = BitOperations.RotateLeft(b, 17) ^ c; c = BitOperations.RotateLeft(c, 32);
            }
        }
        void Push(ulong word) { d ^= word; Round(); a ^= word; }

        Push((ulong)lines.Length);
        int size = lines.Length;
        foreach (var line in lines)
            if (line is { Instrumental: false, Text: { } text }) size += Encoding.UTF8.GetByteCount(text);
        byte[] bytes = new byte[size];
        int pos = 0;
        foreach (var line in lines)
        {
            if (line is { Instrumental: false, Text: { } text })
                pos += Encoding.UTF8.GetBytes(text, bytes.AsSpan(pos));
            bytes[pos++] = 0xff;
        }
        int i = 0;
        for (; i + 8 <= size; i += 8) Push(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(i)));
        ulong tail = (ulong)(size + 8) << 56;
        for (; i < size; i++) tail |= (ulong)bytes[i] << (8 * (i % 8));
        Push(tail);
        c ^= 0xff;
        Round(); Round(); Round();
        return a ^ b ^ c ^ d;
    }
}
