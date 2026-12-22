// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// The layout calibration tool (T12.25.01, TR-LYT-006).
//
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- self-test
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- cases <cases.json>
//   dotnet run tools/LayoutCalibration/LayoutCalibration.cs -- compare <cases.json> <deck.pdf> [-v]
//
// "cases" writes the text boxes that isolate the constants of chapter 12 section 6.21. PowerPoint makes a deck of them and exports it to
// PDF (corpus/reference/calibration/New-CalibrationDecks.ps1). "compare" reads the positions of the glyphs from the text operators of the
// PDF and compares line breaks and baselines with the layout of PowerSharp.

#:project ../../src/PowerSharp.Text/PowerSharp.Text.csproj
#:property PublishAot=false

using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

switch (args)
{
    case ["self-test"]:
        return SelfTest.Run();
    case ["cases", var output]:
        File.WriteAllText(output, JsonSerializer.Serialize(Cases.All(), CaseJson.Default.ListCalibrationCase));
        return 0;
    case ["compare", var casesPath, var pdfPath, .. var rest]:
        return Comparison.Run(JsonSerializer.Deserialize(File.ReadAllText(casesPath), CaseJson.Default.ListCalibrationCase)!, PdfText.Read(File.ReadAllBytes(pdfPath)), rest is ["-v"]);
    default:
        Console.Error.WriteLine("usage: self-test | cases <cases.json> | compare <cases.json> <deck.pdf> [-v]");
        return 2;
}

/// <summary>A text box on a slide of its own, which isolates one constant. Lengths are points.</summary>
internal sealed record CalibrationCase(string Id, string Constant, string Font, float Size, float Width, string[] Paragraphs)
{
    public float Left { get; init; } = 36;

    public float Top { get; init; } = 36;

    public float Height { get; init; } = 460;

    // A multiple of single spacing, or points when LineSpacingInPoints.
    public float LineSpacing { get; init; } = 1;

    public bool LineSpacingInPoints { get; init; }

    public float SpaceBefore { get; init; }

    public bool SpaceBeforeInPoints { get; init; }

    public bool Bold { get; init; }

    public bool Justify { get; init; }

    public string Anchor { get; init; } = "top";

    // Raises or lowers the second word of every paragraph, as a fraction of the size.
    public float BaselineShift { get; init; }

    public bool SmallCaps { get; init; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(List<CalibrationCase>))]
internal sealed partial class CaseJson : JsonSerializerContext;

internal static class Cases
{
    private const string Words = "Layout engines place every word on a line until the next one no longer fits, and then they start another line below it. "
        + "Small differences of advances, kerning and rounding move a break, so that each paragraph is a test of its own.";

    private const string Short = "Hamburgefonstiv quick brown fox";

    public static List<CalibrationCase> All()
    {
        var cases = new List<CalibrationCase>();
        foreach (string font in (string[])["Arial", "Calibri", "Times New Roman", "Verdana"])
        {
            string key = font.Split(' ')[0].ToLowerInvariant();
            cases.Add(new("single-" + key + "-18", "LineMetricsSource", font, 18, 400, [Short, Short, Short, Short]));
            cases.Add(new("single-" + key + "-40", "LineMetricsSource", font, 40, 600, [Short, Short, Short, Short]));
            foreach (int width in (int[])[200, 317, 455])
            {
                cases.Add(new("wrap-" + key + "-" + width.ToString(CultureInfo.InvariantCulture), "line breaks", font, 16, width, [Words, Words]));
            }
        }

        CalibrationCase spacing = new("percent-90", "PercentSpacingPlacement", "Arial", 24, 320, [Words, Short]) { LineSpacing = 0.9f };
        cases.Add(spacing);
        cases.Add(spacing with { Id = "percent-150", LineSpacing = 1.5f });
        cases.Add(spacing with { Id = "exact-20", Constant = "ExactSpacingBaseline", LineSpacing = 20, LineSpacingInPoints = true });
        cases.Add(spacing with { Id = "exact-40", Constant = "ExactSpacingBaseline", LineSpacing = 40, LineSpacingInPoints = true });
        cases.Add(spacing with { Id = "before-percent", Constant = "SpacePercentBase", LineSpacing = 1, SpaceBefore = 0.5f, Paragraphs = [Short, Short, Short] });
        cases.Add(spacing with { Id = "before-points", Constant = "HonorSpaceFirstLastParagraph", LineSpacing = 1, SpaceBefore = 18, SpaceBeforeInPoints = true, Paragraphs = [Short, Short] });
        cases.Add(new("super", "SuperSubScale", "Arial", 32, 700, [Short, Short]) { BaselineShift = 0.3f });
        cases.Add(new("sub", "SuperSubScale", "Arial", 32, 700, [Short, Short]) { BaselineShift = -0.25f });
        cases.Add(new("smallcaps", "SmallCapsScale", "Calibri", 28, 700, [Short, Short]) { SmallCaps = true });
        cases.Add(new("bold-wrap", "advances of bold faces", "Arial", 16, 317, [Words]) { Bold = true });
        cases.Add(new("justify", "justification", "Arial", 16, 317, [Words]) { Justify = true });
        cases.Add(new("anchor-middle", "anchoring", "Arial", 20, 320, [Short, Short]) { Anchor = "middle" });
        cases.Add(new("anchor-bottom", "anchoring", "Arial", 20, 320, [Short, Short]) { Anchor = "bottom" });
        return cases;
    }
}

