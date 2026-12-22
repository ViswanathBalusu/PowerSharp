// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>
/// One slide and a font whose lines can be worked out by hand: every character is half as wide as the font size, and a line is 1.2 times as high.
/// </summary>
internal sealed class FitTestDeck : IDisposable
{
    /// <param name="ascent">The ascent of the font in thousandths; its descent is 200. Only the text of charts has lines of this height.</param>
    public FitTestDeck(short ascent = 800)
    {
        Presentation = Presentation.Create();
        Slide = Presentation.Slides.Add(Presentation.Layouts[0]);
        foreach (Shape placeholder in Slide.Shapes.Shapes.ToArray())
        {
            Slide.Shapes.Shapes.Remove(placeholder);
        }

        TextBody probe = AddTextBox("x");
        var options = new FontOptions();
        Fonts = FontProvider.Create(options with
        {
            Sources = options.Sources with { MemoryFonts = [CreateFont(probe.Paragraphs[0].GetEffectiveEndProperties().Latin.Typeface, ascent: ascent)], IncludeSystemFonts = false },
        });
        Slide.Shapes.Shapes.Remove((AutoShape)probe.Owner!);
    }

    public Presentation Presentation { get; }

    public Slide Slide { get; }

    public FontProvider Fonts { get; }

    /// <summary>Adds a text box at (100, 100) pt whose insets are 0 and whose text has 20 pt, so that a line is 24 pt high and a character 10 pt wide.</summary>
    public TextBody AddTextBox(string text, double width = 200, double height = 24, Autofit? autofit = null)
    {
        AutoShape shape = Slide.Shapes.Shapes.AddTextBox(Bounds(100, 100, width, height), text);
        TextBody body = shape.TextBody!;
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Length.Zero;
        if (autofit is not null)
        {
            body.Properties.Autofit = autofit;
        }

        SetSize(body, 20);
        return body;
    }

    public static void SetSize(TextBody body, double points)
    {
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>())
        {
            run.Properties.Size = Length.FromPoints(points);
        }
    }

    public static Rect2D Bounds(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    public void Dispose()
    {
        Fonts.Dispose();
        Presentation.Dispose();
    }

    // A TrueType font with the characters U+0020 to U+007E without outlines.
    internal static byte[] CreateFont(string family, ushort advance = 500, short ascent = 800)
    {
        const int Glyphs = 96;
        byte[] metrics = new byte[Glyphs * 4];
        for (int i = 0; i < Glyphs; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(metrics.AsSpan(i * 4), advance);
        }

        (string Tag, byte[] Data)[] tables =
        [
            ("OS/2", Words([4, 500, 400, 5, 0, .. new int[11], 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x40, 0x20, 0x7E, ascent, -200, 0, ascent, 200, 0, 0, 0, 0, 500, 700, 0, 0x20, 0])),
            ("cmap", Words([0, 1, 3, 1, 0, 12, 4, 32, 0, 4, 0, 0, 0, 0x7E, 0xFFFF, 0, 0x20, 0xFFFF, -31, 1, 0, 0])),
            ("glyf", new byte[4]),
            ("head", Words([1, 0, 1, 0, 0, 0, 0x5F0F, 0x3CF5, 0, 1000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 500, 700, 0, 8, 2, 0, 0])),
            ("hhea", Words([1, 0, ascent, -200, 0, 500, 0, 0, 500, 1, 0, 0, 0, 0, 0, 0, 0, Glyphs])),
            ("hmtx", metrics),
            ("loca", new byte[(Glyphs + 1) * 2]),
            ("maxp", Words([1, 0, Glyphs, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0])),
            ("name", Name(family)),
            ("post", Words([3, .. new int[15]])),
        ];
        var directory = new List<byte>(Words([1, 0, tables.Length, 0, 0, 0]));
        var body = new List<byte>();
        foreach ((string tag, byte[] data) in tables)
        {
            byte[] record = new byte[16];
            _ = Encoding.ASCII.GetBytes(tag, record);
            BinaryPrimitives.WriteInt32BigEndian(record.AsSpan(8), 12 + (16 * tables.Length) + body.Count);
            BinaryPrimitives.WriteInt32BigEndian(record.AsSpan(12), data.Length);
            directory.AddRange(record);
            body.AddRange(data);
            body.AddRange(new byte[-body.Count & 3]);
        }

        return [.. directory, .. body];
    }

    private static byte[] Name(string family)
    {
        byte[] text = Encoding.BigEndianUnicode.GetBytes(family);
        byte[] style = Encoding.BigEndianUnicode.GetBytes("Regular");
        return
        [
            .. Words([0, 2, 30, 3, 1, 0x409, 1, text.Length, 0, 3, 1, 0x409, 2, style.Length, text.Length]),
            .. text,
            .. style,
        ];
    }

    private static byte[] Words(int[] values)
    {
        byte[] bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2), unchecked((ushort)values[i]));
        }

        return bytes;
    }
}
