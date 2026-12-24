// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>A typeface that the presentation uses, with what the model knows about it (spec 23 FR-ODP-390, FR-ODP-416).</summary>
/// <param name="Name">The family name as the styles write it in <c>style:font-name</c>.</param>
/// <param name="PitchFamily">The pitch and family byte of the model's font reference (the <c>lfPitchAndFamily</c> of the Windows <c>LOGFONT</c>: pitch in the low two bits, family in the high nibble), or <see langword="null"/> when the model has none.</param>
/// <param name="Panose">The PANOSE classification as 20 hexadecimal digits, or <see langword="null"/>.</param>
/// <param name="Charset">The Windows character set number of the model's font reference, or <see langword="null"/>.</param>
/// <param name="EmbeddedData">The font file that the presentation embeds for the typeface (OpenType, TrueType or WOFF), or <see langword="null"/> when it embeds none.</param>
/// <param name="EmbeddingPermitted">Whether the license of the font (its <c>fsType</c>) permits embedding it in the file that is written.</param>
internal sealed record OdfFontSource(
    string Name,
    byte? PitchFamily = null,
    string? Panose = null,
    byte? Charset = null,
    IBlobSource? EmbeddedData = null,
    bool EmbeddingPermitted = false);

/// <summary>
/// Writes the font face declarations of a part (spec 23 FR-ODP-390, FR-ODP-416): one <c>style:font-face</c> for every typeface that the styles of the
/// part use, in <c>office:font-face-decls</c>, and the font files that are embedded under <c>Fonts/</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Declaration.</b> A face is named by the typeface (<c>style:name</c> is what <c>style:font-name</c> of the styles refers to) and has
/// <c>svg:font-family</c> (the name, quoted as CSS does when it is not a plain identifier), the generic family (<c>style:font-family-generic</c>: roman,
/// swiss, modern, script, decorative from the family nibble of the model's pitch and family byte, and <c>system</c> when the model has none, as
/// LibreOffice declares a face it knows nothing about), the pitch (<c>style:font-pitch</c>: fixed or variable, variable when the model has none), the
/// character set <c>x-symbol</c> for a symbol font, and <c>svg:panose-1</c> as ten decimal numbers when the model has the classification. The faces are
/// written in ordinal order of their names, so equal input gives equal bytes.
/// </para>
/// <para>
/// <b>Embedding.</b> A font that the presentation embeds is written under <c>Fonts/</c> (named by its content, <see cref="OdfPackageNames.FontPath"/>) with
/// <c>svg:font-face-src</c>, <c>svg:font-face-uri</c> and <c>svg:font-face-format</c> when <see cref="OdpSaveOptions.EmbedFonts"/> is set, the license permits
/// it, the file is not larger than <c>MaxFontBytes</c> and it is a font that ODF has a format name for (TrueType, OpenType, WOFF, WOFF2); otherwise it is
/// dropped and reported as PS2362 (FR-ODP-416). The file is added to the package when <see cref="Add(OdfFontSource)"/> is called, because the package is
/// complete before the parts are written; <see cref="Write"/> writes the declarations only, and may be called for each part that has declarations.
/// </para>
/// <para>
/// Only one file is embedded for a typeface: the model keeps the regular, bold, italic and bold italic files of an embedded font apart and ODF has no
/// way to say which style a <c>svg:font-face-uri</c> is for, so the caller gives the one that it wants to embed. The writer is for one save and is not
/// thread-safe.
/// </para>
/// </remarks>
internal sealed class FontFaceWriter
{
    private const int PrefixLength = 16;
    private const byte SymbolCharset = 2;

