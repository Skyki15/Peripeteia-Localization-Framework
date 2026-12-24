using System;
using System.Collections.Generic;
using System.Linq;

namespace LocalizationFramework;

/// <summary>A drawn letter: its pixels (0 to 255, from the bottom left, with the border around it) and how it sits on the line.</summary>
internal sealed class Drawing
{
    public int W, H, Border;            // without the border
    public float Left, Top, Advance;    // in pixels
    public byte[] Pixels;               // (W + 2 * Border) * (H + 2 * Border)
}

/// <summary>
/// A font for letters the menu fonts don't have (Russian, Japanese, Chinese...). Reads the outlines out of the TrueType file and
/// draws them the way the game's letter sheets hold them. Needs neither the game nor Windows, so it can be tested on its own
/// and works the same everywhere.
/// </summary>
internal sealed class SpareFont
{
    private readonly record struct Point(float X, float Y, bool On);
    private readonly record struct Line(float X1, float Y1, float X2, float Y2);

    private readonly byte[] _file;
    private readonly Dictionary<string, int> _tables = new();
    private readonly int _loca, _glyf, _hmtx, _letters, _widths, _map;
    private readonly bool _longLoca, _shortMap;

    public readonly int UnitsPerEm;
    /// <summary>How high a capital letter is, in units.</summary>
    public readonly float Capital;

    public SpareFont(byte[] file)
    {
        _file = file;
        // A .ttc holds several fonts, as the Chinese ones of Windows do: this takes the first.
        int start = System.Text.Encoding.ASCII.GetString(file, 0, 4) == "ttcf" ? (int)U32(12) : 0;
        for (int i = 0, n = U16(start + 4), at = start + 12; i < n; i++, at += 16)
            _tables[System.Text.Encoding.ASCII.GetString(file, at, 4)] = (int)U32(at + 8);
        if (!_tables.ContainsKey("glyf")) throw new FormatException("this isn't a TrueType font");
        UnitsPerEm = U16(_tables["head"] + 18);
        _longLoca = U16(_tables["head"] + 50) != 0;
        _letters = U16(_tables["maxp"] + 4);
        _widths = U16(_tables["hhea"] + 34);
        _loca = _tables["loca"];
        _glyf = _tables["glyf"];
        _hmtx = _tables["hmtx"];
        int cmap = _tables["cmap"];
        for (int i = 0, n = U16(cmap + 2); i < n; i++)
        {
            // The long kind of list (12) if there is one, or else the kind that ends at U+FFFF (4), which many fonts of Windows have.
            int entry = cmap + 4 + 8 * i, system = U16(entry), at = cmap + (int)U32(entry + 4), kind = U16(at);
            bool unicode = system == 0 || system == 3 && U16(entry + 2) is 1 or 10;
            if (kind == 12 || kind == 4 && unicode && _map == 0) _map = at;
        }
        if (_map == 0) throw new FormatException("the font has no list of letters that can be read");
        _shortMap = U16(_map) == 4;
        Capital = Outline(Index('H'), 0).SelectMany(c => c).Select(p => p.Y).DefaultIfEmpty(UnitsPerEm * 0.72f).Max();
    }

    public bool Has(char c) => Index(c) != 0;