internal static class Comparison
{
    public static int Run(List<CalibrationCase> cases, List<List<PdfGlyph>> pages, bool verbose)
    {
        if (pages.Count != cases.Count)
        {
            Console.Error.WriteLine("The PDF has " + pages.Count.ToString(CultureInfo.InvariantCulture) + " pages for " + cases.Count.ToString(CultureInfo.InvariantCulture) + " cases.");
            return 1;
        }

        using var fonts = FontProvider.Create();
        var totals = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        int[] total = new int[4];
        Console.WriteLine("case | constant | paragraphs with equal breaks | baselines within 0.5 pt | largest difference (pt)");
        for (int i = 0; i < cases.Count; i++)
        {
            CalibrationCase item = cases[i];
            List<(string Text, double Baseline)> expected = PdfText.Lines(pages[i], item.Size);
            List<(int Paragraph, string Text, double Baseline)> actual = Layout(item, fonts);
            int[] counts = new int[4];
            double largest = 0;
            int at = 0;
            foreach (IGrouping<int, (int Paragraph, string Text, double Baseline)> paragraph in actual.GroupBy(static l => l.Paragraph))
            {
                string text = Squeeze(item.Paragraphs[paragraph.Key]);

                // The PDF lines of this paragraph: those that make up its text.
                var lines = new List<(string Text, double Baseline)>();
                var joined = new StringBuilder();
                while (at < expected.Count && joined.Length < text.Length)
                {
                    joined.Append(expected[at].Text);
                    lines.Add(expected[at++]);
                }

                List<(int Paragraph, string Text, double Baseline)> mine = [.. paragraph];
                counts[1]++;
                bool equal = mine.Count == lines.Count && mine.Zip(lines).All(static p => string.Equals(p.First.Text, p.Second.Text, StringComparison.OrdinalIgnoreCase));
                counts[0] += equal ? 1 : 0;
                for (int line = 0; line < Math.Max(mine.Count, lines.Count); line++)
                {
                    counts[3]++;
                    double difference = line < mine.Count && line < lines.Count ? mine[line].Baseline - lines[line].Baseline : double.NaN;
                    if (Math.Abs(difference) <= 0.5)
                    {
                        counts[2]++;
                    }

                    if (Math.Abs(difference) > Math.Abs(largest))
                    {
                        largest = difference;
                    }

                    if (verbose)
                    {
                        Console.WriteLine(FormattableString.Invariant($"    {(line < lines.Count ? lines[line].Baseline : 0):F2} {(line < lines.Count ? lines[line].Text : string.Empty)} | {(line < mine.Count ? mine[line].Baseline : 0):F2} {(line < mine.Count ? mine[line].Text : string.Empty)}"));
                    }
                }
            }

            Console.WriteLine(FormattableString.Invariant($"{item.Id} | {item.Constant} | {counts[0]}/{counts[1]} | {counts[2]}/{counts[3]} | {largest:F2}"));
            if (!totals.TryGetValue(item.Constant, out int[]? sums))
            {
                totals.Add(item.Constant, sums = new int[4]);
            }

            for (int c = 0; c < 4; c++)
            {
                sums[c] += counts[c];
                total[c] += counts[c];
            }
        }

        Console.WriteLine();
        foreach ((string constant, int[] sums) in totals)
        {
            Console.WriteLine(FormattableString.Invariant($"{constant}: breaks {sums[0]}/{sums[1]}, baselines {sums[2]}/{sums[3]}"));
        }

        Console.WriteLine(FormattableString.Invariant($"all: breaks {100.0 * total[0] / total[1]:F1} % (target 98), baselines {100.0 * total[2] / total[3]:F1} % (target 95)"));
        return 0;
    }

