// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Debug;

// DisplayListTextWriter (T03.09.02, FR-DLS-090, FR-DLS-091, NFR-DLS-004): the example of docs/formats/psdl-text.md written byte for byte,
// a snapshot of a list that uses every command, paint, effect and image field the writer implements, independence from resource IDs and
// from the order of the builder calls, the escaping of strings, the three destinations and the budget of the typical slide.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-090")]
[Requirement("FR-DLS-091")]
[Requirement("NFR-DLS-004")]
public sealed class TextWriterTests
{
    // ------------------------------------------------------------------ the example of the grammar document

    [TestMethod]
    public void Example_OfTheGrammarDocument_IsWrittenByteForByte()
    {
        string expected = WithoutTagAndLink(ReadDocumentExample());

        string actual = DisplayListTextWriter.ToText(BuildExample(reverseResources: false));

        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Example_BuiltWithTheResourcesAddedInAnotherOrder_GivesTheSameText()
    {
        string expected = DisplayListTextWriter.ToText(BuildExample(reverseResources: false));

        DisplayList reversed = BuildExample(reverseResources: true);

        Assert.AreEqual(expected, DisplayListTextWriter.ToText(reversed));
        Assert.IsGreaterThan(0, reversed.Resources.PathCount);
    }

    [TestMethod]
    public void Example_Document_StillHasTheLinesThatTheTestRemoves()
    {
        string example = ReadDocumentExample();

        StringAssert.Contains(example, "tag1 = Tag H1");
        StringAssert.Contains(example, "BeginTag tag1");
        StringAssert.Contains(example, "Link path6 link1");
        StringAssert.Contains(example, "face1 = Face \"PowerSharp Box Glyph\"");
    }

    [TestMethod]
    public void FaceDigest_OfTheDocumentExample_IsTheDigestOfTheBoxGlyphFace()
    {
        string digest = Convert.ToHexStringLower(BoxGlyphFontFace.Default.Identity.ContentHash);

        StringAssert.Contains(ReadDocumentExample(), "hash sha256:" + digest);
    }

    // ------------------------------------------------------------------ every command

    [TestMethod]
    public void EveryCommand_MatchesTheCommittedSnapshot()
    {
        Snapshot.Match(DisplayListTextWriter.ToText(BuildEveryCommand()));
    }

    [TestMethod]
    public void EveryCommand_CoversEveryOpcodeThatCanBeBuiltToday()
    {
        string text = DisplayListTextWriter.ToText(BuildEveryCommand());

        string[] keywords =
        [
            "PushTransform", "PopTransform", "PushClip ", "PushClipGlyphs", "PopClip", "PushLayer", "PopLayer", "FillPath", "StrokePath",
            "DrawImage", "DrawGlyphRun", "DrawList", "BeginArtifact Background", "BeginArtifact Pagination", "BeginArtifact Layout",
            "EndArtifact", "BeginElement", "EndElement",
        ];
        foreach (string keyword in keywords)
        {
            StringAssert.Contains(text, keyword);
        }

        string[] paints = ["= Solid", "= LinearGradient", "= RadialGradient", "= SweepGradient center (50 50) startAngle 0 endAngle 6.2832", "= RectGradient", "= ShapeGradient", "= Pattern", "= Image"];
        foreach (string paint in paints)
        {
            StringAssert.Contains(text, paint);
        }

        string[] effects =
        [
            "OuterShadow", "InnerShadow", "Glow", "SoftEdge", "Reflection", "Blur radius", "FillOverlay", "AlphaBiLevel", "AlphaCeiling",
            "AlphaFloor", "AlphaInverse", "AlphaModulate (", "AlphaModulateFixed", "AlphaReplace", "BiLevel", "BlurImage", "ColorChange",
            "ColorReplace", "Duotone", "FillOverlayImage", "Grayscale", "Hsl", "Luminance", "Tint",
        ];
        foreach (string effect in effects)
        {
            StringAssert.Contains(text, effect);
        }
    }

    [TestMethod]
    public void EveryCommand_UsesEveryBlendModeAndEveryEnumerationNameOfTheGrammar()
    {
        string text = DisplayListTextWriter.ToText(BuildEveryCommand());

        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
        {
            if (mode != BlendMode.Normal)
            {
                StringAssert.Contains(text, " blend " + mode);
            }
        }

        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            if (op != CompositeOperator.SourceOver)
            {
                StringAssert.Contains(text, " composite " + op + "\n");
            }
        }

        Assert.IsFalse(text.Contains("composite SourceOver", StringComparison.Ordinal));
        StringAssert.Contains(text, "PushLayer opacity 1 blend Multiply composite Xor isolated\n");
        StringAssert.Contains(text, "mask Alpha sub");
        StringAssert.Contains(text, "mask Luminosity sub");
        StringAssert.Contains(text, "Rotated90");
        StringAssert.Contains(text, "orientation Vertical");
        StringAssert.Contains(text, "aliased");
    }

