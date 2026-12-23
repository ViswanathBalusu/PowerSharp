// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// The font collection of a file that is being written (FR-PPT-315, FR-PPT-337): gives each typeface its index, and writes the <c>FontCollectionContainer</c> of the environment and
/// the <c>FontCollection10Container</c> of the document tags.
/// </summary>
/// <remarks>
/// <para>
/// A typeface gets the next index when a record first names it, so the pages are written before the document container and the indexes follow the order of the content. Names that
/// differ only in case are one font, with the first spelling.
/// </para>
/// <para>
/// <b>Hints.</b> <c>lfCharSet</c> and <c>lfPitchAndFamily</c> come from where the presentation declares them, a run, a bullet or the font scheme of a theme, else from the PANOSE
/// classification there, else they are 0, which PowerPoint 16.0 writes for a font without a hint (measured: Calibri 0x22, Arial 0x00). A later declaration fills in what an earlier
/// one left out.
/// </para>
/// <para>
/// <b>Embedding.</b> The fonts that the presentation embeds are written as <c>FontEmbedDataBlob</c> records behind their entity when the caller asks for it. The data of the
/// format is Embedded OpenType; other data is left out.
/// </para>
/// </remarks>
internal sealed class FontTableBuilder
{
    /// <summary>The reference that names no font.</summary>
    internal const ushort NoFont = 0xFFFF;

    private const int EntityLength = FontTable.EntityAtomLength;
    private const int NameBytes = FontTable.FaceNameCharacters * 2;

    // The name ends with a zero, which leaves 31 characters.
    private const int MaxNameLength = FontTable.FaceNameCharacters - 1;
    private const byte TrueType = 0x04;
    private const byte Subsetted = 0x01;
    private const int StyleCount = 4;

    private readonly Collection _fonts = new();
    private readonly Collection _fonts10 = new();
    private readonly Dictionary<string, (byte? Charset, byte? PitchFamily)> _hints = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the names of the fonts in the order of their indexes.</summary>
    internal IReadOnlyList<string> Names => _fonts.Names;

    /// <summary>Gets the names of the fonts of the collection for complex scripts in the order of their indexes.</summary>
    internal IReadOnlyList<string> Names10 => _fonts10.Names;

    /// <summary>Gives the index of a font, and adds the font when it is new.</summary>
    /// <param name="typeface">The resolved name, not a reference to the theme; empty or <see langword="null"/> for none.</param>
    /// <param name="declared">Where the font is declared, for its hints, or <see langword="null"/>.</param>
    /// <returns>The index, or <see cref="NoFont"/>.</returns>
    internal ushort GetIndex(string? typeface, TextFont? declared = null)
    {
        return Get(_fonts, typeface, declared);
    }

    /// <summary>Gives the index of a font in the collection that the text extensions of PowerPoint 2002 use, and adds the font when it is new.</summary>
    /// <param name="typeface">The resolved name.</param>
    /// <param name="declared">Where the font is declared, or <see langword="null"/>.</param>
    /// <returns>The index, or <see cref="NoFont"/>.</returns>
    internal ushort GetIndex10(string? typeface, TextFont? declared = null)
    {
        return Get(_fonts10, typeface, declared);
    }

    /// <summary>Notes what the font scheme of a theme says about its fonts.</summary>
    /// <param name="fonts">The font scheme.</param>
    internal void AddHints(FontScheme fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        foreach (ThemeFontCollection collection in (ReadOnlySpan<ThemeFontCollection>)[fonts.Major, fonts.Minor])
        {
            foreach (ThemeFont font in (ReadOnlySpan<ThemeFont>)[collection.Latin, collection.EastAsian, collection.ComplexScript])
            {
                if (!font.IsEmpty)
                {
                    AddHint(font.Typeface, font.Charset, font.PitchFamily, font.Panose);
                }
            }
        }
    }

