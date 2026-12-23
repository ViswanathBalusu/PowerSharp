// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Rendering;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>
/// Pages with text at known places. The slide is 800 points high, coordinates are in its points with y down, and every glyph is half an em wide, a space a quarter,
/// from 0.8 em above the baseline to 0.2 em below it.
/// </summary>
internal sealed class TextPage : IDisposable
{
    public const double Height = 800;

    private readonly StringBuilder _content = new();
    private readonly SortedSet<char> _characters = [' '];
    private readonly List<(string Name, string Family, string Extra)> _fonts = [("F", "Unknown", string.Empty), ("V", "Unknown", string.Empty)];
    private readonly string _resources;
    private PdfTestDocument? _document;
    private ContentInterpreter? _interpreter;
    private PageContent? _page;

    public TextPage(string resources = "")
    {
        _resources = resources;
    }

    /// <summary>Whether the fonts of the page have glyphs: those of the test font set, without which the test is inconclusive.</summary>
    public bool HasFonts { get; init; }

    public static PdfMatrix ToSlide { get; } = new(1, 0, 0, -1, 0, Height);

    public PdfTestDocument Document => _document ??= Write();

    public ContentInterpreter Interpreter => _interpreter ??= new ContentInterpreter(Document.Document, fonts: new PdfFontFactory(Document.Store, Document.Document.Streams, HasFonts ? TestFonts.Provider : null));

    public IReadOnlyList<PageMark> Marks => (_page ??= Interpreter.Interpret(Document.Document.Pages.Pages.Single())).Marks;

    public LimitGuard Guard => Document.Store.Guard;

    /// <summary>Adds a font; its descriptor can have more entries.</summary>
    public TextPage Font(string name, string family, string descriptor = "")
    {
        _fonts.Add((name, family, descriptor));
        return this;
    }

    /// <summary>Shows text from a place on its baseline.</summary>
    public TextPage Text(double x, double y, double size, string text, string font = "F", double angle = 0)
    {
        return Raw(Place(x, y, size, angle, font) + "<" + Hex(text) + "> Tj ET");
    }

    /// <summary>Shows text with adjustments, which are written as [120], in thousandths of an em to the left.</summary>
    public TextPage Adjusted(double x, double y, double size, string text)
    {
        var parts = new StringBuilder("[");
        foreach (string part in text.Split('[', ']').Select(static (part, i) => (i % 2 == 0 ? "t" : "n") + part))
        {
            _ = part[0] == 'n' ? parts.Append(' ').Append(part.AsSpan(1)).Append(' ') : parts.Append('<').Append(Hex(part[1..])).Append('>');
        }

        return Raw(Place(x, y, size, 0, "F") + parts + "] TJ ET");
    }