    [TestMethod]
    public void EveryCommand_TextIsInCanonicalShape()
    {
        string text = DisplayListTextWriter.ToText(BuildEveryCommand());

        Assert.IsTrue(text.StartsWith("psdl-text 1\n", StringComparison.Ordinal));
        Assert.IsTrue(text.EndsWith('\n'));
        Assert.IsFalse(text.EndsWith("\n\n", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains('\r', StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("//", StringComparison.Ordinal));
        foreach (string line in text.Split('\n', StringSplitOptions.None)[..^1])
        {
            Assert.IsTrue(line.Length > 0, "No blank lines.");
            Assert.IsFalse(line.EndsWith(' '), "No trailing space: " + line);
            Assert.AreEqual(0, (line.Length - line.TrimStart(' ').Length) % 2, "Indentation is a multiple of two spaces: " + line);
        }

        // Hash codes, addresses and paths never appear.
        Assert.IsFalse(text.Contains("0x", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains(":\\", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("PowerSharp.Graphics.", StringComparison.Ordinal));
    }

    [TestMethod]
    public void EveryCommand_AllNumbersAreInPlainDecimalForm()
    {
        string text = string.Join('\n', DisplayListTextWriter.ToText(BuildEveryCommand()).Split('\n').Where(line => !line.Contains("hex:", StringComparison.Ordinal) && !line.Contains("sha256:", StringComparison.Ordinal)));

        StringAssert.DoesNotMatch(text, new System.Text.RegularExpressions.Regex(@"\d[eE][+-]?\d"));
        StringAssert.DoesNotMatch(text, new System.Text.RegularExpressions.Regex(@"(^|[ (\[])-0([ )\]]|$)", System.Text.RegularExpressions.RegexOptions.Multiline));
    }

    // ------------------------------------------------------------------ independence from IDs and call order

    [TestMethod]
    public void TwoEqualListsBuiltInDifferentOrders_GiveIdenticalText()
    {
        DisplayList first = BuildTwoShapes(pathsFirst: true, decoys: false);
        DisplayList second = BuildTwoShapes(pathsFirst: false, decoys: true);

        Assert.AreEqual(DisplayListTextWriter.ToText(first), DisplayListTextWriter.ToText(second));
        Assert.AreNotEqual(first.Resources.PathCount, second.Resources.PathCount, "The second list holds a path that no command reaches.");
    }

    [TestMethod]
    public void ResourcesThatNoCommandReaches_AreNotWritten()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.AddPath(Rect(0f, 0f, 1f, 1f));
        builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)));
        builder.AddStroke(new StrokeStyle(3f));
        PathId used = builder.AddPath(Rect(5f, 5f, 10f, 10f));
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0f, 1f, 0f, 1f)));
        builder.FillPath(used, paint);

        string text = DisplayListTextWriter.ToText(builder.Build());

        Assert.AreEqual(
            "psdl-text 1\npage Slide 0 \"\"\nsize 100 100\nbackground none\npath1 = M 5 5 L 15 5 L 15 15 L 5 15 Z\npaint1 = Solid rgba(0 1 0 1)\nFillPath path1 paint1 NonZero\n",
            text);
    }

    [TestMethod]
    public void NumbersThatRoundToTheSameStep_GiveTheSameText()
    {
        string a = DisplayListTextWriter.ToText(OneFill(10.00001f, -0f, 0.1f));
        string b = DisplayListTextWriter.ToText(OneFill(10f, 0f, 0.100001f));

        Assert.AreEqual(a, b);
    }

    [TestMethod]
    public void DefaultsThatOnlyDifferBelowTheResolution_AreOmittedLikeTheDefaults()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 0f, 1f)));
        StrokeId stroke = builder.AddStroke(new StrokeStyle(2f, miterLimit: 10.00001f, dashOffset: 0.00001f));
        builder.StrokePath(path, stroke, paint);

        string text = DisplayListTextWriter.ToText(builder.Build());

        StringAssert.Contains(text, "stroke1 = width 2\n");
    }

    [TestMethod]
    public void StructurallyDifferentLists_GiveDifferentText()
    {
        string baseline = DisplayListTextWriter.ToText(OneFill(10f, 0f, 0.5f));

        Assert.AreNotEqual(baseline, DisplayListTextWriter.ToText(OneFill(10f + (1f / 4096f), 0f, 0.5f)), "A move of one step shows.");
        Assert.AreNotEqual(baseline, DisplayListTextWriter.ToText(OneFill(10f, 0f, 0.5f + (1f / 4096f))), "A color change of one step shows.");
    }

    [TestMethod]
    public void TheSamePaintUsedTwice_IsDefinedOnceAndNamedTwice()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        builder.FillPath(path, paint);
        builder.FillPath(path, paint, FillRule.EvenOdd);

        string text = DisplayListTextWriter.ToText(builder.Build());

        Assert.AreEqual(1, Count(text, "path1 ="));
        Assert.AreEqual(1, Count(text, "paint1 ="));
        StringAssert.Contains(text, "FillPath path1 paint1 NonZero\nFillPath path1 paint1 EvenOdd\n");
    }

    [TestMethod]
    public void SubListNames_AreAssignedWhenTheBlockOpens_AndNestedDefinitionsGoInside()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        DisplayListBuilder inner = builder.BeginSubList();
        PathId square = inner.AddPath(Rect(0f, 0f, 4f, 4f));
        inner.FillPath(square, inner.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        SubListId innerId = inner.EndSubList();
        DisplayListBuilder outer = builder.BeginSubList();
        outer.DrawList(innerId, Matrix3x2.CreateTranslation(1f, 2f));
        SubListId outerId = outer.EndSubList();
        builder.DrawList(outerId);

        string text = DisplayListTextWriter.ToText(builder.Build());

        Assert.AreEqual(
            "psdl-text 1\npage Slide 0 \"\"\nsize 100 100\nbackground none\n"
            + "sub1 = {\n"
            + "  sub2 = {\n"
            + "    path1 = M 0 0 L 4 0 L 4 4 L 0 4 Z\n"
            + "    paint1 = Solid rgba(1 0 0 1)\n"
            + "    FillPath path1 paint1 NonZero\n"
            + "  }\n"
            + "  DrawList sub2 [1 0 0 1 1 2]\n"
            + "}\n"
            + "DrawList sub1 [1 0 0 1 0 0]\n",
            text);
    }

    // ------------------------------------------------------------------ strings

    [TestMethod]
    public void Strings_AreEscapedByTheFixedTable()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f), new PageInfo(PageKind.Other, 3, "a\"b\\c\nd\re\tf\u0001g\u007Fh\u00ADi\u200Bj\u2028k\uFEFFl\uFFFAm \u00E9\u4E2D\uD83D\uDE00"));
        builder.BeginElement("el\u0000\u2060x");
        builder.EndElement();

        string text = DisplayListTextWriter.ToText(builder.Build());

        StringAssert.Contains(
            text,
            "page Other 3 \"a\\\"b\\\\c\\nd\\re\\tf\\u{0001}g\\u{007F}h\\u{00AD}i\\u{200B}j\\u{2028}k\\u{FEFF}l\\u{FFFA}m \u00E9\u4E2D\uD83D\uDE00\"\n");
        StringAssert.Contains(text, "BeginElement \"el\\u{0000}\\u{2060}x\"\n");
    }

    [TestMethod]
    public void Strings_EscapeALoneSurrogateAndKeepAValidPair()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f), new PageInfo(PageKind.Slide, 0, "\uD800x\uDC00y\uD83D\uDE00z\uD83D"));

        string text = DisplayListTextWriter.ToText(builder.Build());

        StringAssert.Contains(text, "page Slide 0 \"\\u{D800}x\\u{DC00}y\uD83D\uDE00z\\u{D83D}\"\n");
        Assert.AreEqual(text, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)), "The text is valid UTF-16, so it survives UTF-8.");
    }

    [TestMethod]
    public void Header_WritesNoneForATransparentPageAndOmitsMissingLanguageAndRef()
    {
        string text = DisplayListTextWriter.ToText(new DisplayListBuilder(new SizeF(612f, 792.5f), new PageInfo(PageKind.NotesPage, 7, "Notes")).Build());

        Assert.AreEqual("psdl-text 1\npage NotesPage 7 \"Notes\"\nsize 612 792.5\nbackground none\n", text);
    }

    // ------------------------------------------------------------------ destinations and culture

    [TestMethod]
    public void TheThreeDestinations_WriteTheSameText()
    {
        DisplayList list = TypicalSlideScene.Build();
        string expected = DisplayListTextWriter.ToText(list);

        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        DisplayListTextWriter.Write(list, writer);
        var buffer = new ArrayBufferWriter<char>();
        DisplayListTextWriter.Write(list, buffer);

        Assert.AreEqual(expected, writer.ToString());
        Assert.AreEqual(expected, new string(buffer.WrittenSpan));
        Assert.IsGreaterThan(8192, expected.Length, "The slide is larger than one chunk, so the streaming path ran.");
    }

    [TestMethod]
    public void TheTextWriter_ReceivesChunksNotOneWrite()
    {
        DisplayList list = TypicalSlideScene.Build();
        var recording = new CountingWriter();

        DisplayListTextWriter.Write(list, recording);

        Assert.IsGreaterThan(1, recording.Writes);
        Assert.AreEqual(DisplayListTextWriter.ToText(list), recording.ToString());
    }

    [TestMethod]
    public void Text_DoesNotDependOnTheCurrentCulture()
    {
        DisplayList list = BuildEveryCommand();
        string expected = DisplayListTextWriter.ToText(list);
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "de-DE", "ar-SA", "fa-IR", "fr-FR", "tr-TR" })
            {
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                }
                catch (CultureNotFoundException)
                {
                    continue;
                }

                Assert.AreEqual(expected, DisplayListTextWriter.ToText(list), name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void Text_IsTheSameWhenWrittenAgainAndFromAnotherThread()
    {
        DisplayList list = TypicalSlideScene.Build();
        string expected = DisplayListTextWriter.ToText(list);
        string? other = null;

        var thread = new System.Threading.Thread(() => other = DisplayListTextWriter.ToText(list));
        thread.Start();
        thread.Join();

        Assert.AreEqual(expected, DisplayListTextWriter.ToText(list));
        Assert.AreEqual(expected, other);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        DisplayList list = new DisplayListBuilder(new SizeF(1f, 1f)).Build();

        Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListTextWriter.ToText(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListTextWriter.Write(null!, new StringWriter(CultureInfo.InvariantCulture)));
        Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListTextWriter.Write(list, (TextWriter)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListTextWriter.Write(list, (IBufferWriter<char>)null!));
    }

    // ------------------------------------------------------------------ constructs that have no text form yet

    [TestMethod]
    public void ALinkOrTagCommand_ThrowsNotSupportedUntilTheirTypesExist()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        PathId region = builder.AddPath(Rect(0f, 0f, 1f, 1f));
        builder.Link(region, builder.AddLink(new object()));
        DisplayList withLink = builder.Build();

        var tagged = new DisplayListBuilder(new SizeF(10f, 10f));
        TagId tag = tagged.AddTag(new object());
        tagged.BeginTag(tag);
        tagged.EndTag();
        DisplayList withTag = tagged.Build();

        Assert.ThrowsExactly<NotSupportedException>(() => DisplayListTextWriter.ToText(withLink));
        Assert.ThrowsExactly<NotSupportedException>(() => DisplayListTextWriter.ToText(withTag));
    }

    // ------------------------------------------------------------------ budget

    [TestMethod]
    [DoNotParallelize]
    public void TypicalSlide_IsWrittenInUnderOneMillisecondAfterWarmUp()
    {
        DisplayList list = TypicalSlideScene.Build();
        var buffer = new ArrayBufferWriter<char>(1 << 18);
        for (int i = 0; i < 300; i++)
        {
            buffer.ResetWrittenCount();
            DisplayListTextWriter.Write(list, buffer);
        }

        double best = double.MaxValue;
        for (int round = 0; round < 7; round++)
        {
            const int Calls = 20;
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < Calls; i++)
            {
                buffer.ResetWrittenCount();
                DisplayListTextWriter.Write(list, buffer);
            }

            best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMilliseconds / Calls);
        }

        Assert.IsLessThan(1.0, best, $"The typical slide took {best:F3} ms per write; the budget is 1 ms (NFR-DLS-004).");
        Assert.IsGreaterThan(20000, buffer.WrittenCount);
    }

    // ------------------------------------------------------------------ the grammar document

    private static string ReadDocumentExample()
    {
        string document = File.ReadAllText(FindRepositoryFile("docs/formats/psdl-text.md"), Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal);
        int heading = document.IndexOf("## 9. Example", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, heading, "The document must have section 9.");
        int open = document.IndexOf("```\n", heading, StringComparison.Ordinal);
        int close = document.IndexOf("\n```", open + 4, StringComparison.Ordinal);
        Assert.IsTrue(open > 0 && close > open, "The example must be a fenced block.");
        return string.Concat(document.AsSpan(open + 4, close - (open + 4)), "\n");
    }

    // The example uses a structure tag and a link, whose types do not exist yet. Without them the same commands are written: the tag lines
    // and the link lines go, and what was inside the tag moves out one level.
    private static string WithoutTagAndLink(string example)
    {
        var text = new StringBuilder();
        bool inTag = false;
        foreach (string line in example.Split('\n'))
        {
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("tag1 = ", StringComparison.Ordinal) || line.StartsWith("link1 = ", StringComparison.Ordinal) || line.StartsWith("Link ", StringComparison.Ordinal))
            {
                continue;
            }

            if (line == "BeginTag tag1")
            {
                inTag = true;
                continue;
            }

            if (line == "EndTag")
            {
                inTag = false;
                continue;
            }

            text.Append(inTag ? line[2..] : line).Append('\n');
        }

        // path6 is only used by the link.
        return text.ToString().Replace("path6 = M 60 60 L 120 60 L 120 100 L 60 100 Z\n", string.Empty, StringComparison.Ordinal);
    }

    private static string FindRepositoryFile(string relativePath)
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory, "PowerSharp.slnx")))
            {
                return System.IO.Path.Combine(directory, relativePath);
            }

            directory = System.IO.Path.GetDirectoryName(directory);
        }

        throw new FileNotFoundException("PowerSharp.slnx was not found above the test assembly.");
    }

    // The list of the example, built with the calls that a scene builder would make. With reverseResources the paths and paints that the
    // list uses are added first in reverse order (and a decoy path nobody uses), so every resource ID differs from the plain build.
    private static DisplayList BuildExample(bool reverseResources)
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, 0, "Title slide", "en-US", "slide:256"), new ColorF(1f, 1f, 1f, 1f));
        Path frame = Rect(40f, 40f, 880f, 460f);
        Path clip = Rect(0f, 0f, 200f, 100f);
        Path triangle = Poly(450f, 80f, 750f, 80f, 600f, 300f);
        Path shelf = Rect(40f, 400f, 260f, 80f);
        Path tile = Rect(0f, 0f, 4f, 4f);
        Paint white = new SolidPaint(new ColorF(1f, 1f, 1f, 1f));
        Paint red = new SolidPaint(new ColorF(0.9f, 0.2f, 0.1f, 1f));
        Paint gray = new SolidPaint(new ColorF(0.3f, 0.3f, 0.3f, 1f));
        Paint ink = new SolidPaint(new ColorF(0.1f, 0.1f, 0.1f, 1f));
        if (reverseResources)
        {
            builder.AddPaint(ink);
            builder.AddPaint(gray);
            builder.AddPaint(red);
            builder.AddPaint(white);
            builder.AddPath(Rect(1f, 2f, 3f, 4f));
            builder.AddPath(tile);
            builder.AddPath(shelf);
            builder.AddPath(triangle);
            builder.AddPath(clip);
            builder.AddPath(frame);
        }

        var imageBlob = BlobId.Compute("psdl-text example image"u8);
        ImageId picture = builder.AddImage(ImageResource.CreateRaster(
            imageBlob,
            ImageFormat.Png,
            new Size2I(640, 320),
            96f,
            96f,
            effects: ImageEffectChain.Create(new LuminanceEffect(0.1f, 0.2f))));

        using (builder.Element("slide:256/shape:2"))
        {
            PathId framePath = builder.AddPath(frame);
            PaintId gradient = builder.AddPaint(new LinearGradientPaint(
                new PointF(40f, 40f),
                new PointF(40f, 500f),
                GradientStops.Create([new GradientStop(0f, new ColorF(0.2f, 0.4f, 0.8f, 1f)), new GradientStop(1f, new ColorF(0.05f, 0.1f, 0.3f, 1f))]),
                ExtendMode.Reflect,
                GradientSpace.LinearSrgb));
            builder.FillPath(framePath, gradient);
            StrokeId dashed = builder.AddStroke(new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Round, dashArray: [6f, 3f]));
            builder.StrokePath(framePath, dashed, builder.AddPaint(white));
        }

        using (builder.Transform(Matrix3x2.CreateTranslation(100f, 120f)))
        using (builder.Clip(builder.AddPath(clip)))
        {
            builder.DrawImage(picture, new Matrix3x2(200f, 0f, 0f, 100f, 0f, 0f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.HighQuality, 0.9f);
        }

        DisplayListBuilder maskContent = builder.BeginSubList();
        maskContent.FillPath(maskContent.AddPath(triangle), maskContent.AddPaint(white));
        SubListId mask = maskContent.EndSubList();

        var layer = new LayerParams(
            0.75f,
            BlendMode.Multiply,
            true,
            mask: SoftMask.CreateLuminosity(mask),
            effects: EffectStack.Create(
                new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 4f, 6f, 0.7854f),
                new GlowEffect(new ColorF(1f, 0.8f, 0f, 0.6f), 5f)),
            bounds: new RectangleF(440f, 70f, 320f, 240f));
        using (builder.Layer(layer))
        {
            builder.FillPath(builder.AddPath(triangle), builder.AddPaint(red));
        }

        PathId shelfPath = builder.AddPath(shelf);
        DisplayListBuilder tileContent = builder.BeginSubList();
        PathId tilePath = tileContent.AddPath(tile);
        PaintId tilePaint = tileContent.AddPaint(gray);
        tileContent.FillPath(tilePath, tilePaint);
        SubListId tileList = tileContent.EndSubList();
        builder.FillPath(shelfPath, builder.AddPaint(PatternPaint.FromSubList(tileList, new RectangleF(0f, 0f, 8f, 8f))), FillRule.EvenOdd);
        builder.DrawList(tileList, Matrix3x2.CreateTranslation(320f, 400f));

        using (builder.Artifact(ArtifactKind.Pagination))
        {
            builder.FillPath(tilePath, tilePaint);
        }

        // The tag of the document example is left out: StructureTag does not exist yet. The glyph run is drawn at the top level.
        GlyphRunId run = builder.AddGlyphRun(GlyphRun.Create(
            BoxGlyphFontFace.Default,
            24f,
            [43u, 44u],
            GlyphPositions.FromAdvances([14.4f, 14.4f]),
            new PointF(60f, 90f),
            GlyphOrientation.Horizontal,
            0,
            "en-US",
            "Hi",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)]));
        builder.DrawGlyphRun(run, builder.AddPaint(ink));
        return builder.Build();
    }

    // ------------------------------------------------------------------ small lists

    private static Path Rect(float x, float y, float width, float height)
    {
        return Poly(x, y, x + width, y, x + width, y + height, x, y + height);
    }

    private static Path Poly(params float[] coordinates)
    {
        var path = new PathBuilder();
        for (int i = 0; i < coordinates.Length; i += 2)
        {
            var point = new Vector2(coordinates[i], coordinates[i + 1]);
            if (i == 0)
            {
                path.MoveTo(point);
            }
            else
            {
                path.LineTo(point);
            }
        }

        return path.Close().ToPath();
    }

    private static DisplayList OneFill(float x, float y, float green)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(Rect(x, y, 5f, 5f));
        builder.FillPath(path, builder.AddPaint(new SolidPaint(new ColorF(0f, green, 0f, 1f))));
        return builder.Build();
    }

    private static DisplayList BuildTwoShapes(bool pathsFirst, bool decoys)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f), new PageInfo(PageKind.Slide, 0, "two"));
        if (decoys)
        {
            builder.AddPath(Rect(90f, 90f, 1f, 1f));
            builder.AddStroke(new StrokeStyle(9f));
        }

        PathId a;
        PathId b;
        PaintId red;
        PaintId blue;
        if (pathsFirst)
        {
            a = builder.AddPath(Rect(0f, 0f, 10f, 10f));
            b = builder.AddPath(Rect(20f, 20f, 10f, 10f));
            red = builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)));
            blue = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        }
        else
        {
            blue = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
            red = builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)));
            b = builder.AddPath(Rect(20f, 20f, 10f, 10f));
            a = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        }

        builder.FillPath(a, red);
        builder.FillPath(b, blue);
        builder.StrokePath(a, builder.AddStroke(new StrokeStyle(1f)), blue);
        return builder.Build();
    }

    private static int Count(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    // ------------------------------------------------------------------ a list with every command

    private static DisplayList BuildEveryCommand()
    {
        var builder = new DisplayListBuilder(new SizeF(800f, 600f), new PageInfo(PageKind.HandoutPage, 12, "Every \"command\"", "de-DE", "slide:7"), new ColorF(0.96f, 0.96f, 0.9f, 0.5f));
        var pixels = BlobId.Compute("every command picture"u8);
        var profile = BlobId.Compute("every command profile"u8);
        var vectorBytes = BlobId.Compute("every command drawing"u8);
        var red = new ColorF(1f, 0f, 0f, 1f);
        var blue = new ColorF(0f, 0f, 1f, 0.5f);

        // Sub-lists: a mask, a pattern tile, a vector image's drawing and a reusable group.
        DisplayListBuilder maskDraw = builder.BeginSubList();
        maskDraw.FillPath(maskDraw.AddPath(Rect(0f, 0f, 50f, 50f)), maskDraw.AddPaint(new SolidPaint(new ColorF(1f, 1f, 1f, 1f))));
        SubListId alphaMask = maskDraw.EndSubList();

        DisplayListBuilder lumaDraw = builder.BeginSubList();
        lumaDraw.FillPath(lumaDraw.AddPath(Rect(5f, 5f, 40f, 40f)), lumaDraw.AddPaint(new SolidPaint(new ColorF(0.5f, 0.5f, 0.5f, 1f))));
        SubListId lumaMask = lumaDraw.EndSubList();

        DisplayListBuilder tileDraw = builder.BeginSubList();
        tileDraw.FillPath(tileDraw.AddPath(Rect(0f, 0f, 3f, 3f)), tileDraw.AddPaint(new SolidPaint(blue)));
        SubListId tile = tileDraw.EndSubList();

        DisplayListBuilder svgDraw = builder.BeginSubList();
        svgDraw.FillPath(svgDraw.AddPath(Rect(0f, 0f, 120f, 80f)), svgDraw.AddPaint(new SolidPaint(red)));
        SubListId svgContent = svgDraw.EndSubList();

        // Images: a raster picture with every optional field and a vector image with a nested chain.
        PaintId overlayPaint = builder.AddPaint(new SolidPaint(new ColorF(0.2f, 0.4f, 0.6f, 0.8f)));
        ImageId picture = builder.AddImage(ImageResource.CreateRaster(
            pixels,
            ImageFormat.Jpeg,
            new Size2I(1024, 768),
            72.5f,
            72.5f,
            ImageColorSpace.ProfiledRgb,
            profile,
            new RectangleF(0.1f, 0.2f, 0.7f, 0.6f),
            ImageEffectChain.Create(
                new AlphaBiLevelEffect(0.25f),
                new AlphaCeilingEffect(),
                new AlphaFloorEffect(),
                new AlphaInverseEffect(),
                new AlphaInverseEffect(new ColorF(1f, 0f, 0f, 1f)),
                new AlphaModulateEffect(ImageEffectChain.Create(new GrayscaleEffect(), new BlurImageEffect(2f, true))),
                new AlphaModulateEffect(ImageEffectChain.Empty),
                new AlphaModulateFixedEffect(0.5f),
                new AlphaReplaceEffect(0.75f),
                new BiLevelEffect(0.5f),
                new BlurImageEffect(1.5f, false),
                new ColorChangeEffect(new ColorF(1f, 1f, 1f, 1f), new ColorF(0f, 0f, 0f, 0f), false),
                new ColorReplaceEffect(blue),
                new DuotoneEffect(new ColorF(0f, 0f, 0.5f, 1f), new ColorF(1f, 1f, 0.5f, 1f)),
                new FillOverlayImageEffect(overlayPaint, BlendMode.SoftLight),
                new GrayscaleEffect(),
                new HslEffect(Angle.FromDegrees(30.0), 0.2f, -0.1f),
                new LuminanceEffect(0.2f, -0.3f),
                new TintEffect(Angle.FromDegrees(210.0), 0.4f))));
        ImageId drawing = builder.AddImage(ImageResource.CreateVector(
            vectorBytes,
            ImageFormat.Svg,
            svgContent,
            new SizeF(120f, 80f),
            effects: ImageEffectChain.Create(new GrayscaleEffect()),
            pixelSize: new Size2I(240, 160)));

        // Paints of every kind and clause.
        PathId blob = builder.AddPath(new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .QuadTo(new Vector2(10f, -5f), new Vector2(20f, 0f))
            .CubicTo(new Vector2(25f, 10f), new Vector2(15f, 20f), new Vector2(0f, 15f))
            .Close()
            .MoveTo(new Vector2(5f, 5f))
            .Close()
            .ToPath());
        var stops = GradientStops.Create([new GradientStop(0f, red), new GradientStop(0.5f, blue), new GradientStop(0.5f, new ColorF(0f, 1f, 0f, 1f)), new GradientStop(1f, red)]);
        Matrix3x2 skew = new(1f, 0.25f, -0.25f, 1f, 3f, 4f);
        PaintId linear = builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(100f, 50f), stops, ExtendMode.Repeat, GradientSpace.LinearSrgb, AlphaInterpolation.Straight, skew));
        PaintId radial = builder.AddPaint(new RadialGradientPaint(new PointF(10f, 10f), 2f, new PointF(12f, 12f), 30f, stops, ExtendMode.Pad, GradientSpace.Srgb, AlphaInterpolation.Premultiplied, null));
        PaintId sweep = builder.AddPaint(new SweepGradientPaint(new PointF(50f, 50f), 0f, 6.2832f, stops, ExtendMode.Repeat, GradientSpace.LinearSrgb, AlphaInterpolation.Straight, skew));
        PaintId plainSweep = builder.AddPaint(new SweepGradientPaint(new PointF(1f, 2f), 1.5707964f, -0.5f, stops));
        PaintId rectGradient = builder.AddPaint(new RectGradientPaint(new RectangleF(40f, 40f, 20f, 20f), new RectangleF(0f, 0f, 100f, 100f), stops, GradientSpace.LinearSrgb, AlphaInterpolation.Straight, skew));
        PaintId shapeGradient = builder.AddPaint(new ShapeGradientPaint(blob, new RectangleF(5f, 5f, 4f, 4f), stops, GradientSpace.Srgb, AlphaInterpolation.Premultiplied, null));
        PaintId patternSub = builder.AddPaint(PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 6f, 6f), skew));
        PaintId patternImage = builder.AddPaint(PatternPaint.FromImage(picture, new RectangleF(0f, 0f, 16f, 12f)));
        PaintId imagePaint = builder.AddPaint(new ImagePaint(drawing, ImageTileMode.FlipXY, ImageAlignment.BottomRight, 0.5f, 2f, skew));
        PaintId plainImagePaint = builder.AddPaint(new ImagePaint(picture));
        PaintId solid = builder.AddPaint(new SolidPaint(new ColorF(0.1f, 0.2f, 0.3f, 1f)));

        // Strokes.
        StrokeId hairline = builder.AddStroke(StrokeStyle.Hairline);
        StrokeId fancy = builder.AddStroke(new StrokeStyle(3.5f, StrokeCap.Square, StrokeJoin.Bevel, 4f, [5f, 2f, 1f, 2f], 1.5f, false));
        StrokeId capsOff = builder.AddStroke(new StrokeStyle(1f, capsOnDashes: false));

        // Glyph runs: horizontal and vertical, with bidi, language, odd text and a second face.
        var second = new BoxGlyphFontFace("Second \"Face\"", 700, FontFaceStyle.Italic, 2);
        GlyphRunId horizontal = builder.AddGlyphRun(GlyphRun.Create(
            BoxGlyphFontFace.Default,
            12f,
            [10u, 11u, 12u],
            GlyphPositions.Create([7.2f, 7.2f, 7.2f], [new PointF(0f, 0f), new PointF(0.5f, -1f), new PointF(0f, 0f)]),
            new PointF(30f, 200f),
            GlyphOrientation.Horizontal,
            1,
            null,
            "a\tb\u0001",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1), new GlyphCluster(2, 1)]));
        GlyphRunId vertical = builder.AddGlyphRun(GlyphRun.Create(
            second,
            16f,
            [1u, 2u],
            GlyphPositions.FromAdvances([16f, 16f]),
            new PointF(300f, 100f),
            GlyphOrientation.Vertical,
            0,
            "ja",
            "\u7E26\u66F8",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)],
            [VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90]));

        // Commands.
        using (builder.Element("slide:7/group:1"))
        using (builder.Transform(Matrix3x2.CreateTranslation(10f, 20f)))
        {
            using (builder.Artifact(ArtifactKind.Background))
            {
                builder.FillPath(builder.AddPath(Rect(0f, 0f, 780f, 580f)), solid);
            }

            using (builder.Artifact(ArtifactKind.Pagination))
            {
                builder.FillPath(blob, solid);
            }

            using (builder.Artifact(ArtifactKind.Layout))
            {
                builder.StrokePath(blob, hairline, linear);
            }

            using (builder.Clip(blob, FillRule.EvenOdd, false))
            {
                builder.FillPath(blob, radial, FillRule.EvenOdd);
                builder.FillPath(blob, sweep);
                builder.FillPath(blob, plainSweep, FillRule.EvenOdd);
                builder.FillPath(blob, rectGradient);
                builder.FillPath(blob, shapeGradient);
            }

            using (builder.ClipGlyphs(horizontal))
            {
                builder.FillPath(blob, patternSub);
                builder.FillPath(blob, patternImage);
            }

            builder.StrokePath(blob, fancy, imagePaint);
            builder.StrokePath(blob, capsOff, plainImagePaint);
            builder.DrawImage(picture, Matrix3x2.CreateScale(100f, 75f), new RectangleF(0f, 0f, 1f, 1f));
            builder.DrawImage(drawing, new Matrix3x2(120f, 0f, 0f, 80f, 300f, 0f), new RectangleF(-0.1f, 0.25f, 0.5f, 0.75f), ImageInterpolation.Nearest, 0.5f);
            builder.DrawImage(picture, Matrix3x2.Identity, new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bicubic, 1f);
            builder.DrawGlyphRun(horizontal, solid);
            builder.DrawGlyphRun(vertical, linear, fancy, radial);
            builder.DrawGlyphRun(vertical, null, hairline, solid);
            builder.DrawGlyphRun(horizontal);
            builder.DrawList(tile, Matrix3x2.CreateTranslation(500f, 400f));
        }

        // Layers: every blend mode, an alpha mask with a table, a luminosity mask with a backdrop, a clip and every effect.
        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
        {
            using (builder.Layer(new LayerParams(0.5f, mode)))
            {
                builder.FillPath(blob, solid);
            }
        }

        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            using (builder.Layer(new LayerParams(0.5f, composite: op)))
            {
                builder.FillPath(blob, solid);
            }
        }

        using (builder.Layer(new LayerParams(1f, BlendMode.Multiply, true, composite: CompositeOperator.Xor)))
        {
            builder.FillPath(blob, solid);
        }

        byte[] table = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = (byte)(255 - i);
        }

        var effects = EffectStack.Create(
            new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.4f), 3f, 5f, 0.5f, 1.1f, 0.9f, 0.1f, -0.1f, EffectAlignment.TopLeft, false),
            new InnerShadowEffect(blue, 2f, 3f, 1.5f),
            new GlowEffect(red, 4f),
            new SoftEdgeEffect(2.5f),
            new ReflectionEffect(1f, 0.5f, 0f, 0f, 0.9f, 2f, 1.5707964f, 1.5707964f, 1f, -1f, 0f, 0f, EffectAlignment.Bottom, true),
            new BlurEffect(3f, true),
            new FillOverlayEffect(solid, BlendMode.Overlay));
        using (builder.Layer(new LayerParams(1f, BlendMode.Normal, false, blob, SoftMask.CreateAlpha(alphaMask, table), effects, new RectangleF(0f, 0f, 200f, 200f))))
        {
            builder.FillPath(blob, solid);
        }

        using (builder.Layer(new LayerParams(0.25f, BlendMode.Screen, true, mask: SoftMask.CreateLuminosity(lumaMask, new ColorF(0.5f, 0.5f, 0.5f, 1f), table))))
        {
            builder.FillPath(blob, linear);
        }

        using (builder.Layer(new LayerParams(0.9f, mask: SoftMask.CreateAlpha(alphaMask))))
        {
            builder.FillPath(blob, solid);
        }

        using (builder.Layer(new LayerParams(0.8f, mask: SoftMask.CreateLuminosity(lumaMask))))
        {
            builder.FillPath(blob, solid);
        }

        return builder.Build();
    }

    private sealed class CountingWriter : StringWriter
    {
        public CountingWriter()
            : base(CultureInfo.InvariantCulture)
        {
        }

        public int Writes { get; private set; }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            Writes++;
            base.Write(buffer);
        }
    }
}
