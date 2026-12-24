// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="PptTextWriter"/> and <see cref="StyleTextPropWriter"/> (T22.19.04, FR-PPT-319, FR-PPT-400): 30 texts are read back with equal effective formatting, the
/// text atom follows the characters, runs state only what differs, and placeholders have their text in the client text box.
/// </summary>
[TestClass]
public sealed class TextWriterTests
{
    private static readonly Rect2D s_frame = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(3));

    private static readonly Dictionary<string, Action<TextBody>> s_fixtures = new()
    {
        ["one run"] = static body => Add(body, "One run"),
        ["two paragraphs"] = static body => { Add(body, "First"); Add(body, "Second"); },
        ["empty paragraph"] = static body => { Add(body, "First"); _ = body.AddParagraph(); Add(body, "Third"); },
        ["line break"] = static body => { Paragraph p = Add(body, "Before"); _ = p.AppendLineBreak(); _ = p.AppendRun("after"); },
        ["accents"] = static body => Add(body, "Caf\u00e9 na\u00efve \u00fcber"),
        ["greek"] = static body => Add(body, "\u0391\u03b2\u03b3 greek"),
        ["surrogates"] = static body => Add(body, "Clef \ud834\udd1e end"),
        ["bold"] = static body => Run(Add(body, "Plain "), "bold", static r => r.Bold = true),
        ["italic"] = static body => Run(Add(body, "Plain "), "italic", static r => r.Italic = true),
        ["underline"] = static body => Run(Add(body, "Plain "), "underline", static r => r.Underline = TextUnderline.Single),
        ["size"] = static body => Run(Add(body, "Plain "), "large", static r => r.Size = Length.FromPoints(40)),
        ["rgb color"] = static body => Run(Add(body, "Plain "), "red", static r => r.Fill = new SolidFill(ColorSpec.FromSrgb(200, 10, 20))),
        ["scheme color"] = static body => Run(Add(body, "Plain "), "accent", static r => r.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent1))),
        ["superscript"] = static body => Run(Add(body, "x"), "2", static r => r.Baseline = Ratio.FromPercent(30)),
        ["subscript"] = static body => Run(Add(body, "H"), "2", static r => r.Baseline = Ratio.FromPercent(-25)),
        ["font"] = static body => Run(Add(body, "Plain "), "Verdana", static r => r.Latin = new TextFont("Verdana")),
        ["everything"] = static body => Run(Add(body, "Plain "), "all", static r =>
        {
            (r.Bold, r.Italic, r.Underline, r.Size, r.Latin) = (true, true, TextUnderline.Single, Length.FromPoints(33), new TextFont("Georgia"));
            r.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));
        }),
        ["centered"] = static body => Add(body, "Center", static p => p.Alignment = TextAlignment.Center),
        ["right"] = static body => Add(body, "Right", static p => p.Alignment = TextAlignment.Right),
        ["justified"] = static body => Add(body, "Justified", static p => p.Alignment = TextAlignment.Justify),
        ["line spacing percent"] = static body => Add(body, "Wide", static p => p.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(150))),
        ["line spacing points"] = static body => Add(body, "Exact", static p => p.LineSpacing = TextSpacing.FromPoints(Length.FromPoints(30))),
        ["space before and after"] = static body => Add(body, "Space", static p => (p.SpaceBefore, p.SpaceAfter) = (TextSpacing.FromPoints(Length.FromPoints(6)), TextSpacing.FromPoints(Length.FromPoints(12)))),
        ["levels"] = static body => { Add(body, "Zero"); Add(body, "One", static p => p.Level = 1); Add(body, "Four", static p => p.Level = 4); },
        ["character bullet"] = static body => Add(body, "Dash", static p => (p.Bullet, p.BulletFont, p.MarginLeft, p.Indent) =
            (new Bullet.Character("-"), new BulletTypeface.Explicit(new TextFont("Arial")), Length.FromInches(0.5), Length.FromInches(-0.25))),
        ["no bullet"] = static body => { Add(body, "None", static p => p.Bullet = new Bullet.None()); Add(body, "As inherited"); },
        ["numbers"] = static body =>
        {
            Add(body, "Three", static p => p.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3));
            Add(body, "Four", static p => p.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3));
            Add(body, "Roman", static p => p.Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanLcPeriod));
        },
        ["tab stops"] = static body => Add(body, "A\tB", static p =>
        {
            p.AddTabStop(new TabStop(Length.FromInches(2), TabAlignment.Right));
            p.AddTabStop(new TabStop(Length.FromInches(4), TabAlignment.Decimal));
        }),
        ["right to left"] = static body => Add(body, "\u05e9\u05dc\u05d5\u05dd", static p => (p.RightToLeft, p.Alignment) = (true, TextAlignment.Right)),
        ["slide number"] = static body => _ = Add(body, "Slide ").AppendField(FieldType.SlideNumber),
    };

    public static IEnumerable<object[]> Fixtures => s_fixtures.Keys.Select(static name => new object[] { name });

    private static Paragraph Add(TextBody body, string text, Action<ParagraphProperties>? format = null)
    {
        // A new body has an empty paragraph. The margins and tabs of a level are those of its first paragraph, so the text must not come behind an empty one.
        Paragraph paragraph = body.Paragraphs is [{ Items.Count: 0 } first] ? first : body.AddParagraph();
        _ = paragraph.AppendRun(text);
        format?.Invoke(paragraph.Properties);
        return paragraph;
    }

    private static void Run(Paragraph paragraph, string text, Action<RunProperties> format)
    {
        format(paragraph.AppendRun(text).Properties);
        _ = paragraph.AppendRun(" and more");
    }

    private static TextBody GetBody(Presentation presentation, bool inPlaceholder)
    {
        SlideLayout layout = presentation.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutType.SingleObject);
        Slide slide = presentation.Slides.Add(layout);
        AutoShape shape = inPlaceholder
            ? slide.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder is { Type: PlaceholderType.Object or PlaceholderType.Body })
            : slide.Shapes.Shapes.AddTextBox(s_frame);
        return shape.TextBody!;
    }

    private static WrittenPpt WriteText(string text)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(s_frame, text);
        return WrittenPpt.Write(presentation);
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void Write_Text_ReadsBackWithEqualFormatting(string name)
    {
        foreach (bool inPlaceholder in (bool[])[false, true])
        {
            foreach (bool roundTrip in (bool[])[true, false])
            {
                using var presentation = Presentation.Create();
                s_fixtures[name](GetBody(presentation, inPlaceholder));
                string[] expected = TextSnapshot.Of(presentation);
                Assert.IsGreaterThan(2, expected.Length);

                var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = roundTrip });

                CollectionAssert.AreEqual(expected, TextSnapshot.Of(written.Presentation), string.Join('\n', TextSnapshot.Of(written.Presentation)));
            }
        }
    }

    [TestMethod]
    public void Fixtures_AreThirty()
    {
        Assert.HasCount(30, s_fixtures);
    }

    [TestMethod]
    [DataRow("Plain \u00ff", false)]
    [DataRow("Dash \u2013", true)]
    [DataRow("Euro \u20ac", true)]
    public void Write_Text_TheAtomFollowsTheCharacters(string text, bool isWide)
    {
        WrittenRecord slide = WriteText(text).Slides[^1];

        // Only the text box has text: the placeholders of the slide are empty.
        Assert.AreEqual(isWide, slide.Has(RecordType.TextCharsAtom));
        Assert.AreEqual(!isWide, slide.Has(RecordType.TextBytesAtom));
    }

    [TestMethod]
    public void Write_TextAsInherited_StatesNoFormatting()
    {
        WrittenRecord slide = WriteText("As inherited").Slides[^1];

        Assert.IsFalse(slide.Has(RecordType.StyleTextPropAtom));
        Assert.IsFalse(slide.Has(RecordType.TextRulerAtom));
    }

    [TestMethod]
    public void Write_OneBoldRun_StatesOnlyTheBoldFlag()
    {
        using var presentation = Presentation.Create();
        AutoShape box = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(s_frame, "ab");
        box.TextBody!.Paragraphs[0].AppendRun("cd").Properties.Bold = true;

        byte[] style = WrittenPpt.Write(presentation).Slides[^1].All.First(static record => record.Type == RecordType.StyleTextPropAtom).Body;

        // A paragraph run of five characters without a value; a run of two without a value; a run of three, the end of the text included, with the bold flag and its mask.
        byte[] expected =
        [
            5, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            2, 0, 0, 0, 0, 0, 0, 0,
            3, 0, 0, 0, 1, 0, 0, 0, 1, 0,
        ];
        CollectionAssert.AreEqual(expected, style, Convert.ToHexString(style));
    }

    [TestMethod]
    public void Write_PlaceholderText_IsInTheClientTextBox()
    {
        using var presentation = Presentation.Create();
        _ = Add(GetBody(presentation, inPlaceholder: true), "Body text");

        var written = WrittenPpt.Write(presentation);

        WrittenRecord list = written.Document[RecordType.SlideListWithText, 0];
        WrittenRecord.AreEqual(list.ChildTypes, RecordType.SlidePersistAtom);
        Assert.AreEqual(0u, list[RecordType.SlidePersistAtom].Number(8));
        Assert.IsFalse(written.Records.Any(static record => record.Has(RecordType.OutlineTextRefAtom)));
        WrittenRecord shape = written.Slides[^1].All.First(static record => record.Type == RecordType.OfficeArtSpContainer && record.Has(RecordType.TextBytesAtom));
        Assert.IsTrue(shape.Has(RecordType.PlaceholderAtom));
        WrittenRecord.AreEqual(shape[RecordType.OfficeArtClientTextbox].ChildTypes.Take(2), RecordType.TextHeaderAtom, RecordType.TextBytesAtom);
    }

    [TestMethod]
    public void Write_ParagraphsOfALevelWithOtherMargins_TakeThoseOfTheFirst()
    {
        using var presentation = Presentation.Create();
        TextBody body = GetBody(presentation, inPlaceholder: false);
        _ = Add(body, "First", static p => p.MarginLeft = Length.FromInches(1));
        _ = Add(body, "Second", static p => p.MarginLeft = Length.FromInches(2));

        AutoShape read = Read(new PptSaveOptions { WriteRoundTripRecords = false });

        // The ruler of a text has one margin per level.
        Assert.AreEqual(Length.FromInches(1), read.TextBody!.Paragraphs[0].GetEffective().MarginLeft);
        Assert.AreEqual(Length.FromInches(1), read.TextBody.Paragraphs[1].GetEffective().MarginLeft);

        // The DrawingML of the shape has both.
        Assert.AreEqual(Length.FromInches(2), Read(new PptSaveOptions()).TextBody!.Paragraphs[1].GetEffective().MarginLeft);

        AutoShape Read(PptSaveOptions options)
        {
            return WrittenPpt.Write(presentation, options).Presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Placeholder is null);
        }
    }

    [TestMethod]
    [DataRow("ppt-basic")]
    [DataRow("ppt-review")]
    [DataRow("ppt-animation")]
    public void Write_DeckOfPowerPoint_ReadsBackEqualText(string name)
    {
        using Presentation presentation = PptCorpus.Load(name);
        RemoveLinks(presentation);

        var written = WrittenPpt.Write(presentation);

        string[] expected = TextSnapshot.Of(presentation);
        string[] actual = TextSnapshot.Of(written.Presentation);
        Assert.HasCount(expected.Length, actual);
        int different = expected.Zip(actual).Count(static pair => pair.First != pair.Second);

        // One paragraph of ppt-basic has another indent than the first paragraph of its level. The ruler of a text has one indent per level, but the DrawingML of the shape has both.
        Assert.AreEqual(0, different);
    }

    // The look of a link comes from the action records of the run, which a later story writes.
    private static void RemoveLinks(Presentation presentation)
    {
        foreach (Run run in presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes.OfType<AutoShape>())
            .SelectMany(static shape => shape.TextBody?.Paragraphs ?? []).SelectMany(static paragraph => paragraph.Items.OfType<Run>()))
        {
            run.Properties.ClickHyperlink = null;
            run.Properties.HoverHyperlink = null;
        }
    }
}