    private static string Squeeze(string text)
    {
        return new string([.. text.Where(static c => !char.IsWhiteSpace(c))]);
    }

    // The lines of the layout of a case: their paragraph, their text without spaces and their baseline from the top of the slide.
    private static List<(int Paragraph, string Text, double Baseline)> Layout(CalibrationCase item, FontProvider fonts)
    {
        var slot = new FontSlotRequest(item.Font);
        var style = new LayoutRunStyle
        {
            Fonts = new FontSlotRequests(slot, slot, slot),
            SizePt = item.Size,
            Language = "en-US",
            Bold = item.Bold,
            KerningMinSizePt = 0,
            Caps = item.SmallCaps ? LayoutCaps.Small : default,
        };
        var paragraphStyle = new LayoutParagraphStyle
        {
            Alignment = item.Justify ? LayoutAlignment.Justify : default,
            LineSpacing = new LayoutSpacing(item.LineSpacingInPoints, item.LineSpacing),
            SpaceBefore = new LayoutSpacing(item.SpaceBeforeInPoints, item.SpaceBefore),
        };
        var paragraphs = new List<LayoutParagraph>();
        foreach (string text in item.Paragraphs)
        {
            var inlines = new List<LayoutInline>();
            int first = text.IndexOf(' ', StringComparison.Ordinal) + 1;
            int second = text.IndexOf(' ', first);
            if (item.BaselineShift != 0 && first > 0 && second > first)
            {
                inlines.Add(new LayoutInline.Text(text[..first], style, 0, first));
                inlines.Add(new LayoutInline.Text(text[first..second], style with { BaselineShift = item.BaselineShift }, first, second - first));
                inlines.Add(new LayoutInline.Text(text[second..], style, second, text.Length - second));
            }
            else
            {
                inlines.Add(new LayoutInline.Text(text, style, 0, text.Length));
            }

            paragraphs.Add(new LayoutParagraph(paragraphStyle, inlines, style, null, paragraphs.Count));
        }

        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(item.Width, item.Height),
            Box = new TextBoxSettings { Anchor = item.Anchor switch { "middle" => LayoutAnchor.Center, "bottom" => LayoutAnchor.Bottom, _ => LayoutAnchor.Top } },
            Paragraphs = paragraphs,
        };
        TextLayout layout = TextLayoutEngine.Layout(input, fonts);
        return
        [
            .. layout.Lines.Select(line => (
                line.ParagraphIndex,
                Squeeze(item.Paragraphs[line.ParagraphIndex].Substring(line.Start, Math.Min(line.Length, item.Paragraphs[line.ParagraphIndex].Length - line.Start))),
                (double)item.Top + Vector2.Transform(new Vector2(0, line.BaselinePt), layout.FrameTransform).Y)),
        ];
    }
}

/// <summary>A glyph of a PDF page: its origin from the left and the top of the page, in points, and its text.</summary>
internal sealed record PdfGlyph(double X, double Y, double Size, string Text);

/// <summary>A minimal reader of the text of a PDF file: the objects, the page tree, the content streams and the text operators.</summary>
internal sealed class PdfText
{
    private readonly byte[] _data;
    private readonly Dictionary<int, object?> _objects = [];

    private PdfText(byte[] data)
    {
        _data = data;
    }

