// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the outline fallback of restricted fonts (T27.09.06, spec 27 FR-PDF-195, FR-PDF-197): the glyph paths land where the glyphs are
/// (worked out by hand from the outlines of <see cref="SyntheticTrueTypeFont"/>), they cover the same area as the glyphs of the face sample for
/// sample, and the text extracts through ActualText.
/// </summary>
/// <remarks>
/// There is no PDF parser yet, so the content stream is read back by the small tokenizer of this class: it rebuilds the paths from the path
/// operators, and it extracts text the way a viewer does for content without text operators, from the ActualText of the marked-content
/// sequences (ISO 32000-2 section 14.9.4).
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OutlineTextWriterTests
{
    private const float EmSize = 10f;
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };

    // A restricted face (fsType 0x0002): glyph 1 is the triangle (0,0) (250,700) (500,0), glyph 2 the square (50,0)-(450,700), at 1000 units per em.
    private static readonly FontFace s_restricted = FontFace.Load(SyntheticTrueTypeFont.Build(fsType: 0x0002)).Single();

    private sealed class RecordingRasterizer : IRestrictedRunRasterizer
    {
        public List<(GlyphRun Run, FontEmbeddingDecision Decision)> Calls { get; } = [];

        public void Write(PdfContentWriter content, PdfResourceScope resources, GlyphRun run, in GlyphRunPaints paints, FontEmbeddingDecision decision, SyntheticStyle style)
        {
            Calls.Add((run, decision));
        }
    }

    // A run of glyphs 1 and 2 with 6 pt advances whose baseline starts at (100, 200), y down.
    private static GlyphRun Run(string text = "AB", GlyphCluster[]? clusters = null, int bidiLevel = 0)
    {
        return GlyphRun.Create(
            s_restricted,
            EmSize,
            [1u, 2u],
            GlyphPositions.FromAdvances([6f, 6f]),
            new PointF(100f, 200f),
            GlyphOrientation.Horizontal,
            bidiLevel,
            "en",
            text,
            clusters ?? [new GlyphCluster(0, 1), new GlyphCluster(1, 1)]);
    }

    private static string Render(Action<PdfContentWriter> write)
    {
        using PooledBufferWriter output = new(initialCapacity: 1);
        var writer = new PdfContentWriter(output, s_lines);
        write(writer);
        writer.Finish();
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    // Visual ------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void Outline_PutsEveryGlyphWhereTheRunHasIt()
    {
        string content = Render(writer => OutlineTextWriter.Write(writer, Run(), new GlyphRunPaints(s_red)));

        // Glyph 1 at pen 100: x = 100 + 10 * x / 1000 and y = 200 - 10 * y / 1000. Glyph 2 at pen 106.
        HashSet<(double, double)> expected =
        [
            (100, 200), (102.5, 193), (105, 200),
            (106.5, 200), (106.5, 193), (110.5, 193), (110.5, 200),
        ];
        var path = ContentPath.Parse(content);
        CollectionAssert.AreEquivalent(expected.ToArray(), path.Vertices.Distinct().ToArray());
        Assert.AreEqual(1, path.Fills.Count(static f => f == "f"), "The run is one path filled once with the non-zero rule.");
        StringAssert.Contains(content, "1 0 0 rg", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void Outline_CoversTheSamePixelsAsTheGlyphs()
    {
        // The managed rasterizer cannot render islands yet (S25.06), so both sides are sampled with the non-zero rule on a 0.05 pt grid
        // (1,440 dpi), at the centers of the cells so that no sample lies on an edge of these glyphs.
        GlyphRun run = Run();
        string content = Render(writer => OutlineTextWriter.Write(writer, run, new GlyphRunPaints(s_red)));
        var written = ContentPath.Parse(content).ToPath();

        // The glyphs as the font draws them: the outline of each glyph scaled by 10 / 1000 em, flipped to y down, at pens 100 and 106.
        Path[] glyphs =
        [
            PathTransform.Transform(((IFontFaceRef)s_restricted).GetOutline((ushort)1u), new Matrix3x2(EmSize, 0f, 0f, -EmSize, 100f, 200f)),
            PathTransform.Transform(((IFontFaceRef)s_restricted).GetOutline((ushort)2u), new Matrix3x2(EmSize, 0f, 0f, -EmSize, 106f, 200f)),
        ];

        int inside = 0;
        int mismatches = 0;
        for (int row = 0; row < 300; row++)
        {
            for (int column = 0; column < 400; column++)
            {
                Vector2 sample = new(95f + (0.05f * column) + 0.025f, 189f + (0.05f * row) + 0.025f);
                bool expected = glyphs.Any(glyph => HitTester.ContainsPoint(glyph, sample, FillRule.NonZero, 1e-5f));
                bool actual = HitTester.ContainsPoint(written, sample, FillRule.NonZero, 1e-5f);
                inside += expected ? 1 : 0;
                mismatches += expected == actual ? 0 : 1;
            }
        }

        // Triangle 5 x 7 pt and square 4 x 7 pt: (17.5 + 28) / 0.0025 = 18,200 samples, give or take the edges.
        Assert.IsTrue(Math.Abs(inside - 18_200) < 400, "The glyphs cover " + inside.ToString(CultureInfo.InvariantCulture) + " samples.");
        Assert.AreEqual(0, mismatches);
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void Outline_FillAndStroke_AreOneOperation_AndAStrokeAloneIsStroked()
    {
        StrokeStyle stroke = new(0.5f);

        string both = Render(writer => OutlineTextWriter.Write(writer, Run(), new GlyphRunPaints(s_red, stroke, s_blue)));
        string strokeOnly = Render(writer => OutlineTextWriter.Write(writer, Run(), new GlyphRunPaints(null, stroke, s_blue)));

        Assert.AreEqual(1, ContentPath.Parse(both).Fills.Count(static f => f == "B"));
        StringAssert.Contains(both, "0 0 1 RG", StringComparison.Ordinal);
        StringAssert.Contains(both, "0.5 w", StringComparison.Ordinal);
        Assert.AreEqual(1, ContentPath.Parse(strokeOnly).Fills.Count(static f => f == "S"));
        Assert.IsFalse(strokeOnly.Contains(" rg", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void Outline_SyntheticOblique_SkewsTheGlyphs()
    {
        // tan(45°) = 1: an outline point (x, y) goes to (x + y, y) about the baseline, so the apex of glyph 1 moves 7 pt to the right.
        string content = Render(writer => OutlineTextWriter.Write(writer, Run(), new GlyphRunPaints(s_red), new SyntheticStyle(0f, MathF.PI / 4f)));

        var path = ContentPath.Parse(content);
        Assert.IsTrue(path.Vertices.Any(static v => Math.Abs(v.X - 109.5) < 0.001 && Math.Abs(v.Y - 193) < 0.001));
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void Outline_TransparentPaintsAndEmptyRuns_DrawNoPath()
    {
        string transparent = Render(writer => OutlineTextWriter.Write(writer, Run(), new GlyphRunPaints(new ColorF(1f, 0f, 0f, 0f))));
        var empty = GlyphRun.Create(s_restricted, EmSize, [], GlyphPositions.FromAdvances([]), new PointF(0f, 0f), GlyphOrientation.Horizontal, 0, null, string.Empty, []);
        string nothing = Render(writer => OutlineTextWriter.Write(writer, empty, new GlyphRunPaints(s_red)));

        Assert.AreEqual(0, ContentPath.Parse(transparent).Fills.Count);
        Assert.AreEqual("AB", ExtractText(transparent));
        Assert.AreEqual(string.Empty, nothing);
    }

    // Text extraction ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-195")]
    [Requirement("FR-PDF-197")]
    public void Outline_TextExtractsThroughActualText()
    {
        string content = Render(writer => OutlineTextWriter.Write(writer, Run(), new GlyphRunPaints(s_red)));

        Assert.AreEqual("AB", ExtractText(content));

        // The paths are inside the sequence, which is balanced.
        string[] lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual("/Span <</ActualText(AB)>> BDC", lines[0]);
        Assert.AreEqual("EMC", lines[^1]);
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    [DataRow("Grüße", DisplayName = "Latin-1 letters")]
    [DataRow("(a) \\ b", DisplayName = "delimiters")]
    [DataRow("日本語 😀", DisplayName = "CJK and a supplementary-plane emoji")]
    public void Outline_AnyText_ExtractsExactly(string text)
    {
        // Two clusters that split the text: the first glyph stands for the first character, the second for the rest.
        int first = char.IsSurrogate(text[0]) ? 2 : 1;
        GlyphRun run = Run(text, [new GlyphCluster(0, first), new GlyphCluster(first, text.Length - first)]);

        string content = Render(writer => OutlineTextWriter.Write(writer, run, new GlyphRunPaints(s_red)));

        Assert.AreEqual(text, ExtractText(content));
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void Outline_RightToLeftRun_ExtractsInLogicalOrder()
    {
        // Visual order: glyph 1 shows the second character, glyph 2 the first.
        GlyphRun run = Run("שב", [new GlyphCluster(1, 1), new GlyphCluster(0, 1)], bidiLevel: 1);

        string content = Render(writer => OutlineTextWriter.Write(writer, run, new GlyphRunPaints(s_red)));

        Assert.AreEqual("שב", ExtractText(content));
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void GetActualText_IsTheRangeThatTheClustersCover()
    {
        Assert.AreEqual("bc", OutlineTextWriter.GetActualText(Run("abcd", [new GlyphCluster(1, 1), new GlyphCluster(2, 1)])));
        Assert.AreEqual(string.Empty, OutlineTextWriter.GetActualText(Run("ab", [new GlyphCluster(0, 0), new GlyphCluster(1, 0)])));
    }

    [TestMethod]
    [Requirement("FR-PDF-197")]
    public void Outline_RunWithoutText_DrawsThePathsWithoutASequence()
    {
        string content = Render(writer => OutlineTextWriter.Write(writer, Run(string.Empty, [new GlyphCluster(0, 0), new GlyphCluster(0, 0)]), new GlyphRunPaints(s_red)));

        Assert.IsFalse(content.Contains("BDC", StringComparison.Ordinal));
        Assert.AreEqual(1, ContentPath.Parse(content).Fills.Count);
    }

    // Dispatch ----------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-195")]
    public void WriteRestricted_FollowsTheDecision()
    {
        EmbeddingPermissionPolicy outline = new();
        FontFace fallback = FontFace.Load(SyntheticTrueTypeFont.Build(postScriptName: "Fallback", family: "Fallback")).Single();
        EmbeddingPermissionPolicy raster = new(new EmbeddingPermissionSettings { Restricted = RestrictedFontHandling.Raster, FallbackFaces = [fallback] });
        GlyphRun run = Run();
        PdfResourceScope resources = new();
        RecordingRasterizer rasterizer = new();

        string outlined = Render(writer => OutlineTextWriter.WriteRestricted(writer, resources, run, new GlyphRunPaints(s_red), outline.Decide(run), rasterizer));
        string rasterized = Render(writer => OutlineTextWriter.WriteRestricted(writer, resources, run, new GlyphRunPaints(s_red), raster.Decide(run), rasterizer));

        Assert.AreEqual("AB", ExtractText(outlined));
        Assert.AreEqual(string.Empty, rasterized);
        Assert.AreEqual(1, rasterizer.Calls.Count);
        Assert.AreSame(fallback, rasterizer.Calls[0].Decision.InvisibleTextFace);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => Render(writer => OutlineTextWriter.WriteRestricted(writer, resources, run, new GlyphRunPaints(s_red), raster.Decide(run), null)));

        FontFace embeddable = FontFace.Load(SyntheticTrueTypeFont.Build(postScriptName: "Free", family: "Free")).Single();
        _ = Assert.ThrowsExactly<ArgumentException>(() => Render(writer => OutlineTextWriter.WriteRestricted(writer, resources, run, new GlyphRunPaints(s_red), outline.Decide(embeddable), rasterizer)));
    }

    // Helpers -----------------------------------------------------------------------------------------------------------------------------------

    // The text of a content stream without text operators: the ActualText of every marked-content sequence, in stream order.
    private static string ExtractText(string content)
    {
        StringBuilder text = new();
        List<Token> tokens = Tokenize(content);
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i] is { Kind: TokenKind.Name, Text: "ActualText" } && i + 1 < tokens.Count && tokens[i + 1].Kind == TokenKind.String)
            {
                _ = text.Append(DecodeTextString(tokens[i + 1].Bytes!));
            }
        }

        return text.ToString();
    }

    // ISO 32000-2 section 7.9.2.2: UTF-16BE after the byte-order mark FE FF, PDFDocEncoding (ASCII here) otherwise.
    private static string DecodeTextString(byte[] bytes)
    {
        return bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF
            ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2)
            : Encoding.ASCII.GetString(bytes);
    }

    private enum TokenKind
    {
        Number,
        Name,
        String,
        Operator,
        Delimiter,
    }

    private sealed record Token(TokenKind Kind, string Text, byte[]? Bytes = null);

    // The tokens of ISO 32000-2 section 7.2 that a content stream of this writer uses.
    private static List<Token> Tokenize(string content)
    {
        byte[] data = Encoding.Latin1.GetBytes(content);
        List<Token> tokens = [];
        int i = 0;
        while (i < data.Length)
        {
            byte b = data[i];
            if (b is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t')
            {
                i++;
            }
            else if (b == '/')
            {
                int start = ++i;
                while (i < data.Length && !IsDelimiterOrSpace(data[i]))
                {
                    i++;
                }

                tokens.Add(new Token(TokenKind.Name, Encoding.ASCII.GetString(data, start, i - start)));
            }
            else if (b == '(')
            {
                tokens.Add(new Token(TokenKind.String, string.Empty, ReadLiteral(data, ref i)));
            }
            else if (b == '<' && i + 1 < data.Length && data[i + 1] == '<')
            {
                tokens.Add(new Token(TokenKind.Delimiter, "<<"));
                i += 2;
            }
            else if (b == '>' && i + 1 < data.Length && data[i + 1] == '>')
            {
                tokens.Add(new Token(TokenKind.Delimiter, ">>"));
                i += 2;
            }
            else if (b == '<')
            {
                int end = Array.IndexOf(data, (byte)'>', i);
                tokens.Add(new Token(TokenKind.String, string.Empty, Convert.FromHexString(Encoding.ASCII.GetString(data, i + 1, end - i - 1))));
                i = end + 1;
            }
            else if (b is (byte)'[' or (byte)']')
            {
                tokens.Add(new Token(TokenKind.Delimiter, ((char)b).ToString()));
                i++;
            }
            else
            {
                int start = i;
                while (i < data.Length && !IsDelimiterOrSpace(data[i]))
                {
                    i++;
                }

                string word = Encoding.ASCII.GetString(data, start, i - start);
                bool number = double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
                tokens.Add(new Token(number ? TokenKind.Number : TokenKind.Operator, word));
            }
        }

        return tokens;
    }

    private static bool IsDelimiterOrSpace(byte b)
    {
        return b is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t' or (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'/' or (byte)'%';
    }

    // A literal string with its escapes (section 7.3.4.2) and balanced parentheses; i is on the opening parenthesis and ends after the closing one.
    private static byte[] ReadLiteral(byte[] data, ref int i)
    {
        List<byte> value = [];
        int depth = 1;
        i++;
        while (depth > 0)
        {
            byte b = data[i++];
            if (b == '\\')
            {
                byte e = data[i++];
                switch (e)
                {
                    case (byte)'n': value.Add((byte)'\n'); break;
                    case (byte)'r': value.Add((byte)'\r'); break;
                    case (byte)'t': value.Add((byte)'\t'); break;
                    case (byte)'b': value.Add(8); break;
                    case (byte)'f': value.Add(12); break;
                    case >= (byte)'0' and <= (byte)'7':
                        int octal = e - '0';
                        for (int k = 0; k < 2 && data[i] is >= (byte)'0' and <= (byte)'7'; k++)
                        {
                            octal = (octal * 8) + (data[i++] - '0');
                        }

                        value.Add((byte)octal);
                        break;
                    default: value.Add(e); break;
                }
            }
            else if (b == '(')
            {
                depth++;
                value.Add(b);
            }
            else if (b == ')')
            {
                if (--depth > 0)
                {
                    value.Add(b);
                }
            }
            else
            {
                value.Add(b);
            }
        }

        return [.. value];
    }

    // The paths of a content stream, rebuilt from m, l, c, re and h, and the painting operators in order.
    private sealed class ContentPath
    {
        private readonly PathBuilder _builder = new();

        public List<(double X, double Y)> Vertices { get; } = [];

        public List<string> Fills { get; } = [];

        public static ContentPath Parse(string content)
        {
            ContentPath path = new();
            List<double> operands = [];
            foreach (Token token in Tokenize(content))
            {
                if (token.Kind == TokenKind.Number)
                {
                    operands.Add(double.Parse(token.Text, CultureInfo.InvariantCulture));
                    continue;
                }

                if (token.Kind == TokenKind.Operator)
                {
                    path.Apply(token.Text, operands);
                }

                operands.Clear();
            }

            return path;
        }

        public Path ToPath()
        {
            return _builder.ToPath();
        }

        private static Vector2 Point(double x, double y)
        {
            return new Vector2((float)x, (float)y);
        }

        private void Vertex(double x, double y)
        {
            Vertices.Add((Math.Round(x, 4), Math.Round(y, 4)));
        }

        private void Apply(string op, List<double> o)
        {
            switch (op)
            {
                case "m":
                    _ = _builder.MoveTo(Point(o[0], o[1]));
                    Vertex(o[0], o[1]);
                    break;
                case "l":
                    _ = _builder.LineTo(Point(o[0], o[1]));
                    Vertex(o[0], o[1]);
                    break;
                case "c":
                    _ = _builder.CubicTo(Point(o[0], o[1]), Point(o[2], o[3]), Point(o[4], o[5]));
                    Vertex(o[4], o[5]);
                    break;
                case "re":
                    _ = _builder.MoveTo(Point(o[0], o[1])).LineTo(Point(o[0] + o[2], o[1])).LineTo(Point(o[0] + o[2], o[1] + o[3])).LineTo(Point(o[0], o[1] + o[3])).Close();
                    Vertex(o[0], o[1]);
                    Vertex(o[0] + o[2], o[1]);
                    Vertex(o[0] + o[2], o[1] + o[3]);
                    Vertex(o[0], o[1] + o[3]);
                    break;
                case "h":
                    _ = _builder.Close();
                    break;
                case "f" or "f*" or "B" or "B*" or "S":
                    Fills.Add(op);
                    break;
                default:
                    break;
            }
        }
    }
}
