// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Tests.Fixtures;

namespace PowerSharp.Import.Pdf.Tests.Limits;

/// <summary>Files that ask for more than they should: they are small, but nest, repeat or expand without end.</summary>
internal static class HostileFiles
{
    /// <summary>Paints a blue square.</summary>
    public const string Area = "0 0 1 rg 10 10 20 20 re f ";

    public static string Repeat(string text, int count)
    {
        return new StringBuilder(text.Length * count).Insert(0, text, count).ToString();
    }

    public static string Join(int count, Func<int, string> text)
    {
        return string.Concat(Enumerable.Range(0, count).Select(text));
    }

    public static byte[] Pages(params string[] contents)
    {
        return PdfPagesFile.Create(contents);
    }

    public static byte[] Page(string content, string resources, string more = "")
    {
        return PdfTestDocument.File(PdfTestDocument.PageObjects(Encoding.Latin1.GetBytes(content + more), resources));
    }

    // Further objects start at 5.
    public static byte[] WithObjects(string content, params (string Text, byte[]? Data)[] objects)
    {
        return WithObjects(content, string.Empty, objects);
    }

    public static byte[] WithObjects(string content, string resources, params (string Text, byte[]? Data)[] objects)
    {
        return PdfTestDocument.File(PdfTestDocument.PageObjects(Encoding.Latin1.GetBytes(content), resources, objects));
    }

    public static byte[] Flate(string content)
    {
        using var data = new MemoryStream();
        using (var compressor = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
        {
            compressor.Write(Encoding.Latin1.GetBytes(content));
        }

        (string Text, byte[]? Data)[] objects = PdfTestDocument.PageObjects(data.ToArray(), string.Empty);
        objects[3].Text = "<< /Filter /FlateDecode >>";
        return PdfTestDocument.File(objects);
    }

    // A correct file whose cross-reference sections are a chain; the newest one lists all objects.
    public static byte[] Sections(int count, bool isLoop = false)
    {
        var file = new StringBuilder("%PDF-1.7\n");
        List<int> offsets = [];
        foreach (string text in new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents 4 0 R >>",
            $"<< /Length {Area.Length} >> stream\n{Area}\nendstream",
        })
        {
            offsets.Add(file.Length);
            _ = file.Append(CultureInfo.InvariantCulture, $"{offsets.Count} 0 obj {text} endobj\n");
        }

        int previous = isLoop ? file.Length : -1;
        for (int i = 0; i < count; i++)
        {
            int own = file.Length;
            _ = i < count - 1 ? file.Append("xref\n0 1\n0000000000 65535 f \n")
                : file.Append("xref\n0 5\n0000000000 65535 f \n").Append(string.Concat(offsets.Select(static offset => $"{offset:D10} 00000 n \n")));
            _ = file.Append("trailer << /Size 5 /Root 1 0 R ").Append(previous < 0 ? string.Empty : $"/Prev {previous} ").Append(">>\n");
            previous = own;
        }

        return Encoding.Latin1.GetBytes(file.Append(CultureInfo.InvariantCulture, $"startxref\n{previous}\n%%EOF\n").ToString());
    }

    // Each form paints the next one twice, so the last one would be painted two to the power of the levels times.
    public static byte[] FormBomb(int levels)
    {
        return WithObjects("/F Do", "/XObject << /F 5 0 R >>", [.. Enumerable.Range(0, levels).Select(static i => Form(6 + i, "/F Do 1 0 0 1 30 0 cm /F Do")), Form(99, Area)]);
    }

    public static (string Text, byte[]? Data) Form(int next, string content)
    {
        return ($"<< /Subtype /Form /BBox [0 0 200 100] /Resources << /XObject << /F {next} 0 R >> >> >>", Encoding.ASCII.GetBytes(content));
    }

    public static (string Text, byte[]? Data) Pattern(int next)
    {
        return ($"<< /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 5 5] /XStep 5 /YStep 5 /Resources << /Pattern << /P {next} 0 R >> >> >>", "0 0 5 5 re f /Pattern cs /P scn 0 0 5 5 re f"u8.ToArray());
    }

    // A font whose glyph shows a glyph of the next font.
    public static (string Text, byte[]? Data)[] Type3(int number)
    {
        return
        [
            ($"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /CharProcs << /a {number + 1} 0 R >> /Encoding << /Differences [97 /a] >> /FirstChar 97 /LastChar 97"
                + $" /Widths [1] /Resources << /Font << /F {number + 2} 0 R >> >> >>", null),
            ("<< >>", "1 0 d0 0 0 1 1 re f BT /F 1 Tf (a) Tj ET"u8.ToArray()),
        ];
    }

    public static byte[] Shading(string dictionary, byte[] data)
    {
        return WithObjects("/S sh", "/Shading << /S << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 200 0] /Function 5 0 R >> >>", (dictionary, data));
    }

    public static byte[] TextWithMap(string ranges)
    {
        const string Font = "/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /ToUnicode 5 0 R >> >>";
        return WithObjects("BT /F 9 Tf 9 9 Td (A) Tj ET", Font, ("<< >>", Encoding.ASCII.GetBytes("begincmap 1 begincodespacerange <00> <FF> endcodespacerange " + ranges + "endcmap")));
    }

    // A grid of square cells, each with a letter.
    public static byte[] Table(int size)
    {
        double step = 90.0 / size;
        string lines = Join(size + 1, i => FormattableString.Invariant($"5 {5 + (i * step):0.###} m 95 {5 + (i * step):0.###} l {5 + (i * step):0.###} 5 m {5 + (i * step):0.###} 95 l "));
        string texts = Join(size * size, i => FormattableString.Invariant($"BT /F 0.4 Tf {5.1 + (i % size * step):0.###} {5.1 + (i / size * step):0.###} Td (A) Tj ET "));
        return Page("0.1 w " + lines + "S ", "/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>", texts);
    }

    public static string Star(int points)
    {
        return Join(points, static i => FormattableString.Invariant($"{100 + (90 * Math.Cos(i * 2.5)):0.##} {50 + (45 * Math.Sin(i * 2.5)):0.##} {(i == 0 ? 'm' : 'l')} "));
    }
}