    public static List<List<PdfGlyph>> Read(byte[] data)
    {
        var pdf = new PdfText(data);
        pdf.ReadObjects();
        Dictionary<string, object?> catalog = pdf._objects.Values.OfType<Dictionary<string, object?>>().First(static d => d.GetValueOrDefault("Type") is "/Catalog");
        var pages = new List<List<PdfGlyph>>();
        pdf.Walk(pdf.Dictionary(catalog["Pages"]), null, null, pages);
        return pages;
    }

    /// <summary>The lines of a page from the top: glyphs whose baselines are close, in the order of x, without spaces.</summary>
    public static List<(string Text, double Baseline)> Lines(List<PdfGlyph> glyphs, double size)
    {
        var lines = new List<List<PdfGlyph>>();
        foreach (PdfGlyph glyph in glyphs.Where(static g => !string.IsNullOrWhiteSpace(g.Text)).OrderBy(static g => g.Y))
        {
            if (lines.Count == 0 || glyph.Y - lines[^1][0].Y > size * 0.45)
            {
                lines.Add([]);
            }

            lines[^1].Add(glyph);
        }

        return
        [
            .. lines.Select(static line => (
                string.Concat(line.OrderBy(static g => g.X).Select(static g => g.Text)),
                line.GroupBy(static g => Math.Round(g.Y, 2)).OrderByDescending(static g => g.Count()).First().Key)),
        ];
    }

    private void ReadObjects()
    {
        string text = Encoding.Latin1.GetString(_data);
        int at = 0;
        while ((at = text.IndexOf(" obj", at, StringComparison.Ordinal)) >= 0)
        {
            int start = at;
            while (start > 0 && (char.IsAsciiDigit(text[start - 1]) || text[start - 1] == ' '))
            {
                start--;
            }

            at += 4;
            string[] parts = text[start..(at - 4)].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
            {
                continue;
            }

            var lexer = new PdfLexer(_data, at);
            object? value = lexer.Read();
            if (value is Dictionary<string, object?> dictionary && lexer.Read() is PdfKeyword { Name: "stream" })
            {
                int from = lexer.Position;
                from += _data[from] == '\r' ? 2 : 1;
                int to = text.IndexOf("endstream", from, StringComparison.Ordinal);
                value = new PdfStream(dictionary, _data[from..to]);
                at = to;
            }

            _objects[int.Parse(parts[0], CultureInfo.InvariantCulture)] = value;
        }

        foreach (PdfStream stream in _objects.Values.OfType<PdfStream>().Where(static s => s.Dictionary.GetValueOrDefault("Type") is "/ObjStm").ToList())
        {
            byte[] data = Decode(stream);
            int count = (int)(double)stream.Dictionary["N"]!;
            int first = (int)(double)stream.Dictionary["First"]!;
            var header = new PdfLexer(data, 0);
            for (int i = 0; i < count; i++)
            {
                int number = (int)(double)header.Read()!;
                int offset = (int)(double)header.Read()!;
                _objects.TryAdd(number, new PdfLexer(data, first + offset).Read());
            }
        }
    }

    private object? Resolve(object? value)
    {
        return value is PdfReference reference ? _objects.GetValueOrDefault(reference.Number) : value;
    }

    private Dictionary<string, object?> Dictionary(object? value)
    {
        return Resolve(value) switch
        {
            Dictionary<string, object?> dictionary => dictionary,
            PdfStream stream => stream.Dictionary,
            _ => [],
        };
    }

    private static byte[] Decode(PdfStream stream)
    {
        object? filter = stream.Dictionary.GetValueOrDefault("Filter");
        if (filter is null)
        {
            return stream.Data;
        }

        if (filter is not ("/FlateDecode" or List<object?> { Count: 1 }))
        {
            throw new InvalidDataException("The reader decodes FlateDecode streams only.");
        }

        using var inflate = new ZLibStream(new MemoryStream(stream.Data), CompressionMode.Decompress);
        var output = new MemoryStream();
        inflate.CopyTo(output);
        return output.ToArray();
    }

