// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>Fonts with the characters U+0020 to U+007E for the tests of embedding, and what a saved file has of them.</summary>
internal static class EmbeddingTestFont
{
    // OS/2 is the first of ten tables, behind the directory of 12 + 10 * 16 bytes.
    private const int Os2 = 172;

    /// <summary>Makes a font file.</summary>
    /// <param name="family">The family name.</param>
    /// <param name="advance">The width of every character in thousandths.</param>
    /// <param name="fsType">The embedding permissions.</param>
    /// <param name="bold">Whether the font is the bold one of the family.</param>
    public static byte[] Create(string family, ushort advance = 500, ushort fsType = 0, bool bold = false)
    {
        byte[] font = FitTestDeck.CreateFont(family, advance);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(Os2 + 8), fsType);
        if (bold)
        {
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(Os2 + 4), 700);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(Os2 + 62), 0x20);
        }

        return font;
    }

    public static FontProvider CreateProvider(params byte[][] fonts)
    {
        var options = new FontOptions();
        return FontProvider.Create(options with { Sources = options.Sources with { MemoryFonts = [.. fonts.Select(static font => (ReadOnlyMemory<byte>)font)], IncludeSystemFonts = false } });
    }

    public static IBlobSource Store(Presentation presentation, byte[] data)
    {
        return presentation.Blobs.Get(presentation.Blobs.Add(data));
    }

    public static void SetFont(TextBody body, string typeface)
    {
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>())
        {
            run.Properties.Latin = new TextFont(typeface);
        }
    }

    public static byte[] Save(Presentation presentation, IDiagnosticsSink? sink = null, LayoutServices? layout = null)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx, new SaveOptions
        {
            Layout = layout ?? RenderingLayoutServices.Default,
            Diagnostics = new DiagnosticsOptions { Sink = sink ?? DiagnosticsSinks.Null },
        });
        return stream.ToArray();
    }

    /// <summary>Gets the font parts of a saved file by name.</summary>
    public static SortedDictionary<string, byte[]> GetParts(byte[] file)
    {
        var parts = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        using var zip = new ZipArchive(new MemoryStream(file));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/fonts/", StringComparison.Ordinal)))
        {
            using var content = new MemoryStream();
            using Stream stream = entry.Open();
            stream.CopyTo(content);
            parts.Add(entry.FullName, content.ToArray());
        }

        return parts;
    }

    /// <summary>Gets the characters of an EOT file, without the space.</summary>
    public static string GetCharacters(byte[] eot)
    {
        FontFace face = FontFace.Load(EotCodec.Decode(eot).FontData).Single();
        return string.Concat(Enumerable.Range(0x21, 0x5E).Where(character => face.TryGetGlyph(character, out _)).Select(static character => (char)character));
    }
}
