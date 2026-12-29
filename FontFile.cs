using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LocalizationFramework;

/// <summary>
/// A font file for the notes, and the way to give it to the engine. The engine's own call for font files leaves a font without its
/// picture, which can't be drawn. So the file is wrapped into an asset bundle, the form in which the game holds its own fonts.
/// Needs neither the game nor Windows, so it can be tested on its own (Tools\Localization\FontTest).
/// </summary>
internal sealed class FontFile
{
    /// <summary>What the font is called inside the bundle.</summary>
    public const string Asset = "font";
    private const float Size = 16; // the size the engine wants the heights for, as in the game's own fonts

    private static readonly string[] Endings = { ".ttf", ".otf", ".ttc" };

    private readonly byte[] _file;
    private readonly string _family;
    private readonly float _above, _below, _line;

    public FontFile(byte[] file)
    {
        _file = file;
        using var stream = new MemoryStream(file);
        var tables = Tables(stream);
        _family = Names(stream, tables).OrderBy(n => n.Kind == 16 ? 0 : n.Kind == 1 ? 1 : 2).Select(n => n.Text).FirstOrDefault() ?? "Font";
        if (!tables.TryGetValue("head", out var head) || !tables.TryGetValue("hhea", out var hhea) || !tables.ContainsKey("cmap"))
            throw new FormatException("the font is incomplete");
        float unit = Size / Math.Max(1, U16(Bytes(stream, head.At + 18, 2), 0));
        var line = Bytes(stream, hhea.At + 4, 6);
        (_above, _below, _line) = (S16(line, 0) * unit, S16(line, 2) * unit, (S16(line, 0) - S16(line, 2) + S16(line, 4)) * unit);
        if (_above == 0 && _below == 0) (_above, _below, _line) = (Size * 0.9f, Size * -0.25f, Size * 1.15f);
    }

