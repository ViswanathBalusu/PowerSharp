// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Text.Fonts;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;
using Path = System.IO.Path;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>A document whose objects from 3 on are fonts and what they refer to, with a font factory.</summary>
internal sealed class FontTestDocument : IDisposable
{
    public FontTestDocument(IFontProvider? provider, params string[] objects)
        : this(provider, null, Array.ConvertAll(objects, static text => (text, (byte[]?)null)))
    {
    }

    public FontTestDocument(IFontProvider? provider, PdfImportLimits? limits, params (string Text, byte[]? Data)[] objects)
    {
        Document = PdfTestDocument.Open(limits, [("<< /Type /Catalog /Pages 2 0 R >>", null), ("<< /Type /Pages /Kids [] /Count 0 >>", null), .. objects]);
        Factory = new PdfFontFactory(Document.Store, new PdfStreamDecoder(Document.Store), provider);
    }

    public PdfTestDocument Document { get; }

    public PdfFontFactory Factory { get; }

    public PdfFont Get(int number)
    {
        return Factory.Get(new PdfReference(number, 0));
    }

    public static IReadOnlyList<PdfGlyph> Show(PdfFont font, params byte[] text)
    {
        List<PdfGlyph> glyphs = [];
        for (int i = 0; i < text.Length;)
        {
            PdfCode code = font.ReadCode(text.AsSpan(i));
            glyphs.Add(font.GetGlyph(code));
            i += code.Length;
        }

        return glyphs;
    }

    public static string GetText(PdfFont font, params byte[] text)
    {
        return string.Concat(Show(font, text).Select(g => g.Text));
    }

    /// <summary>Writes the outline of a glyph in font units: M, L, C and Z with their points.</summary>
    public static string Outline(FontFace face, uint glyph)
    {
        GraphicsPath path = ((IFontFaceRef)face).GetOutline(glyph);
        var text = new StringBuilder();
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            int count = verb switch { PathVerb.MoveTo or PathVerb.LineTo => 1, PathVerb.QuadTo => 2, PathVerb.CubicTo => 3, _ => 0 };
            text.Append(count == 0 ? 'Z' : verb.ToString()[0]);
            foreach (Vector2 point in path.Points.Slice(next, count))
            {
                text.Append(CultureInfo.InvariantCulture, $" {Math.Round(point.X * face.UnitsPerEm, 2)},{Math.Round(point.Y * face.UnitsPerEm, 2)}");
            }

            text.Append(' ');
            next += count;
        }

        return text.ToString().TrimEnd();
    }

    public static string Outline(FontFace face, string glyphName)
    {
        Assert.IsTrue(face.TryGetGlyphByName(glyphName, out ushort glyph), glyphName);
        return Outline(face, glyph);
    }

    public static string RepositoryPath(params string[] parts)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine([directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory), .. parts]);
    }

    public void Dispose()
    {
        Document.Dispose();
    }
}