    private void Walk(Dictionary<string, object?> node, Dictionary<string, object?>? resources, List<object?>? box, List<List<PdfGlyph>> pages)
    {
        resources = node.TryGetValue("Resources", out object? own) ? Dictionary(own) : resources;
        box = node.TryGetValue("MediaBox", out object? size) ? (List<object?>)Resolve(size)! : box;
        if (node.TryGetValue("Kids", out object? kids))
        {
            foreach (object? kid in (List<object?>)Resolve(kids)!)
            {
                Walk(Dictionary(kid), resources, box, pages);
            }

            return;
        }

        var content = new MemoryStream();
        object? contents = Resolve(node.GetValueOrDefault("Contents"));
        foreach (object? part in contents as List<object?> ?? [contents])
        {
            if (Resolve(part) is PdfStream stream)
            {
                content.Write(Decode(stream));
                content.WriteByte((byte)'\n');
            }
        }

        var glyphs = new List<PdfGlyph>();
        Run(content.ToArray(), resources ?? [], [1, 0, 0, 1, 0, 0], (double)Resolve(box![3])!, glyphs, 0);
        pages.Add(glyphs);
    }

    private static double[] Multiply(double[] a, double[] b)
    {
        return
        [
            (a[0] * b[0]) + (a[1] * b[2]),
            (a[0] * b[1]) + (a[1] * b[3]),
            (a[2] * b[0]) + (a[3] * b[2]),
            (a[2] * b[1]) + (a[3] * b[3]),
            (a[4] * b[0]) + (a[5] * b[2]) + b[4],
            (a[4] * b[1]) + (a[5] * b[3]) + b[5],
        ];
    }

    private void Run(byte[] content, Dictionary<string, object?> resources, double[] ctm, double pageHeight, List<PdfGlyph> glyphs, int depth)
    {
        Dictionary<string, object?> fonts = Dictionary(resources.GetValueOrDefault("Font"));
        var lexer = new PdfLexer(content, 0);
        var operands = new List<object?>();
        var saved = new Stack<double[]>();
        double[] matrix = [1, 0, 0, 1, 0, 0];
        double[] lineMatrix = [1, 0, 0, 1, 0, 0];
        double size = 0, spacing = 0, wordSpacing = 0, scale = 1, leading = 0, rise = 0;
        PdfFont? font = null;

        double Number(int index)
        {
            return (double)operands[index]!;
        }

        void MoveLine(double x, double y)
        {
            lineMatrix = Multiply([1, 0, 0, 1, x, y], lineMatrix);
            matrix = lineMatrix;
        }

        void Show(object? shown)
        {
            if (font is null || shown is not byte[] bytes)
            {
                return;
            }

            for (int i = 0; i + font.CodeLength <= bytes.Length; i += font.CodeLength)
            {
                int code = font.CodeLength == 2 ? (bytes[i] << 8) | bytes[i + 1] : bytes[i];
                double[] at = Multiply(Multiply([1, 0, 0, 1, 0, rise], matrix), ctm);
                double height = size * Math.Sqrt((at[2] * at[2]) + (at[3] * at[3]));
                glyphs.Add(new PdfGlyph(at[4], pageHeight - at[5], height, font.Text.GetValueOrDefault(code, "\uFFFD")));
                double advance = ((font.Widths.GetValueOrDefault(code, font.DefaultWidth) / 1000 * size) + spacing + (font.CodeLength == 1 && code == 32 ? wordSpacing : 0)) * scale;
                matrix = Multiply([1, 0, 0, 1, advance, 0], matrix);
            }
        }

        while (!lexer.AtEnd)
        {
            object? token = lexer.Read();
            if (token is not PdfKeyword keyword)
            {
                operands.Add(token);
                continue;
            }

            switch (keyword.Name)
            {
                case "q":
                    saved.Push(ctm);
                    break;
                case "Q" when saved.Count > 0:
                    ctm = saved.Pop();
                    break;
                case "cm":
                    ctm = Multiply([Number(0), Number(1), Number(2), Number(3), Number(4), Number(5)], ctm);
                    break;
                case "BT":
                    matrix = lineMatrix = [1, 0, 0, 1, 0, 0];
                    break;
                case "Tf":
                    size = Number(1);
                    font = Font(fonts.GetValueOrDefault(((string)operands[0]!)[1..]));
                    break;
                case "Tc":
                    spacing = Number(0);
                    break;
                case "Tw":
                    wordSpacing = Number(0);
                    break;
                case "Tz":
                    scale = Number(0) / 100;
                    break;
                case "TL":
                    leading = Number(0);
                    break;
                case "Ts":
                    rise = Number(0);
                    break;
                case "Tm":
                    matrix = lineMatrix = [Number(0), Number(1), Number(2), Number(3), Number(4), Number(5)];
                    break;
                case "Td":
                    MoveLine(Number(0), Number(1));
                    break;
                case "TD":
                    leading = -Number(1);
                    MoveLine(Number(0), Number(1));
                    break;
                case "T*":
                    MoveLine(0, -leading);
                    break;
                case "Tj":
                    Show(operands[0]);
                    break;
                case "'":
                    MoveLine(0, -leading);
                    Show(operands[0]);
                    break;
                case "\"":
                    wordSpacing = Number(0);
                    spacing = Number(1);
                    MoveLine(0, -leading);
                    Show(operands[2]);
                    break;
                case "TJ":
                    foreach (object? part in (List<object?>)operands[0]!)
                    {
                        if (part is double adjust)
                        {
                            matrix = Multiply([1, 0, 0, 1, -adjust / 1000 * size * scale, 0], matrix);
                        }
                        else
                        {
                            Show(part);
                        }
                    }

                    break;
                case "Do" when depth < 8 && Resolve(Dictionary(resources.GetValueOrDefault("XObject")).GetValueOrDefault(((string)operands[0]!)[1..])) is PdfStream form
                    && form.Dictionary.GetValueOrDefault("Subtype") is "/Form":
                    double[] formMatrix = Resolve(form.Dictionary.GetValueOrDefault("Matrix")) is List<object?> m ? [.. m.Select(static v => (double)v!)] : [1, 0, 0, 1, 0, 0];
                    Run(Decode(form), Dictionary(form.Dictionary.GetValueOrDefault("Resources")), Multiply(formMatrix, ctm), pageHeight, glyphs, depth + 1);
                    break;
                default:
                    break;
            }

            operands.Clear();
        }
    }

