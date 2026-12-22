// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Equations;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>The layout input that is built from the effective values of a text body (T12.05.01, FR-LYT-190).</summary>
[TestClass]
public sealed class TextLayoutInputBuilderTests
{
    private static readonly SizeF s_rectangle = new(400, 200);

    [TestMethod]
    [DataRow("run", 11f)]
    [DataRow("paragraph", 12f)]
    [DataRow("list style", 13f)]
    [DataRow("layout", 14f)]
    [DataRow("master", 15f)]
    [DataRow("master text style", 16f)]
    public void Build_SizeAndMarginOfEveryLevel_AreThoseOfTheFirstLevelThatDeclaresThem(string first, float expected)
    {
        var deck = new Deck();
        string[] levels = ["run", "paragraph", "list style", "layout", "master", "master text style"];
        Paragraph paragraph = deck.Body.Paragraphs[0];
        Run run = paragraph.AppendRun("abc");
        for (int i = Array.IndexOf(levels, first); i < levels.Length; i++)
        {
            var value = Length.FromPoints(11 + i);
            ParagraphProperties? level = levels[i] switch
            {
                "run" => null,
                "paragraph" => paragraph.Properties,
                "list style" => deck.Body.ListStyle.GetOrCreateLevel(0),
                "layout" => deck.LayoutShape.TextBody!.ListStyle.GetOrCreateLevel(0),
                "master" => deck.MasterShape.TextBody!.ListStyle.GetOrCreateLevel(0),
                _ => deck.Master.TextStyles.Body.GetOrCreateLevel(0),
            };
            (level?.DefaultRunProperties ?? run.Properties).Size = value;
            level?.MarginLeft = value;
        }

        LayoutParagraph result = Build(deck.Body).Paragraphs[0];

        Assert.AreEqual(expected, result.Inlines[0].Style.SizePt);
        Assert.AreEqual(Math.Max(expected, 12f), result.Style.MarginLeftPt, "a run has no margin");
    }

    [TestMethod]
    public void Build_RunProperties_AreAllMapped()
    {
        var deck = new Deck();
        Run run = deck.Body.Paragraphs[0].AppendRun("a\tb");
        RunProperties p = run.Properties;
        p.Size = Length.FromPoints(20.5);
        p.Bold = true;
        p.Italic = true;
        p.Caps = TextCaps.Small;
        p.Spacing = Length.FromPoints(-1.5);
        p.KerningMinSize = Length.FromPoints(12);
        p.Baseline = Ratio.FromPercent(-25);
        p.Language = "ja-JP";
        p.AlternateLanguage = "en-GB";
        p.Underline = TextUnderline.WavyDouble;
        p.Strike = TextStrike.Double;
        p.RightToLeft = true;
        p.Kumimoji = true;
        p.NormalizeHeight = true;
        p.Latin = new TextFont("Aptos");
        p.EastAsian = new TextFont("Yu Gothic");
        p.ComplexScript = new TextFont("Arial");
        p.Symbol = new TextFont("Symbol");

        var text = (LayoutInline.Text)Build(deck.Body).Paragraphs[0].Inlines[0];

        Assert.AreEqual("a\tb", text.Value);
        var expected = new LayoutRunStyle
        {
            Fonts = new FontSlotRequests(new("Aptos"), new("Yu Gothic"), new("Arial"), new FontSlotRequest("Symbol")),
            SizePt = 20.5f,
            Bold = true,
            Italic = true,
            Caps = LayoutCaps.Small,
            SpacingPt = -1.5f,
            KerningMinSizePt = 12,
            BaselineShift = -0.25f,
            Language = "ja-JP",
            AlternateLanguage = "en-GB",
            Underline = UnderlineStyle.WavyDouble,
            Strike = StrikeStyle.Double,
            RightToLeft = true,
            Kumimoji = true,
            NormalizeHeight = true,
            StyleKey = text.Style.StyleKey,
        };
        Assert.AreEqual(expected, text.Style);
    }