    /// <summary>Shows lines one below the other.</summary>
    public TextPage Lines(double x, double y, double size, double pitch, params string[] lines)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            _ = Text(x, y + (i * pitch), size, lines[i]);
        }

        return this;
    }

    /// <summary>Fills a rectangle whose top left corner is given.</summary>
    public TextPage Fill(double x, double y, double width, double height)
    {
        return Raw(Invariant($"{x} {Height - y - height} {width} {height} re f"));
    }

    /// <summary>Draws a line.</summary>
    public TextPage Line(double x1, double y1, double x2, double y2, double width = 1)
    {
        return Raw(Invariant($"{width} w {x1} {Height - y1} m {x2} {Height - y2} l S"));
    }

    public TextPage Raw(string content)
    {
        _ = _content.Append(content).Append('\n');
        return this;
    }

    public string Hex(string text)
    {
        _characters.UnionWith(text);
        return string.Concat(text.Select(static c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)));
    }

    /// <summary>The glyphs of the page, those of each direction separate, without duplicates.</summary>
    public IReadOnlyList<FramedGlyphs> Glyphs()
    {
        return [.. GlyphBoxes.Create(Marks, ToSlide, Guard).Select(static frame => frame with { Glyphs = WordGrouper.RemoveDuplicates(frame.Glyphs) })];
    }

    public IReadOnlyList<TextLine> BuildLines()
    {
        IReadOnlyList<FramedGlyphs> frames = Glyphs();
        var builder = new LineBuilder(new WordGrouper(frames.SelectMany(static frame => frame.Glyphs)), Guard);
        return [.. frames.SelectMany(frame => builder.Build(frame.Frame, frame.Glyphs))];
    }

    /// <summary>The text of the lines from the top to the bottom, separated by bars.</summary>
    public string LineTexts()
    {
        return string.Join('|', BuildLines().Select(static line => line.Text));
    }

    public IReadOnlyList<TextBlock> Blocks(bool detectBullets = true)
    {
        return [.. XyCut.Cut(BuildLines()).Select(lines => ParagraphBuilder.Build(lines, detectBullets))];
    }

    public TextPlan Plan(TextConversionOptions? options = null, IReadOnlyList<PlacedLink>? links = null)
    {
        return new TextConverter(options ?? new TextConversionOptions(), Guard).Plan(Marks, ToSlide, links);
    }

    /// <summary>Makes a presentation with the text of the page on its slide.</summary>
    public Presentation Convert(TextConversionOptions? options = null, IReadOnlyList<PlacedLink>? links = null)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts.Single(static layout => layout.Name == "Blank"));
        foreach (TextItem item in Plan(options, links).Items)
        {
            _ = item.AddTo(slide.Shapes.Shapes);
        }

        return presentation;
    }

    /// <summary>Converts the page and returns the XML of the slide as a file has it.</summary>
    public string SlideXml(TextConversionOptions? options = null, IReadOnlyList<PlacedLink>? links = null)
    {
        using Presentation presentation = Convert(options, links);
        return SlideXml(presentation);
    }

    /// <summary>The texts of a drawn slide with the places of their first glyphs.</summary>
    public static IReadOnlyList<(string Text, double X, double Y)> Draw(Presentation presentation)
    {
        List<(string, double, double)> texts = [];
        var matrices = new Stack<Matrix3x2>([Matrix3x2.Identity]);
        DisplayList list = presentation.Slides[0].BuildDisplayList(new RenderOptions { Fonts = TestFonts.Options });
        foreach (Command command in list.Commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    matrices.Push(command.AsPushTransform(list.Payloads).Transform * matrices.Peek());
                    break;
                case Opcode.PopTransform:
                    _ = matrices.Pop();
                    break;
                case Opcode.DrawGlyphRun:
                    var run = (GlyphRun)list.Resources.GlyphRuns[command.AsDrawGlyphRun(list.Payloads).GlyphRun];
                    var place = Vector2.Transform(new Vector2(run.Origin.X, run.Origin.Y), matrices.Peek());
                    texts.Add((run.SourceText, place.X, place.Y));
                    break;
                default:
                    break;
            }
        }

        return texts;
    }

    public static string SlideXml(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        output.Position = 0;
        using var archive = new ZipArchive(output);
        using var reader = new StreamReader(archive.GetEntry("ppt/slides/slide1.xml")!.Open());
        return reader.ReadToEnd();
    }

    public static string Invariant(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }

    public void Dispose()
    {
        _document?.Dispose();
    }

    private static string Place(double x, double y, double size, double angle, string font)
    {
        // The angle is clockwise on the slide.
        double radians = -angle * Math.PI / 180;
        return Invariant($"BT /{font} {size} Tf {Math.Cos(radians):0.######} {Math.Sin(radians):0.######} {-Math.Sin(radians):0.######} {Math.Cos(radians):0.######} {x:0.####} {Height - y:0.####} Tm ");
    }

    private PdfTestDocument Write()
    {
        // Object 5 maps codes, which are UTF-16 units, to text; each font takes three more objects.
        var map = new StringBuilder("/CIDInit /ProcSet findresource begin 12 dict begin begincmap 1 begincodespacerange <0000> <FFFF> endcodespacerange\n");
        foreach (char[] part in _characters.Chunk(100))
        {
            _ = map.Append(part.Length).Append(" beginbfchar\n");
            foreach (char c in part)
            {
                _ = map.Append(Invariant($"<{(int)c:X4}> <{(int)c:X4}>\n"));
            }

            _ = map.Append("endbfchar\n");
        }

        _ = map.Append("endcmap end end");
        List<(string, byte[]?)> objects = [("<<>>", Encoding.ASCII.GetBytes(map.ToString()))];
        var fonts = new StringBuilder();
        foreach ((string name, string family, string extra) in _fonts)
        {
            int number = 5 + objects.Count;
            _ = fonts.Append(Invariant($"/{name} {number} 0 R "));
            objects.Add((Invariant($"<< /Type /Font /Subtype /Type0 /BaseFont /{family} /Encoding /Identity-{(name == "V" ? 'V' : 'H')} /ToUnicode 5 0 R /DescendantFonts [{number + 1} 0 R] >>"), null));
            objects.Add((Invariant($"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{family} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /DW {(name == "V" ? 1000 : 500)} /W [32 [250]] /FontDescriptor {number + 2} 0 R >>"), null));
            objects.Add((Invariant($"<< /Type /FontDescriptor /FontName /{family} /Flags 4 /Ascent 800 /Descent -200 {extra} >>"), null));
        }

        return PdfTestDocument.Page(_content.ToString(), $"/Font << {fonts}>> {_resources}", null, [.. objects]);
    }
}