    /// <summary>
    /// Draws a letter. <paramref name="em"/> = size in pixels. <paramref name="soft"/>: how many pixels it takes from the edge
    /// (half) to full, as the font's own letters do it; 0.5 is a plain picture. <paramref name="bolder"/> = pixels added on every side.
    /// </summary>
    public Drawing Draw(char c, float em, int border, float soft, float bolder)
    {
        int index = Index(c);
        float k = em / UnitsPerEm;
        var drawing = new Drawing { Border = border, Advance = U16(_hmtx + 4 * Math.Min(index, _widths - 1)) * k + 2 * bolder };
        var lines = new List<Line>();
        foreach (var contour in Outline(index, 0)) Flatten(contour, k, bolder, lines);
        if (lines.Count == 0) { drawing.Pixels = new byte[4 * border * border]; return drawing; }

        int left = (int)Math.Floor(lines.Min(l => Math.Min(l.X1, l.X2)) - bolder), right = (int)Math.Ceiling(lines.Max(l => Math.Max(l.X1, l.X2)) + bolder);
        int bottom = (int)Math.Floor(lines.Min(l => Math.Min(l.Y1, l.Y2)) - bolder), top = (int)Math.Ceiling(lines.Max(l => Math.Max(l.Y1, l.Y2)) + bolder);
        drawing.W = Math.Max(1, right - left);
        drawing.H = Math.Max(1, top - bottom);
        drawing.Left = left;
        drawing.Top = top;

        int w = drawing.W + 2 * border, h = drawing.H + 2 * border;
        float reach = soft + bolder + 1;
        var near = new float[w * h];
        Array.Fill(near, reach * reach);
        var crossings = new List<(float X, int Way)>[h];
        foreach (var line in lines)
        {
            // in pixels of the drawing; the middle of a pixel is at .5
            float x1 = line.X1 - left + border - 0.5f, x2 = line.X2 - left + border - 0.5f, y1 = line.Y1 - bottom + border - 0.5f, y2 = line.Y2 - bottom + border - 0.5f;
            float dx = x2 - x1, dy = y2 - y1, length = dx * dx + dy * dy;
            int fromX = Math.Max(0, (int)Math.Ceiling(Math.Min(x1, x2) - reach)), toX = Math.Min(w - 1, (int)Math.Floor(Math.Max(x1, x2) + reach));
            int fromY = Math.Max(0, (int)Math.Ceiling(Math.Min(y1, y2) - reach)), toY = Math.Min(h - 1, (int)Math.Floor(Math.Max(y1, y2) + reach));
            for (int y = fromY; y <= toY; y++)
            {
                for (int x = fromX; x <= toX; x++)
                {
                    float t = length > 0 ? Math.Clamp(((x - x1) * dx + (y - y1) * dy) / length, 0f, 1f) : 0f;
                    float ax = x1 + t * dx - x, ay = y1 + t * dy - y, d = ax * ax + ay * ay;
                    if (d < near[y * w + x]) near[y * w + x] = d;
                }
                if (y1 <= y != y2 <= y) (crossings[y] ??= new()).Add((x1 + (y - y1) / dy * dx, y2 > y1 ? 1 : -1));
            }
        }

        drawing.Pixels = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            var row = crossings[y];
            row?.Sort((a, b) => a.X.CompareTo(b.X));
            int next = 0, inside = 0;
            for (int x = 0; x < w; x++)
            {
                while (row != null && next < row.Count && row[next].X <= x) inside += row[next++].Way;
                float d = (float)Math.Sqrt(near[y * w + x]);
                float value = 0.5f + ((inside != 0 ? d : -d) + bolder) / (2 * soft);
                drawing.Pixels[y * w + x] = (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255);
            }
        }
        return drawing;
    }

    // ------------------------------------------------------------------ the file

    private int U16(int at) => _file[at] << 8 | _file[at + 1];
    private int S16(int at) => (short)U16(at);
    private uint U32(int at) => (uint)U16(at) << 16 | (uint)U16(at + 2);

    private int Index(char c)
    {
        if (_shortMap) return ShortIndex(c);
        int low = 0, high = (int)U32(_map + 12) - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2, at = _map + 16 + 12 * middle;
            if (c < U32(at)) high = middle - 1;
            else if (c > U32(at + 4)) low = middle + 1;
            else return (int)(U32(at + 8) + c - U32(at));
        }
        return 0;
    }

    /// <summary>The kind of list that ends at U+FFFF: four rows of numbers (last letter, first letter, what to add, where to look).</summary>
    private int ShortIndex(char c)
    {
        int row = U16(_map + 6), last = _map + 14, low = 0, high = row / 2 - 1; // row = its length in bytes
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (U16(last + 2 * middle) < c) low = middle + 1;
            else high = middle;
        }
        int first = last + row + 2 + 2 * low, from = U16(first), add = U16(first + row), look = first + 2 * row;
        if (c < from || c > U16(last + 2 * low)) return 0;
        if (U16(look) == 0) return c + add & 0xFFFF;
        int index = U16(look + U16(look) + 2 * (c - from));
        return index == 0 ? 0 : index + add & 0xFFFF;
    }

    private List<Point[]> Outline(int index, int depth)
    {
        var contours = new List<Point[]>();
        if (index < 0 || index >= _letters || depth > 5) return contours;
        long from = _longLoca ? U32(_loca + 4 * index) : 2 * U16(_loca + 2 * index), to = _longLoca ? U32(_loca + 4 * index + 4) : 2 * U16(_loca + 2 * index + 2);
        if (to <= from) return contours; // a space
        int at = _glyf + (int)from, count = S16(at);
        at += 10;
        if (count < 0)
        {
            int flags;
            do // put together from other letters: e and an accent
            {
                flags = U16(at);
                int part = U16(at + 2);
                at += 4;
                bool words = (flags & 1) != 0, moved = (flags & 2) != 0;
                float dx = words ? S16(at) : (sbyte)_file[at], dy = words ? S16(at + 2) : (sbyte)_file[at + 1];
                if (!moved) dx = dy = 0;
                at += words ? 4 : 2;
                float a = 1, b = 0, c = 0, d = 1;
                if ((flags & 8) != 0) { a = d = S16(at) / 16384f; at += 2; }
                else if ((flags & 0x40) != 0) { a = S16(at) / 16384f; d = S16(at + 2) / 16384f; at += 4; }
                else if ((flags & 0x80) != 0) { a = S16(at) / 16384f; b = S16(at + 2) / 16384f; c = S16(at + 4) / 16384f; d = S16(at + 6) / 16384f; at += 8; }
                foreach (var contour in Outline(part, depth + 1))
                    contours.Add(contour.Select(p => new Point(a * p.X + c * p.Y + dx, b * p.X + d * p.Y + dy, p.On)).ToArray());
            } while ((flags & 0x20) != 0);
            return contours;
        }

        var ends = new int[count];
        for (int i = 0; i < count; i++, at += 2) ends[i] = U16(at);
        int points = count == 0 ? 0 : ends[^1] + 1;
        at += 2 + U16(at);
        var flag = new byte[points];
        for (int i = 0; i < points;)
        {
            byte f = _file[at++];
            flag[i++] = f;
            if ((f & 8) != 0) for (int more = _file[at++]; more > 0; more--) flag[i++] = f;
        }
        var xs = Coordinates(flag, ref at, 2, 16);
        var ys = Coordinates(flag, ref at, 4, 32);
        for (int i = 0, start = 0; i < count; start = ends[i++] + 1)
        {
            var contour = new Point[ends[i] - start + 1];
            for (int j = 0; j < contour.Length; j++) contour[j] = new Point(xs[start + j], ys[start + j], (flag[start + j] & 1) != 0);
            contours.Add(contour);
        }
        return contours;
    }

    private int[] Coordinates(byte[] flag, ref int at, int small, int same)
    {
        var all = new int[flag.Length];
        int value = 0;
        for (int i = 0; i < flag.Length; i++)
        {
            if ((flag[i] & small) != 0) value += (flag[i] & same) != 0 ? _file[at++] : -_file[at++];
            else if ((flag[i] & same) == 0) { value += S16(at); at += 2; }
            all[i] = value;
        }
        return all;
    }

    /// <summary>Curves to short straight lines, units to pixels. A bolder letter is moved so that it still stands on the line.</summary>
    private static void Flatten(Point[] contour, float k, float shift, List<Line> lines)
    {
        if (contour.Length < 2) return;
        // Two curve points in a row have a corner in the middle that the file leaves out.
        var full = new List<Point>();
        for (int i = 0; i < contour.Length; i++)
        {
            Point a = contour[i], b = contour[(i + 1) % contour.Length];
            full.Add(new Point(a.X * k + shift, a.Y * k + shift, a.On));
            if (!a.On && !b.On) full.Add(new Point((a.X + b.X) / 2 * k + shift, (a.Y + b.Y) / 2 * k + shift, true));
        }
        int first = full.FindIndex(p => p.On);
        if (first < 0) return;
        var from = full[first];
        for (int i = 1; i <= full.Count; i++)
        {
            var p = full[(first + i) % full.Count];
            if (p.On) { lines.Add(new Line(from.X, from.Y, p.X, p.Y)); from = p; continue; }
            var to = full[(first + ++i) % full.Count];
            float size = Math.Abs(p.X - from.X) + Math.Abs(p.Y - from.Y) + Math.Abs(to.X - p.X) + Math.Abs(to.Y - p.Y);
            int steps = Math.Clamp((int)Math.Sqrt(size * 2), 2, 12);
            float lastX = from.X, lastY = from.Y;
            for (int s = 1; s <= steps; s++)
            {
                float t = s / (float)steps, u = 1 - t;
                float x = u * u * from.X + 2 * u * t * p.X + t * t * to.X, y = u * u * from.Y + 2 * u * t * p.Y + t * t * to.Y;
                lines.Add(new Line(lastX, lastY, x, y));
                (lastX, lastY) = (x, y);
            }
            from = to;
        }
    }
}