    [TestMethod]
    public void Build_ParagraphProperties_AreAllMapped()
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.AddParagraph("abc");
        ParagraphProperties p = paragraph.Properties;
        p.Level = 2;
        p.MarginLeft = Length.FromPoints(30);
        p.MarginRight = Length.FromPoints(10);
        p.Indent = Length.FromPoints(-18);
        p.Alignment = TextAlignment.ThaiDistributed;
        p.DefaultTabSize = Length.FromPoints(50);
        p.RightToLeft = true;
        p.EastAsianLineBreak = false;
        p.LatinLineBreak = true;
        p.HangingPunctuation = false;
        p.FontAlignment = FontAlignment.Bottom;
        p.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90));
        p.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(6));
        p.SpaceAfter = TextSpacing.FromPercent(Ratio.FromPercent(20));
        p.SetTabStops([new TabStop(Length.FromPoints(100), TabAlignment.Decimal), new TabStop(Length.FromPoints(40), TabAlignment.Right)]);

        LayoutParagraph result = Build(deck.Body).Paragraphs[1];

        Assert.AreEqual(1, result.SourceIndex);
        CollectionAssert.AreEqual(new LayoutTabStop[] { new(40, LayoutTabAlignment.Right), new(100, LayoutTabAlignment.Decimal) }, result.Style.TabStops.ToArray());
        var expected = new LayoutParagraphStyle
        {
            Level = 2,
            MarginLeftPt = 30,
            MarginRightPt = 10,
            IndentPt = -18,
            Alignment = LayoutAlignment.ThaiDistributed,
            DefaultTabSizePt = 50,
            RightToLeft = true,
            EastAsianLineBreak = false,
            LatinLineBreak = true,
            HangingPunctuation = false,
            FontAlignment = LayoutFontAlignment.Bottom,
            LineSpacing = new LayoutSpacing(IsPoints: false, 0.9f),
            SpaceBefore = new LayoutSpacing(IsPoints: true, 6),
            SpaceAfter = new LayoutSpacing(IsPoints: false, 0.2f),
            TabStops = result.Style.TabStops,
        };
        Assert.AreEqual(expected, result.Style);
    }

    [TestMethod]
    public void Build_BodyProperties_AreAllMapped()
    {
        var deck = new Deck();
        TextBodyProperties p = deck.Body.Properties;
        p.InsetLeft = Length.FromPoints(1);
        p.InsetTop = Length.FromPoints(2);
        p.InsetRight = Length.FromPoints(3);
        p.InsetBottom = Length.FromPoints(4);
        p.Wrap = TextWrapping.None;
        p.Anchor = TextAnchor.Distributed;
        p.AnchorCenter = true;
        p.VerticalType = VerticalTextKind.MongolianVertical;
        p.VerticalOverflow = TextVerticalOverflow.Ellipsis;
        p.HorizontalOverflow = TextHorizontalOverflow.Clip;
        p.ColumnCount = 3;
        p.ColumnSpacing = Length.FromPoints(9);
        p.RightToLeftColumns = true;
        p.Rotation = Angle.FromDegrees(45);
        p.Upright = true;
        p.SpaceFirstLastParagraph = true;
        p.CompatibleLineSpacing = true;
        p.FromWordArt = true;
        p.ForceAntialias = true;
        p.Autofit = new Autofit.Normal(Ratio.FromPercent(62.5), Ratio.FromPercent(20));
        p.Warp = new TextWarp(TextWarpPreset.ArchUp, [new("adj", PowerSharp.Shapes.Geometry.GuideFormula.Parse("val 900"))]);

        TextLayoutInput input = new TextLayoutInputBuilder().Build(deck.Body, s_rectangle, shapeRotationDegrees: 30);

        Assert.AreEqual(s_rectangle, input.TextRectangle);
        Assert.AreEqual("textArchUp", input.Box.Warp!.Preset);
        Assert.AreEqual(new KeyValuePair<string, string>("adj", "val 900"), input.Box.Warp.Adjustments.Single());
        var expected = new TextBoxSettings
        {
            InsetLeftPt = 1,
            InsetTopPt = 2,
            InsetRightPt = 3,
            InsetBottomPt = 4,
            Wrap = false,
            Anchor = LayoutAnchor.Distributed,
            AnchorCenter = true,
            VerticalType = LayoutVerticalType.MongolianVertical,
            VerticalOverflow = LayoutVerticalOverflow.Ellipsis,
            HorizontalOverflow = LayoutHorizontalOverflow.Clip,
            ColumnCount = 3,
            ColumnSpacingPt = 9,
            RightToLeftColumns = true,
            RotationDegrees = 45,
            Upright = true,
            ShapeRotationDegrees = 30,
            SpaceFirstLastParagraph = true,
            CompatibleLineSpacing = true,
            FromWordArt = true,
            ForceAntialias = true,
            Autofit = new LayoutAutofit(LayoutAutofitKind.Normal, 0.625f, 0.2f, IsStale: true),
            Warp = input.Box.Warp,
        };
        Assert.AreEqual(expected, input.Box);

        deck.Body.MarkLayoutClean();
        Assert.IsFalse(Build(deck.Body).Box.Autofit.IsStale);
    }

    [TestMethod]
    public void Build_BodyThatDeclaresNothing_HasTheDefaultsOfTheSettings()
    {
        Assert.AreEqual(new TextBoxSettings(), Build(new Deck().Body).Box);
    }

    [TestMethod]
    public void LayoutEnums_HaveTheMembersOfTheModelInTheSameOrder()
    {
        AssertSame<TextAlignment, LayoutAlignment>();
        AssertSame<FontAlignment, LayoutFontAlignment>();
        AssertSame<TabAlignment, LayoutTabAlignment>();
        AssertSame<TextCaps, LayoutCaps>();
        AssertSame<TextUnderline, UnderlineStyle>();
        AssertSame<TextStrike, StrikeStyle>();
        AssertSame<TextAnchor, LayoutAnchor>();
        AssertSame<VerticalTextKind, LayoutVerticalType>();
        AssertSame<TextVerticalOverflow, LayoutVerticalOverflow>();
        AssertSame<TextHorizontalOverflow, LayoutHorizontalOverflow>();

        static void AssertSame<TModel, TLayout>()
            where TModel : struct, Enum
            where TLayout : struct, Enum
        {
            IEnumerable<string> model = Enum.GetValues<TModel>().Select(value => value + "=" + Convert.ToInt32(value, null)).Where(name => !name.StartsWith("Unknown", StringComparison.Ordinal));
            CollectionAssert.AreEqual(model.ToArray(), Enum.GetValues<TLayout>().Select(value => value + "=" + Convert.ToInt32(value, null)).ToArray(), typeof(TLayout).Name);
        }
    }

    [TestMethod]
    public void Build_Fields_ShowTheirValuesAndKeepTheOffsetsOfTheCachedText()
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        paragraph.AppendRun("No. ");
        paragraph.AppendField(FieldType.SlideNumber).CachedText = "<number>";
        paragraph.AppendRun(" of ");
        TextField date = paragraph.AppendField(new FieldType("datetime1"));
        date.Properties.Language = "en-US";
        date.CachedText = "";
        paragraph.AppendField(new FieldType("somethingElse")).CachedText = "kept";
        paragraph.AppendLineBreak();
        var context = FieldContext.For(deck.Slide, new TestClock(new DateTimeOffset(2026, 3, 9, 12, 0, 0, TimeSpan.Zero)));

        LayoutInline[] inlines = [.. new TextLayoutInputBuilder(context).Build(deck.Body, s_rectangle).Paragraphs[0].Inlines];

        Assert.AreEqual("No. |1| of |3/9/2026|kept", string.Join('|', inlines.OfType<LayoutInline.Text>().Select(text => text.Value)));
        Assert.AreEqual("False|True|False|True|True", string.Join('|', inlines.OfType<LayoutInline.Text>().Select(text => text.IsField)));
        Assert.AreEqual("0|4|12|16|16|20", string.Join('|', inlines.Select(inline => inline.SourceOffset)));
        Assert.AreEqual("4|8|4|0|4|1", string.Join('|', inlines.Select(inline => inline.SourceLength)));
        Assert.IsInstanceOfType<LayoutInline.Break>(inlines[5]);
    }

    [TestMethod]
    public void Build_SlideNumberWithoutContext_TakesThePageOfTheBody()
    {
        var deck = new Deck();
        deck.Body.Paragraphs[0].AppendField(FieldType.SlideNumber);
        deck.LayoutShape.TextBody!.Paragraphs[0].AppendField(FieldType.SlideNumber);

        Assert.AreEqual("1", ((LayoutInline.Text)Build(deck.Body).Paragraphs[0].Inlines[0]).Value);
        Assert.AreEqual("\u2039#\u203a", ((LayoutInline.Text)Build(deck.LayoutShape.TextBody).Paragraphs[0].Inlines[0]).Value);
    }

    [TestMethod]
    public void Build_MathItem_IsAnInlineObjectWithTheMeasuredSize()
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        paragraph.AppendRun("ab").Properties.Size = Length.FromPoints(40);
        var zone = new MathZone();
        zone.Add(new MathRun("x"));
        var item = MathItem.FromContent(zone);
        paragraph.InsertItem(1, item);
        paragraph.AppendRun("c");
        var builder = new TextLayoutInputBuilder(measurer: new HalfWidth());

        LayoutInline[] inlines = [.. builder.Build(deck.Body, s_rectangle).Paragraphs[0].Inlines];

        var math = (LayoutInline.Object)inlines[1];
        Assert.AreEqual(new InlineObjectMetrics(20, 40, 0), math.Metrics);
        Assert.AreSame(item, builder.Objects[math.ObjectId]);
        Assert.AreSame(inlines[0].Style, math.Style);
        Assert.AreEqual(2, math.SourceOffset);
        Assert.AreEqual(5, inlines[2].SourceOffset); // ab $x$ c
        Assert.AreEqual(new InlineObjectMetrics(40, 32, 8), ((LayoutInline.Object)Build(deck.Body).Paragraphs[0].Inlines[1]).Metrics);
    }

    [TestMethod]
    public void Build_EmptyParagraph_HasTheStyleOfItsEndAndNoBullet()
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        paragraph.EndProperties.Size = Length.FromPoints(33);
        paragraph.Properties.Bullet = new Bullet.Character("-");
        paragraph.AppendRun(string.Empty);

        LayoutParagraph result = Build(deck.Body).Paragraphs[0];

        Assert.IsEmpty(result.Inlines);
        Assert.AreEqual(33f, result.EndStyle.SizePt);
        Assert.IsNull(result.Bullet);
    }

    [TestMethod]
    public void Build_CharacterBullet_HasItsFontSizeAndColorAndNoLinesOfTheText()
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        RunProperties run = paragraph.AppendRun("abc").Properties;
        run.Size = Length.FromPoints(20);
        run.Bold = true;
        run.Underline = TextUnderline.Single;
        run.Caps = TextCaps.All;
        paragraph.Properties.Bullet = new Bullet.Character("\u00A7");
        paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings"));
        paragraph.Properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(45));
        var red = ColorSpec.FromSrgb(255, 0, 0);
        paragraph.Properties.BulletColor = new BulletColor.Explicit(red);
        var builder = new TextLayoutInputBuilder();

        LayoutBullet bullet = builder.Build(deck.Body, s_rectangle).Paragraphs[0].Bullet!;

        Assert.AreEqual(LayoutBulletKind.Text, bullet.Kind);
        Assert.AreEqual("\u00A7", bullet.Text);
        Assert.AreEqual("Wingdings", bullet.Style.Fonts.Latin.Typeface);
        Assert.AreEqual("Wingdings", bullet.Style.Fonts.Symbol!.Value.Typeface);
        Assert.AreEqual(9f, bullet.Style.SizePt);
        Assert.IsTrue(bullet.Style.Bold);
        Assert.AreEqual(UnderlineStyle.None, bullet.Style.Underline);
        Assert.AreEqual(LayoutCaps.None, bullet.Style.Caps);
        TextPaintSource paint = builder.Paints[bullet.Style.StyleKey];
        Assert.IsTrue(paint.IsBullet);
        Assert.AreEqual(red, paint.BulletColor);
    }

    // The codes of the glyphs in Wingdings, as Unicode published them in L2/12-368: 0x81 is the white 1, 0x8C the black 1.
    [TestMethod]
    [DataRow(AutoNumberScheme.CircleNumWdBlackPlain, 1, "\uF08C", "\u2776")]
    [DataRow(AutoNumberScheme.CircleNumWdBlackPlain, 10, "\uF095", "\u277F")]
    [DataRow(AutoNumberScheme.CircleNumWdBlackPlain, 11, "\uF08C", "\u2776")]
    [DataRow(AutoNumberScheme.CircleNumWdWhitePlain, 1, "\uF081", "\u2780")]
    [DataRow(AutoNumberScheme.CircleNumWdWhitePlain, 10, "\uF08A", "\u2789")]
    public void Build_WingdingsNumbers_AreCodesOfWingdings(AutoNumberScheme scheme, int number, string text, string logical)
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        paragraph.AppendRun("abc");
        paragraph.Properties.Bullet = new Bullet.AutoNumber(scheme, number);
        paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Arial"));

        LayoutBullet bullet = Build(deck.Body).Paragraphs[0].Bullet!;

        Assert.AreEqual(text, bullet.Text);
        Assert.AreEqual(logical, bullet.LogicalText);
        Assert.AreEqual("Wingdings", bullet.Style.Fonts.Latin.Typeface);
        Assert.AreEqual("Wingdings", bullet.Style.Fonts.Symbol!.Value.Typeface);
    }

    [TestMethod]
    public void Build_NumberedParagraphs_HaveTheirLabelsAndShareOneStyle()
    {
        var deck = new Deck();
        for (int i = 0; i < 3; i++)
        {
            deck.Body.AddParagraph("abc").Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        }

        LayoutBullet[] bullets = [.. Build(deck.Body).Paragraphs.Skip(1).Select(paragraph => paragraph.Bullet!)];

        Assert.AreEqual("1.|2.|3.", string.Join('|', bullets.Select(bullet => bullet.Text)));
        Assert.AreSame(bullets[0].Style, bullets[2].Style);
    }

    [TestMethod]
    public void Build_PictureBullet_HasTheProportionsOfItsImage()
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        paragraph.AppendRun("abc");
        ImageReference image = deck.Presentation.Images.Add(Bitmap(40, 20)).Reference;
        paragraph.Properties.Bullet = new Bullet.Picture(image);
        var builder = new TextLayoutInputBuilder();

        LayoutBullet bullet = builder.Build(deck.Body, s_rectangle).Paragraphs[0].Bullet!;

        Assert.AreEqual(LayoutBulletKind.Picture, bullet.Kind);
        Assert.AreEqual(image, builder.Pictures[bullet.PictureId]);
        Assert.AreEqual(2f, bullet.PictureAspectRatio);
    }

    [TestMethod]
    public void Build_RunsThatDifferOnlyInColor_HaveStylesThatDifferOnlyInTheirKey()
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        paragraph.AppendRun("a");
        paragraph.AppendRun("b").Properties.Highlight = ColorSpec.FromSrgb(255, 255, 0);
        paragraph.AppendRun("c");
        var builder = new TextLayoutInputBuilder();

        LayoutRunStyle[] styles = [.. builder.Build(deck.Body, s_rectangle).Paragraphs[0].Inlines.Select(inline => inline.Style)];

        Assert.AreSame(styles[0], styles[2]);
        Assert.AreNotEqual(styles[0].StyleKey, styles[1].StyleKey);
        // A highlight also has a key of its own, by which neighbours of one color share their band.
        Assert.AreEqual(styles[0], styles[1] with { StyleKey = styles[0].StyleKey, HighlightKey = null });
        Assert.IsNotNull(styles[1].HighlightKey);
        Assert.IsNotNull(builder.Paints[styles[1].StyleKey].Run.Highlight);
    }

    [TestMethod]
    public void Build_ThemeFonts_CarryTheScriptFontsOfTheirCollection()
    {
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        RunProperties run = paragraph.AppendRun("a").Properties;
        run.Latin = TextFont.FromTheme(ThemeFontRef.MajorLatin);
        run.EastAsian = TextFont.FromTheme(ThemeFontRef.MinorEastAsian);
        run.ComplexScript = TextFont.FromTheme(ThemeFontRef.MinorComplexScript);

        FontSlotRequests fonts = Build(deck.Body).Paragraphs[0].Inlines[0].Style.Fonts;

        Assert.AreEqual(deck.Master.Theme.Fonts.Major.Latin.Typeface, fonts.Latin.Typeface);
        Assert.IsNotNull(fonts.Latin.Scripts);
        Assert.IsNotNull(fonts.EastAsian.Scripts);
        Assert.AreNotSame(fonts.Latin.Scripts, fonts.EastAsian.Scripts);
        Assert.AreSame(fonts.EastAsian.Scripts, fonts.ComplexScript.Scripts);
    }

    [TestMethod]
    public void Build_Kinsoku_IsThatOfThePresentation()
    {
        var deck = new Deck();
        Assert.IsNull(Build(deck.Body).Kinsoku);

        deck.Presentation.Kinsoku = new KinsokuSettings { Language = "ja-JP", InvalidLineStartChars = "!", InvalidLineEndChars = "(" };

        Assert.AreEqual(new PowerSharp.Text.Unicode.KinsokuSet("ja-JP", "!", "("), Build(deck.Body).Kinsoku);
    }

    [TestMethod]
    public void Build_DoesNotChangeTheBody()
    {
        var deck = new Deck();
        deck.Body.Paragraphs[0].AppendField(FieldType.SlideNumber).CachedText = "x";
        deck.Body.MarkLayoutClean();

        _ = Build(deck.Body);

        Assert.IsFalse(deck.Body.IsLayoutDirty);
        Assert.AreEqual("x", deck.Body.Paragraphs[0].Text);
    }

    // With the effective values cached, a run costs its inline object and its place in the array: 48 + 8 bytes on a 64-bit runtime.
    [TestMethod]
    [DoNotParallelize]
    public void Build_ManyRuns_AllocatesLittlePerRun()
    {
        const int Runs = 1000;
        var deck = new Deck();
        Paragraph paragraph = deck.Body.Paragraphs[0];
        for (int i = 0; i < Runs; i++)
        {
            paragraph.AppendRun("word ").Properties.Bold = i % 2 == 0;
        }

        var builder = new TextLayoutInputBuilder();
        long start = GC.GetAllocatedBytesForCurrentThread();
        _ = builder.Build(deck.Body, s_rectangle);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = builder.Build(deck.Body, s_rectangle);
        double perRun = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)Runs;

        Console.WriteLine(FormattableString.Invariant($"Bytes per run: {perRun:F1}; the first time, with the effective values: {(before - start) / (double)Runs:F1}"));
        Assert.IsLessThan(80.0, perRun);
        Assert.HasCount(2, builder.Paints, "bold, and not bold like the paragraph end");
    }

    private static TextLayoutInput Build(TextBody body)
    {
        return new TextLayoutInputBuilder().Build(body, s_rectangle);
    }

    private static byte[] Bitmap(int width, int height)
    {
        int stride = ((width * 3) + 3) / 4 * 4;
        byte[] data = new byte[54 + (stride * height)];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(2), data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(28), 24);
        return data;
    }

    private sealed class HalfWidth : IInlineObjectMeasurer
    {
        public InlineObjectMetrics Measure(InlineItem item, EffectiveRunProperties surrounding)
        {
            float size = (float)surrounding.Size.ToPoints();
            return new InlineObjectMetrics(size / 2, size, 0);
        }
    }

    // A body placeholder on a slide, its layout and its master.
    private sealed class Deck
    {
        public Deck()
        {
            Presentation = new Presentation(new DeterministicIds(new Guid("5f0a4c1e-6a55-4d0f-8a55-0d3a5c1b7e21")));
            Presentation.EditDiagnostics = new DiagnosticsReporter(new CollectingDiagnosticsSink());
            Master = new SlideMaster(Presentation);
            Presentation.PageIds.AssignNewId(Master);
            Presentation.Masters.AttachLast(Master);
            var layout = new SlideLayout(Presentation);
            Presentation.PageIds.AssignNewId(layout);
            Master.Layouts.AttachLast(layout);
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
            Slide.Layout = layout;
            MasterShape = Add(Master);
            LayoutShape = Add(layout);
            Body = Add(Slide).TextBody!;
        }

        public Presentation Presentation { get; }

        public SlideMaster Master { get; }

        public Slide Slide { get; }

        public AutoShape MasterShape { get; }

        public AutoShape LayoutShape { get; }

        public TextBody Body { get; }

        private static AutoShape Add(SlideBase page)
        {
            var shape = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Body) };
            page.Shapes.Shapes.Add(shape);
            _ = shape.EnsureTextBody();
            return shape;
        }
    }
}