    private PdfFont Font(object? reference)
    {
        Dictionary<string, object?> font = Dictionary(reference);
        var result = new PdfFont { CodeLength = font.GetValueOrDefault("Subtype") is "/Type0" ? 2 : 1 };
        if (result.CodeLength == 2)
        {
            Dictionary<string, object?> descendant = Dictionary(((List<object?>)Resolve(font["DescendantFonts"])!)[0]);
            result.DefaultWidth = Resolve(descendant.GetValueOrDefault("DW")) as double? ?? 1000;
            List<object?> widths = Resolve(descendant.GetValueOrDefault("W")) as List<object?> ?? [];
            for (int i = 0; i + 1 < widths.Count;)
            {
                int first = (int)(double)widths[i]!;
                if (Resolve(widths[i + 1]) is List<object?> list)
                {
                    for (int k = 0; k < list.Count; k++)
                    {
                        result.Widths[first + k] = (double)list[k]!;
                    }

                    i += 2;
                }
                else
                {
                    for (int code = first; code <= (int)(double)widths[i + 1]!; code++)
                    {
                        result.Widths[code] = (double)widths[i + 2]!;
                    }

                    i += 3;
                }
            }
        }
        else if (Resolve(font.GetValueOrDefault("Widths")) is List<object?> simple)
        {
            int first = (int)(double)Resolve(font["FirstChar"])!;
            for (int k = 0; k < simple.Count; k++)
            {
                result.Widths[first + k] = (double)Resolve(simple[k])!;
                result.Text[first + k] = ((char)(first + k)).ToString();
            }
        }

        if (Resolve(font.GetValueOrDefault("ToUnicode")) is PdfStream map)
        {
            ReadUnicodeMap(Decode(map), result.Text);
        }

        return result;
    }

