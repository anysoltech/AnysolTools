using System.Buffers.Binary;

namespace AnysolSuite.Tools;

/// <summary>Just enough of a TrueType parser to tell whether an embedded (usually subset) font
/// really contains a glyph: the glyph index from the cmap, then a non-empty outline in loca.</summary>
public sealed class TrueTypeGlyphs
{
    private readonly byte[] _d;
    private readonly uint[] _loca;
    private readonly int _numGlyphs;
    private readonly int _cmap31 = -1, _cmap30 = -1, _cmap10 = -1;

    private TrueTypeGlyphs(byte[] d, uint[] loca, int numGlyphs, int c31, int c30, int c10)
    {
        _d = d; _loca = loca; _numGlyphs = numGlyphs; _cmap31 = c31; _cmap30 = c30; _cmap10 = c10;
    }

    private ushort U16(int o) => BinaryPrimitives.ReadUInt16BigEndian(_d.AsSpan(o, 2));
    private static ushort U16(byte[] d, int o) => BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(o, 2));
    private static uint U32(byte[] d, int o) => BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(o, 4));

    public static TrueTypeGlyphs? Parse(byte[]? d)
    {
        if (d is null || d.Length < 12) return null;
        try
        {
            var tables = new Dictionary<string, (int Off, int Len)>();
            int n = U16(d, 4);
            for (var i = 0; i < n; i++)
            {
                var r = 12 + i * 16;
                var tag = System.Text.Encoding.ASCII.GetString(d, r, 4);
                tables[tag] = ((int)U32(d, r + 8), (int)U32(d, r + 12));
            }
            if (!tables.TryGetValue("head", out var head) || !tables.TryGetValue("maxp", out var maxp) ||
                !tables.TryGetValue("loca", out var locaT)) return null;
            var longLoca = U16(d, head.Off + 50) == 1;
            int glyphs = U16(d, maxp.Off + 4);
            var loca = new uint[glyphs + 1];
            for (var i = 0; i <= glyphs; i++)
                loca[i] = longLoca ? U32(d, locaT.Off + i * 4) : (uint)U16(d, locaT.Off + i * 2) * 2;
            int c31 = -1, c30 = -1, c10 = -1;
            if (tables.TryGetValue("cmap", out var cmap))
            {
                int count = U16(d, cmap.Off + 2);
                for (var i = 0; i < count; i++)
                {
                    var r = cmap.Off + 4 + i * 8;
                    int pid = U16(d, r), eid = U16(d, r + 2);
                    var off = cmap.Off + (int)U32(d, r + 4);
                    if (pid == 3 && eid == 1) c31 = off;
                    else if (pid == 3 && eid == 0) c30 = off;
                    else if (pid == 1 && eid == 0) c10 = off;
                }
            }
            return new TrueTypeGlyphs(d, loca, glyphs, c31, c30, c10);
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>True if the glyph has an outline.</summary>
    public bool HasGlyph(int gid) => gid > 0 && gid < _numGlyphs && _loca[gid + 1] > _loca[gid];

    /// <summary>Glyph for a character of a simple TrueType font (code is the byte in the PDF string).</summary>
    public int GlyphForChar(int unicode, int code)
    {
        if (_cmap31 >= 0 && Lookup(_cmap31, unicode) is > 0 and var g31) return g31;
        if (_cmap30 >= 0 && (Lookup(_cmap30, 0xF000 | code) is > 0 and var g30)) return g30;
        if (_cmap30 >= 0 && (Lookup(_cmap30, code) is > 0 and var g30b)) return g30b;
        if (_cmap10 >= 0 && (Lookup(_cmap10, code) is > 0 and var g10)) return g10;
        return 0;
    }

    private int Lookup(int sub, int c)
    {
        try
        {
            switch (U16(sub))
            {
                case 0:
                    return c < 256 ? _d[sub + 6 + c] : 0;
                case 6:
                {
                    int first = U16(sub + 6), cnt = U16(sub + 8);
                    return c >= first && c < first + cnt ? U16(sub + 10 + (c - first) * 2) : 0;
                }
                case 4:
                {
                    var segX2 = U16(sub + 6);
                    var ends = sub + 14;
                    var starts = ends + segX2 + 2;
                    var deltas = starts + segX2;
                    var ranges = deltas + segX2;
                    for (var i = 0; i < segX2; i += 2)
                    {
                        if (c > U16(ends + i)) continue;
                        int start = U16(starts + i);
                        if (c < start) return 0;
                        int delta = U16(deltas + i), range = U16(ranges + i);
                        if (range == 0) return (c + delta) & 0xFFFF;
                        var g = U16(ranges + i + range + (c - start) * 2);
                        return g == 0 ? 0 : (g + delta) & 0xFFFF;
                    }
                    return 0;
                }
                default: return 0;
            }
        }
        catch (ArgumentOutOfRangeException) { return 0; }
    }
}