    /// <summary>Writes the <c>FontCollectionContainer</c>.</summary>
    /// <param name="writer">The writer, in the environment.</param>
    /// <param name="embedded">The fonts whose data is written too.</param>
    internal void Write(RecordWriter writer, IReadOnlyList<EmbeddedFont> embedded)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(embedded);
        Write(writer, RecordType.FontCollection, _fonts, embedded);
    }

    /// <summary>Writes the <c>FontCollection10Container</c> when a text has a font for complex scripts.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT10</c> tag of the document.</param>
    internal void Write10(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_fonts10.Names.Count > 0)
        {
            Write(writer, RecordType.FontCollection10, _fonts10, []);
        }
    }

    // Kind 2 is Latin text: serif styles 2 to 10 have serifs and 11 to 15 have none, and proportion 9 is monospaced. Kinds 3 and 4 are script and decorative.
    private static byte? FromPanose(string? panose)
    {
        if (panose is null)
        {
            return null;
        }

        int serif = ReadByte(panose, 1);
        return ReadByte(panose, 0) switch
        {
            2 when ReadByte(panose, 3) == 9 => 0x31,
            2 when serif is >= 2 and <= 10 => 0x12,
            2 when serif is >= 11 and <= 15 => 0x22,
            3 => 0x42,
            4 => 0x52,
            _ => null,
        };
    }

    private static int ReadByte(string panose, int index)
    {
        return int.TryParse(panose.AsSpan(index * 2, Math.Min(2, Math.Max(panose.Length - (index * 2), 0))), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value)
            ? value
            : 0;
    }

    private static EmbeddedFont? Find(IReadOnlyList<EmbeddedFont> fonts, string name)
    {
        foreach (EmbeddedFont font in fonts)
        {
            if (string.Equals(font.Typeface, name, StringComparison.OrdinalIgnoreCase) && font.Format == EmbeddedFontFormat.Eot)
            {
                return font;
            }
        }

        return null;
    }

    private static void WriteData(RecordWriter writer, EmbeddedFont font)
    {
        // The order of the data of a font in the model is that of recInstance: regular, bold, italic, bold italic.
        ReadOnlySpan<IBlobSource?> styles = [font.Regular, font.Bold, font.Italic, font.BoldItalic];
        for (int style = 0; style < StyleCount; style++)
        {
            if (styles[style] is not { } data)
            {
                continue;
            }

            writer.BeginAtom((ushort)RecordType.FontEmbedDataBlob, instance: (ushort)style);
            byte[] buffer = new byte[16 * 1024];
            using Stream stream = data.OpenRead();
            for (int read = stream.Read(buffer); read > 0; read = stream.Read(buffer))
            {
                writer.Write(buffer.AsSpan(0, read));
            }

            writer.EndAtom();
        }
    }

    private ushort Get(Collection collection, string? typeface, TextFont? declared)
    {
        if (string.IsNullOrEmpty(typeface))
        {
            return NoFont;
        }

        if (declared is not null)
        {
            AddHint(typeface, declared.Charset, declared.PitchFamily, declared.Panose);
        }

        return collection.GetIndex(typeface);
    }

    private void AddHint(string typeface, byte? charset, byte? pitchFamily, string? panose)
    {
        (byte? Charset, byte? PitchFamily) known = _hints.GetValueOrDefault(typeface);
        _hints[typeface] = (known.Charset ?? charset, known.PitchFamily ?? pitchFamily ?? FromPanose(panose));
    }

    private void Write(RecordWriter writer, RecordType type, Collection collection, IReadOnlyList<EmbeddedFont> embedded)
    {
        writer.BeginContainer((ushort)type);
        Span<byte> entity = stackalloc byte[EntityLength];
        for (int i = 0; i < collection.Names.Count; i++)
        {
            string name = collection.Names[i];
            EmbeddedFont? font = Find(embedded, name);
            (byte? charset, byte? pitchFamily) = _hints.GetValueOrDefault(name);
            entity.Clear();
            _ = Encoding.Unicode.GetBytes(name.AsSpan(0, Math.Min(name.Length, MaxNameLength)), entity);
            entity[NameBytes] = charset ?? 0;
            entity[NameBytes + 1] = font is { IsSubset: true } ? Subsetted : (byte)0;
            entity[NameBytes + 2] = TrueType;
            entity[NameBytes + 3] = pitchFamily ?? 0;
            writer.WriteAtom((ushort)RecordType.FontEntityAtom, entity, instance: (ushort)i);
            if (font is not null)
            {
                WriteData(writer, font);
            }
        }

        writer.EndContainer();
    }

    private sealed class Collection
    {
        private readonly Dictionary<string, ushort> _indexes = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _names = [];

        internal List<string> Names => _names;

        // recInstance has 12 bits, so a font behind the 4096th falls back to the first one.
        internal ushort GetIndex(string name)
        {
            if (_indexes.TryGetValue(name, out ushort index))
            {
                return index;
            }

            if (_names.Count > RecordHeader.MaxInstance)
            {
                return 0;
            }

            index = (ushort)_names.Count;
            _names.Add(name);
            _indexes.Add(name, index);
            return index;
        }
    }
}