    private static void ReadUnicodeMap(byte[] data, Dictionary<int, string> text)
    {
        static int Code(object? value)
        {
            return ((byte[])value!).Aggregate(0, static (code, b) => (code << 8) | b);
        }

        static string Unicode(object? value)
        {
            return Encoding.BigEndianUnicode.GetString((byte[])value!);
        }

        var lexer = new PdfLexer(data, 0);
        var operands = new List<object?>();
        while (!lexer.AtEnd)
        {
            object? token = lexer.Read();
            if (token is not PdfKeyword keyword)
            {
                operands.Add(token);
                continue;
            }

            if (keyword.Name == "endbfchar")
            {
                for (int i = 0; i + 1 < operands.Count; i += 2)
                {
                    text[Code(operands[i])] = Unicode(operands[i + 1]);
                }
            }
            else if (keyword.Name == "endbfrange")
            {
                for (int i = 0; i + 2 < operands.Count; i += 3)
                {
                    int from = Code(operands[i]);
                    for (int code = from; code <= Code(operands[i + 1]); code++)
                    {
                        if (operands[i + 2] is List<object?> list)
                        {
                            text[code] = Unicode(list[code - from]);
                        }
                        else
                        {
                            string first = Unicode(operands[i + 2]);
                            text[code] = first[..^1] + (char)(first[^1] + code - from);
                        }
                    }
                }
            }

            operands.Clear();
        }
    }

    private sealed class PdfFont
    {
        public int CodeLength { get; init; }

        public double DefaultWidth { get; set; }

        public Dictionary<int, double> Widths { get; } = [];

        public Dictionary<int, string> Text { get; } = [];
    }
}

internal sealed record PdfReference(int Number);

internal sealed record PdfKeyword(string Name);

internal sealed record PdfStream(Dictionary<string, object?> Dictionary, byte[] Data);

/// <summary>The objects of PDF syntax: numbers as double, names as "/Name", strings as bytes, arrays, dictionaries and keywords.</summary>
internal sealed class PdfLexer(byte[] data, int position)
{
    public int Position { get; private set; } = position;

    public bool AtEnd
    {
        get
        {
            Skip();
            return Position >= data.Length;
        }
    }

    public object? Read()
    {
        if (AtEnd)
        {
            return new PdfKeyword(string.Empty);
        }

        byte c = data[Position];
        if (c == '/')
        {
            Position++;
            return "/" + Word();
        }

        if (c == '(')
        {
            return Literal();
        }

        if (c == '<' && Position + 1 < data.Length && data[Position + 1] == '<')
        {
            Position += 2;
            var dictionary = new Dictionary<string, object?>(StringComparer.Ordinal);
            while (Read() is string name && name.StartsWith('/'))
            {
                dictionary[name[1..]] = Read();
            }

            return dictionary;
        }

        if (c == '<')
        {
            int end = Array.IndexOf(data, (byte)'>', Position);
            string hex = new([.. Encoding.ASCII.GetString(data, Position + 1, end - Position - 1).Where(char.IsAsciiHexDigit)]);
            Position = end + 1;
            return Convert.FromHexString(hex.Length % 2 == 0 ? hex : hex + "0");
        }

        if (c == '[')
        {
            Position++;
            var list = new List<object?>();
            while (!AtEnd && data[Position] != ']')
            {
                list.Add(Read());
            }

            Position++;
            return list;
        }

        if (c is (byte)'>' or (byte)']' or (byte)'{' or (byte)'}' or (byte)')')
        {
            Position += c == '>' && Position + 1 < data.Length && data[Position + 1] == '>' ? 2 : 1;
            return new PdfKeyword(">>");
        }

        string word = Word();
        if (!double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            return word switch { "true" => true, "false" => false, "null" => null, _ => new PdfKeyword(word) };
        }

        // "12 0 R" is a reference.
        int after = Position;
        Skip();
        string generation = Word();
        Skip();
        if (generation.Length > 0 && generation.All(char.IsAsciiDigit) && Word() == "R")
        {
            return new PdfReference((int)number);
        }

        Position = after;
        return number;
    }