    /// <summary>
    /// The font file somebody means by a name: that of the file, with or without its ending, or one the font has for itself, like
    /// "Kurland", "Kurland Regular" or "Kurland-Regular". Null if there is none in these folders. The first folder that has one counts.
    /// </summary>
    public static string Find(string name, params string[] folders)
    {
        foreach (var folder in folders)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
            string[] files;
            try { files = Directory.GetFiles(folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            files = files.Where(f => Endings.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
            var found = files.FirstOrDefault(f => Same(name, Path.GetFileName(f)) || Same(name, Path.GetFileNameWithoutExtension(f))) ?? files.FirstOrDefault(f => IsCalled(f, name));
            if (found != null) return found;
        }
        return null;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsCalled(string file, string name)
    {
        try
        {
            using var stream = File.OpenRead(file);
            return Names(stream, Tables(stream)).Any(n => Same(n.Text, name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException) { return false; } // not a font then
    }

    // ------------------------------------------------------------------ the bundle

    /// <summary>
    /// An asset bundle with this font in it. <paramref name="others"/> = installed fonts to take letters from that this one lacks.
    /// "FontBundle.bin" has everything but the font itself (Tools\Localization\fontbundle.py): the place where the font's size goes, then the
    /// file in the bundle, with the font as its last part.
    /// </summary>
    public byte[] Bundle(string name, params string[] others)
    {
        byte[] rest;
        using (var stream = typeof(FontFile).Assembly.GetManifestResourceStream("FontBundle.bin") ?? throw new FormatException("FontBundle.bin is missing"))
            rest = Bytes(stream, 0, (int)stream.Length);
        var font = Font(name, others);
        BitConverter.GetBytes(font.Length).CopyTo(rest, 4 + BitConverter.ToInt32(rest, 0));
        long size = rest.Length - 4 + font.Length;
        Big(size, 8).CopyTo(rest, 4 + 24);

        var list = new List<byte>();
        list.AddRange(new byte[16]);
        list.AddRange(Big(1, 4)); // one block, as it is
        list.AddRange(Big(size, 4));
        list.AddRange(Big(size, 4));
        list.AddRange(Big(0x40, 2));
        list.AddRange(Big(1, 4)); // one file
        list.AddRange(Big(0, 8));
        list.AddRange(Big(size, 8));
        list.AddRange(Big(4, 4));
        list.AddRange(Encoding.ASCII.GetBytes("CAB-6c6f63616c697a6174696f6e666f6e74\0"));

        var start = Encoding.ASCII.GetBytes("UnityFS\0").Concat(Big(6, 4)).Concat(Encoding.ASCII.GetBytes("5.x.x\02021.3.11f1\0")).ToList();
        start.AddRange(Big(start.Count + 20 + list.Count + size, 8));
        start.AddRange(Big(list.Count, 4));
        start.AddRange(Big(list.Count, 4));
        start.AddRange(Big(0x40, 4));

        var all = new byte[start.Count + list.Count + size];
        start.CopyTo(all, 0);
        list.CopyTo(all, start.Count);
        Array.Copy(rest, 4, all, start.Count + list.Count, rest.Length - 4);
        font.CopyTo(all, all.Length - font.Length);
        return all;
    }

    /// <summary>The font the way the engine stores one, with the same choices as the game's own.</summary>
    private byte[] Font(string name, string[] others)
    {
        using var stream = new MemoryStream(_file.Length + 512);
        using var to = new BinaryWriter(stream);
        void Align() { while (stream.Position % 4 != 0) to.Write((byte)0); }
        void Text(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            to.Write(bytes.Length);
            to.Write(bytes);
            Align();
        }
        void Part(long number) { to.Write(0); to.Write(number); } // another part of the same bundle

        Text(name);
        to.Write(_line);
        Part(3);            // its material
        to.Write(Size);
        Part(2);            // its picture, which the engine fills with letters as they are needed
        to.Write(0);        // first letter
        to.Write(1f);       // tracking
        to.Write(0);        // space between letters
        to.Write(1);        // border around them
        to.Write(-2);       // letters drawn when they are needed
        to.Write(0);        // no letters drawn beforehand
        to.Write(0);        // no kerning
        to.Write(0.1f);
        to.Write(_file.Length);
        to.Write(_file);
        Align();
        to.Write(_above);
        to.Write(_below);
        to.Write(0);        // style
        var names = others.Prepend(_family).ToArray();
        to.Write(names.Length);
        foreach (var n in names) Text(n);
        to.Write(0);        // no other font assets
        to.Write(0);        // smooth
        to.Write(false);
        to.Write(true);     // whole pixels from letter to letter
        to.Flush();
        return stream.ToArray();
    }

    private static byte[] Big(long value, int bytes)
    {
        var all = new byte[bytes];
        for (int i = bytes - 1; i >= 0; i--, value >>= 8) all[i] = (byte)value;
        return all;
    }

    // ------------------------------------------------------------------ the font file

    private static int U16(byte[] b, int at) => b[at] << 8 | b[at + 1];
    private static int S16(byte[] b, int at) => (short)U16(b, at);
    private static long U32(byte[] b, int at) => (long)U16(b, at) << 16 | (long)U16(b, at + 2);

    private static byte[] Bytes(Stream stream, long at, int count)
    {
        if (at < 0 || count < 0 || at + count > stream.Length) throw new FormatException("the font is cut off");
        stream.Position = at;
        var bytes = new byte[count];
        for (int have = 0; have < count;)
        {
            int more = stream.Read(bytes, have, count - have);
            if (more <= 0) throw new FormatException("the font is cut off");
            have += more;
        }
        return bytes;
    }

    /// <summary>Where the parts of the font are. A .ttc holds several fonts: the engine takes the first, so this does too.</summary>
    private static Dictionary<string, (long At, int Length)> Tables(Stream stream)
    {
        var start = Bytes(stream, 0, 12);
        long from = 0;
        if (Encoding.ASCII.GetString(start, 0, 4) == "ttcf") start = Bytes(stream, from = U32(Bytes(stream, 12, 4), 0), 12);
        if (U32(start, 0) != 0x00010000 && Encoding.ASCII.GetString(start, 0, 4) is not ("OTTO" or "true")) throw new FormatException("this isn't a TrueType or OpenType font");
        int count = U16(start, 4);
        var list = Bytes(stream, from + 12, 16 * count);
        var tables = new Dictionary<string, (long, int)>();
        for (int i = 0; i < count; i++) tables[Encoding.ASCII.GetString(list, 16 * i, 4)] = (U32(list, 16 * i + 8), (int)Math.Min(int.MaxValue, U32(list, 16 * i + 12)));
        return tables;
    }

    /// <summary>What the font calls itself: 1 = family, 4 = full name, 6 = PostScript name, 16 = family with all its weights. English ones first.</summary>
    private static List<(int Kind, string Text)> Names(Stream stream, Dictionary<string, (long At, int Length)> tables)
    {
        var names = new List<(int Kind, string Text, int Order)>();
        if (!tables.TryGetValue("name", out var place)) return new();
        var b = Bytes(stream, place.At, place.Length);
        if (b.Length < 6) return new();
        int texts = U16(b, 4);
        for (int i = 0, n = U16(b, 2), at = 6; i < n && at + 12 <= b.Length; i++, at += 12)
        {
            int system = U16(b, at), language = U16(b, at + 4), kind = U16(b, at + 6), length = U16(b, at + 8), from = texts + U16(b, at + 10);
            if (kind is not (1 or 4 or 6 or 16) || from + length > b.Length) continue;
            var text = (system is 0 or 3 ? Encoding.BigEndianUnicode : Encoding.Latin1).GetString(b, from, length).Trim('\0', ' ');
            if (text.Length > 0) names.Add((kind, text, system == 3 && language == 0x409 ? 0 : system == 1 && language == 0 ? 1 : 2));
        }
        return names.OrderBy(n => n.Order).Select(n => (n.Kind, n.Text)).ToList();
    }
}