/// <summary>How the spare font's letters are drawn to go with one of the game's menu fonts. No game or Unity in here either.</summary>
internal sealed class Fitting
{
    private readonly SpareFont _font;
    private readonly float _capital, _soft;
    private readonly int _border;
    private readonly bool _onlyCapitals;

    /// <summary>The letters are drawn smaller than the font's own and shown larger by this, to save space on the sheets.</summary>
    public readonly float Scale;

    /// <param name="capital">Height of the menu font's H on its sheet, in pixels.</param>
    /// <param name="small">Height of its x: a font without small letters shows capitals for them.</param>
    /// <param name="fades">Whether its letters fade out softly into the border (a distance field) or are plain pictures.</param>
    public Fitting(SpareFont font, float capital, float small, int border, bool fades)
    {
        _font = font;
        Scale = fades ? 1 / 0.6f : 1;
        _capital = capital / Scale;
        _border = border;
        _soft = fades ? border + 1 : 0.5f;
        _onlyCapitals = small > capital * 0.93f;
    }

    public bool Has(char c) => _font.Has(Shown(c));

    /// <param name="square">A sign that is made to fill a square, like the Japanese and Chinese ones.</param>
    public Drawing Draw(char c, bool square)
    {
        // Such signs fill their whole square, so they are a little higher than a capital letter.
        float em = square ? _capital * 1.13f : _capital * _font.UnitsPerEm / _font.Capital;
        float bolder = _onlyCapitals && !square ? _capital * 0.035f : 0; // that font is a heavy one
        if (bolder > 0) em *= (_capital - 2 * bolder) / _capital;
        return _font.Draw(Shown(c), em, _border, _soft, bolder);
    }

    private char Shown(char c)
    {
        if (!_onlyCapitals || !char.IsLetter(c)) return c;
        char capital = char.ToUpperInvariant(c);
        return capital != c && _font.Has(capital) ? capital : c;
    }
}

/// <summary>Finds places for letters on a sheet, row by row.</summary>
internal sealed class Rows
{
    private readonly int _width, _height;
    private int _x, _y, _row;

    public Rows(int width, int height) { _width = width; _height = height; }

    /// <summary>False when the sheet is full.</summary>
    public bool Place(int w, int h, out int x, out int y)
    {
        if (_x + w > _width) { _x = 0; _y += _row + 1; _row = 0; }
        (x, y) = (_x, _y);
        if (w > _width || _y + h > _height) return false;
        _x += w + 1;
        _row = Math.Max(_row, h);
        return true;
    }
}