    private void Skip()
    {
        while (Position < data.Length)
        {
            if (data[Position] == '%')
            {
                while (Position < data.Length && data[Position] is not ((byte)'\r' or (byte)'\n'))
                {
                    Position++;
                }
            }
            else if (data[Position] is 0 or 9 or 10 or 12 or 13 or 32)
            {
                Position++;
            }
            else
            {
                return;
            }
        }
    }

    private string Word()
    {
        int start = Position;
        while (Position < data.Length && data[Position] is not (0 or 9 or 10 or 12 or 13 or 32 or (byte)'/' or (byte)'[' or (byte)']' or (byte)'<' or (byte)'>' or (byte)'(' or (byte)')' or (byte)'{' or (byte)'}' or (byte)'%'))
        {
            Position++;
        }

        return Encoding.ASCII.GetString(data, start, Position - start);
    }

    private byte[] Literal()
    {
        var bytes = new List<byte>();
        int depth = 0;
        while (Position < data.Length)
        {
            byte c = data[Position++];
            if (c == '(' && depth++ == 0)
            {
                continue;
            }

            if (c == ')' && --depth == 0)
            {
                break;
            }

            if (c == '\\')
            {
                c = data[Position++];
                if (c is >= (byte)'0' and <= (byte)'7')
                {
                    int value = c - '0';
                    for (int i = 0; i < 2 && data[Position] is >= (byte)'0' and <= (byte)'7'; i++)
                    {
                        value = (value * 8) + data[Position++] - '0';
                    }

                    c = (byte)value;
                }
                else if (c is (byte)'\r' or (byte)'\n')
                {
                    continue;
                }
                else
                {
                    c = c switch { (byte)'n' => 10, (byte)'r' => 13, (byte)'t' => 9, (byte)'b' => 8, (byte)'f' => 12, _ => c };
                }
            }

            bytes.Add(c);
        }

        return [.. bytes];
    }
}

/// <summary>A PDF with glyphs at known positions, read back.</summary>
internal static class SelfTest
{
    public static int Run()
    {
        // A page 200 high. "AB" at (10, 150) with a font of 20: A advances 500/1000 and B 700/1000; "C" one line of 30 below, after a
        // kern of -100 in a TJ, inside a translation of (5, 0).
        const string Content = "BT /F1 20 Tf 30 TL 1 0 0 1 10 150 Tm (AB) Tj ET q 1 0 0 1 5 0 cm BT /F1 20 Tf 10 120 Td [-100 (C)] TJ ET Q";
        const string Map = "1 beginbfrange <41> <43> <0041> endbfrange";
        var pdf = new MemoryStream();
        void Write(string text)
        {
            pdf.Write(Encoding.Latin1.GetBytes(text));
        }
        void Stream(int number, string body)
        {
            var packed = new MemoryStream();
            using (var deflate = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            {
                deflate.Write(Encoding.Latin1.GetBytes(body));
            }

            Write(FormattableString.Invariant($"{number} 0 obj\n<< /Length {packed.Length} /Filter /FlateDecode >>\nstream\n"));
            pdf.Write(packed.ToArray());
            Write("\nendstream\nendobj\n");
        }

        Write("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Write("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 300 200] >>\nendobj\n");
        Write("3 0 obj\n<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");
        Write("4 0 obj\n<< /Type /Font /Subtype /TrueType /FirstChar 65 /Widths [500 700 600] /ToUnicode 6 0 R >>\nendobj\n");
        Stream(5, Content);
        Stream(6, Map);

        List<List<PdfGlyph>> pages = PdfText.Read(pdf.ToArray());
        (string Text, double X, double Y)[] expected = [("A", 10, 50), ("B", 20, 50), ("C", 17, 80)];
        bool ok = pages.Count == 1 && pages[0].Count == expected.Length
            && pages[0].Zip(expected).All(static p => p.First.Text == p.Second.Text && Math.Abs(p.First.X - p.Second.X) < 1e-9 && Math.Abs(p.First.Y - p.Second.Y) < 1e-9)
            && PdfText.Lines(pages[0], 20) is [("AB", 50), ("C", 80)];
        Console.WriteLine(ok ? "self-test passed" : "self-test FAILED: " + string.Join("; ", pages.SelectMany(static p => p)));
        return ok ? 0 : 1;
    }
}