    private readonly bool _embedFonts;
    private readonly Action<string, string, IBlobSource> _addFile;
    private readonly OperationScope _scope;
    private readonly SortedDictionary<string, Face> _faces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BlobId> _paths = new(StringComparer.Ordinal);

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="options">The options of the save: <see cref="OdpSaveOptions.EmbedFonts"/>.</param>
    /// <param name="addFile">Adds a file to the package or the flat document: the path, the media type and the content.</param>
    /// <param name="scope">The operation scope: the limits, the diagnostics and the cancellation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public FontFaceWriter(OdpSaveOptions options, Action<string, string, IBlobSource> addFile, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(addFile);
        ArgumentNullException.ThrowIfNull(scope);
        _embedFonts = options.EmbedFonts;
        _addFile = addFile;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Gets the number of faces that are declared.</summary>
    public int Count => _faces.Count;

    /// <summary>Gets the names of the declared faces, in ordinal order.</summary>
    public IReadOnlyCollection<string> Names => _faces.Keys;

    /// <summary>Declares a face by its name alone, as <c>style:font-name</c> of the styles uses it. A face that is already declared stays as it is.</summary>
    /// <param name="name">The typeface name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public void Add(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Add(new OdfFontSource(name));
    }

    /// <summary>Declares the faces of the typefaces that the styles collected (<see cref="OutlineStyleWriter.Typefaces"/>).</summary>
    /// <param name="names">The typeface names.</param>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> is <see langword="null"/>.</exception>
    public void AddRange(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        foreach (string name in names)
        {
            Add(name);
        }
    }

    /// <summary>Declares a face with what the model knows about it, and embeds its font file when that is asked for and permitted.</summary>
    /// <param name="source">The typeface.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public void Add(OdfFontSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(source.Name);
        _scope.Cancellation.ThrowIfCancellationRequested();
        string name = Sanitize(source.Name);
        if (name.Length == 0)
        {
            return;
        }

        if (!_faces.TryGetValue(name, out Face? face))
        {
            face = new Face(name);
            _faces.Add(name, face);
        }

        // The first description of a face wins; a later one only fills what the first did not know.
        face.PitchFamily ??= source.PitchFamily;
        face.Panose ??= source.Panose;
        face.Charset ??= source.Charset;
        if (source.EmbeddedData is { } data && face.FontPath is null)
        {
            face.FontPath = Embed(name, data, source.EmbeddingPermitted, out string? format);
            face.FontFormat = format;
        }
    }

    /// <summary>Writes the declarations as the children of <c>office:font-face-decls</c>; the element itself is the caller's.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void Write(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (Face face in _faces.Values)
        {
            MasterPageWriter.Start(writer, OdfNamespace.Style, "font-face");
            MasterPageWriter.Attribute(writer, OdfNamespace.Style, "name", face.Name);
            MasterPageWriter.Attribute(writer, OdfNamespace.Svg, "font-family", Family(face.Name));
            MasterPageWriter.Attribute(writer, OdfNamespace.Style, "font-family-generic", Generic(face.PitchFamily));
            MasterPageWriter.Attribute(writer, OdfNamespace.Style, "font-pitch", Pitch(face.PitchFamily));
            if (face.Charset == SymbolCharset)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Style, "font-charset", "x-symbol");
            }

            if (Panose(face.Panose) is { } panose)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Svg, "panose-1", panose);
            }

            if (face.FontPath is not null)
            {
                MasterPageWriter.Start(writer, OdfNamespace.Svg, "font-face-src");
                MasterPageWriter.Start(writer, OdfNamespace.Svg, "font-face-uri");
                MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "href", face.FontPath);
                MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "type", "simple");
                MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "actuate", "onRequest");
                MasterPageWriter.Start(writer, OdfNamespace.Svg, "font-face-format");
                MasterPageWriter.Attribute(writer, OdfNamespace.Svg, "string", face.FontFormat!);
                writer.WriteEndElement();
                writer.WriteEndElement();
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }
    }

    // The family nibble of the pitch and family byte; a face without the byte is declared as the system face, as LibreOffice declares a face it does not know.
    private static string Generic(byte? pitchFamily)
    {
        return pitchFamily is { } value
            ? (value & 0xF0) switch
            {
                0x10 => "roman",
                0x20 => "swiss",
                0x30 => "modern",
                0x40 => "script",
                0x50 => "decorative",
                _ => "system",
            }
            : "system";
    }

    private static string Pitch(byte? pitchFamily)
    {
        return pitchFamily is { } value && (value & 0x03) == 1 ? "fixed" : "variable";
    }

    // svg:font-family is a CSS family list: a name that is not a plain identifier is quoted.
    private static string Family(string name)
    {
        bool plain = name.Length > 0 && !char.IsAsciiDigit(name[0]) && name[0] != '-';
        foreach (char c in name)
        {
            plain &= char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
        }

        if (plain)
        {
            return name;
        }

        char quote = name.Contains('\'', StringComparison.Ordinal) && !name.Contains('"', StringComparison.Ordinal) ? '"' : '\'';
        return quote + name.Replace(quote.ToString(), string.Empty, StringComparison.Ordinal) + quote;
    }

    // svg:panose-1 is ten decimal numbers separated by spaces; the model holds the ten bytes as 20 hexadecimal digits.
    private static string? Panose(string? digits)
    {
        if (digits is null || digits.Length != 20)
        {
            return null;
        }

        var text = new StringBuilder(30);
        for (int i = 0; i < 10; i++)
        {
            if (!byte.TryParse(digits.AsSpan(i * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte value))
            {
                return null;
            }

            if (i > 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    private string? Embed(string name, IBlobSource data, bool permitted, out string? format)
    {
        format = null;
        if (!_embedFonts || !permitted || data.Length <= 0 || data.Length > _scope.Limits.MaxFontBytes)
        {
            Dropped(name);
            return null;
        }

        byte[] prefix = new byte[PrefixLength];
        int read = ReadPrefix(data, prefix);
        string extension = FlatOdfResourceNames.FontExtension(prefix.AsSpan(0, read));
        (string? mediaType, string? formatName) = extension switch
        {
            "ttf" => ("font/ttf", "truetype"),
            "otf" => ("font/otf", "opentype"),
            "woff" => ("font/woff", "woff"),
            "woff2" => ("font/woff2", "woff2"),
            _ => (null, null),
        };
        if (mediaType is null || formatName is null)
        {
            Dropped(name);
            return null;
        }

        BlobId id;
        using (Stream stream = data.OpenRead())
        {
            id = BlobId.Compute(stream);
        }

        string path = string.Empty;
        for (int digits = OdfPackageNames.HashDigits; digits <= BlobId.HexLength; digits += 4)
        {
            path = OdfPackageNames.FontPath(id, prefix.AsSpan(0, read), digits);
            if (!_paths.TryGetValue(path, out BlobId known) || known == id)
            {
                break;
            }
        }

        if (_paths.TryAdd(path, id))
        {
            _addFile(path, mediaType, data);
        }

        format = formatName;
        return path;
    }

    private void Dropped(string name)
    {
        Losses.Report(DiagnosticDescriptors.EmbeddedFontDropped2, "odf.font." + name);
    }

    private static int ReadPrefix(IBlobSource data, byte[] prefix)
    {
        if (data.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            int count = Math.Min(prefix.Length, memory.Length);
            memory.Span[..count].CopyTo(prefix);
            return count;
        }

        using Stream stream = data.OpenRead();
        int total = 0;
        while (total < prefix.Length)
        {
            int read = stream.Read(prefix, total, prefix.Length - total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static string Sanitize(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = result.Append(c).Append(text[i + 1]);
                i++;
            }
            else if (XmlConvert.IsXmlChar(c))
            {
                _ = result.Append(c);
            }
        }

        return result.ToString();
    }

    private sealed class Face
    {
        public Face(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public byte? PitchFamily { get; set; }

        public string? Panose { get; set; }

        public byte? Charset { get; set; }

        public string? FontPath { get; set; }

        public string? FontFormat { get; set; }
    }
}
