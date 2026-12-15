using System.Numerics;
using System.Security.Cryptography;

namespace AnysolSuite.Tools;

/// <summary>
/// SHA3-256 and SHA3-512 (FIPS 202). Uses the operating system's implementation where it has one
/// (Windows 11 / Server 2025, OpenSSL 1.1.1+), and this small managed Keccak otherwise, so results are the
/// same on every server. SHA-3 and SHA-2 at 256 bits or more stay secure against quantum computers
/// (Grover's algorithm only halves their strength).
/// </summary>
public sealed class Sha3 : HashAlgorithm
{
    private static readonly ulong[] RoundConstants =
    [
        0x0000000000000001, 0x0000000000008082, 0x800000000000808A, 0x8000000080008000, 0x000000000000808B,
        0x0000000080000001, 0x8000000080008081, 0x8000000000008009, 0x000000000000008A, 0x0000000000000088,
        0x0000000080008009, 0x000000008000000A, 0x000000008000808B, 0x800000000000008B, 0x8000000000008089,
        0x8000000000008003, 0x8000000000008002, 0x8000000000000080, 0x000000000000800A, 0x800000008000000A,
        0x8000000080008081, 0x8000000000008080, 0x0000000080000001, 0x8000000080008008,
    ];
    private static readonly int[] Rotations = [1, 3, 6, 10, 15, 21, 28, 36, 45, 55, 2, 14, 27, 41, 56, 8, 25, 43, 62, 18, 39, 61, 20, 44];
    private static readonly int[] Lanes = [10, 7, 11, 17, 18, 3, 5, 16, 8, 21, 24, 4, 15, 23, 19, 13, 12, 2, 20, 14, 22, 9, 6, 1];

    private readonly ulong[] _state = new ulong[25];
    private readonly byte[] _block;
    private readonly int _rate, _outLen;
    private int _fill;

    private Sha3(int bits)
    {
        _outLen = bits / 8;
        _rate = 200 - 2 * _outLen;
        _block = new byte[_rate];
        HashSizeValue = bits;
    }

    public static HashAlgorithm Create256() => SHA3_256.IsSupported ? SHA3_256.Create() : new Sha3(256);
    public static HashAlgorithm Create512() => SHA3_512.IsSupported ? SHA3_512.Create() : new Sha3(512);
    public static HashAlgorithm Managed(int bits) => new Sha3(bits);

    public override void Initialize()
    {
        Array.Clear(_state);
        _fill = 0;
    }

    protected override void HashCore(byte[] array, int ibStart, int cbSize) => HashCore(array.AsSpan(ibStart, cbSize));

    protected override void HashCore(ReadOnlySpan<byte> source)
    {
        while (source.Length > 0)
        {
            if (_fill == 0 && source.Length >= _rate)
            {
                Absorb(source[.._rate]);
                source = source[_rate..];
                continue;
            }
            var n = Math.Min(_rate - _fill, source.Length);
            source[..n].CopyTo(_block.AsSpan(_fill));
            _fill += n;
            source = source[n..];
            if (_fill == _rate)
            {
                Absorb(_block);
                _fill = 0;
            }
        }
    }

    protected override byte[] HashFinal()
    {
        Array.Clear(_block, _fill, _rate - _fill);
        _block[_fill] ^= 0x06;          // SHA-3 domain separation
        _block[_rate - 1] ^= 0x80;      // final bit of pad10*1
        Absorb(_block);
        var outBytes = new byte[_outLen];
        for (var i = 0; i < _outLen; i++) outBytes[i] = (byte)(_state[i / 8] >> (8 * (i % 8)));
        Initialize();
        return outBytes;
    }

    private void Absorb(ReadOnlySpan<byte> block)
    {
        for (var i = 0; i < _rate / 8; i++)
            _state[i] ^= System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(block.Slice(i * 8, 8));
        Permute(_state);
    }

    private static void Permute(ulong[] a)
    {
        Span<ulong> c = stackalloc ulong[5];
        for (var round = 0; round < 24; round++)
        {
            for (var x = 0; x < 5; x++) c[x] = a[x] ^ a[x + 5] ^ a[x + 10] ^ a[x + 15] ^ a[x + 20];
            for (var x = 0; x < 5; x++)
            {
                var d = c[(x + 4) % 5] ^ BitOperations.RotateLeft(c[(x + 1) % 5], 1);
                for (var y = 0; y < 25; y += 5) a[y + x] ^= d;
            }
            var t = a[1];
            for (var i = 0; i < 24; i++)
            {
                var j = Lanes[i];
                (a[j], t) = (BitOperations.RotateLeft(t, Rotations[i]), a[j]);
            }
            for (var y = 0; y < 25; y += 5)
            {
                ulong a0 = a[y], a1 = a[y + 1], a2 = a[y + 2], a3 = a[y + 3], a4 = a[y + 4];
                a[y] = a0 ^ (~a1 & a2);
                a[y + 1] = a1 ^ (~a2 & a3);
                a[y + 2] = a2 ^ (~a3 & a4);
                a[y + 3] = a3 ^ (~a4 & a0);
                a[y + 4] = a4 ^ (~a0 & a1);
            }
            a[0] ^= RoundConstants[round];
        }
    }
}
