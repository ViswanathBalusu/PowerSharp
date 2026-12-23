// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>Master styles by text type (T22.07.01, FR-PPT-110, FR-PPT-041).</summary>
[TestClass]
public sealed class TextMasterStyleMapperTests
{
    private const ushort MasterStyle = 0x0FA3;

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void Load_EachType_HasItsTarget(int type)
    {
        var deck = new PptDeck(PptRecords.Atom(MasterStyle, new ByteWriter().U16(1).U32(0).U32(0x20000).U16(33).ToArray(), (ushort)type));

        using Presentation presentation = deck.Load();

        MasterTextStyles styles = presentation.Masters[0].TextStyles;
        ListStyle[] targets = [styles.Title, styles.Body, styles.Other];
        for (int i = 0; i < targets.Length; i++)
        {
            Assert.AreEqual(i == (type == 4 ? 2 : type), targets[i].GetLevel(0)?.DefaultRunProperties.Size == Length.FromPoints(33));
        }
    }

    [TestMethod]
    public void Apply_Levels_HoldDifferencesFromTheLevelInFront()
    {
        // Level 1: bold, 32 points, margin 216, indent 0. Level 2: margin 468, indent 180. Level 3: 24 points.
        byte[] data = new ByteWriter().U16(3)
            .U32(0x500).U16(216, 0).U32(0x20001).U16(1, 32)
            .U32(0x500).U16(468, 180).U32(0)
            .U32(0).U32(0x20000).U16(24).ToArray();
        var style = new ListStyle();
        var table = new TextStyleTable();

        TextMasterStyleMapper.Apply(TextMasterStyleMapper.Read(data, PptTextType.Body), PptTextType.Body, style, table, PptText.Context(out _));

        Assert.AreEqual(342_900, style.GetLevel(0)!.MarginLeft!.Value.Emu);
        Assert.AreEqual(-342_900, style.GetLevel(0)!.Indent!.Value.Emu);
        Assert.AreEqual(742_950, style.GetLevel(1)!.MarginLeft!.Value.Emu);
        Assert.AreEqual(-457_200, style.GetLevel(1)!.Indent!.Value.Emu);
        Assert.IsTrue(style.GetLevel(1)!.DefaultRunProperties.Bold);
        Assert.AreEqual(Length.FromPoints(32), style.GetLevel(1)!.DefaultRunProperties.Size);
        Assert.AreEqual(Length.FromPoints(24), style.GetLevel(2)!.DefaultRunProperties.Size);
        Assert.AreEqual(742_950, style.GetLevel(2)!.MarginLeft!.Value.Emu);
        Assert.IsNull(style.GetLevel(3));
        Assert.AreEqual(table[PptTextType.Body][2], table[PptTextType.Body][4]);
    }

    [TestMethod]
    public void Read_HostileCounts_StopAtTheData()
    {
        Assert.IsEmpty(TextMasterStyleMapper.Read([], PptTextType.Body));
        Assert.HasCount(1, TextMasterStyleMapper.Read(new ByteWriter().U16(0xFFFF).U32(0).U32(0).U16(1).ToArray(), PptTextType.Body));
        Assert.IsEmpty(TextMasterStyleMapper.Read(new ByteWriter().U16(1).U16(77).U32(0).U32(0).ToArray(), PptTextType.CenterBody));
    }

    [TestMethod]
    public void Load_Environment_IsTheDefaultTextStyle()
    {
        // Other text has 18 points; the default formatting sets 14 points on every level and the language, the default ruler a tab size.
        byte[] environment = PptRecords.Container(
            0x03F2,
            0,
            PptRecords.Atom(0x0FA4, new ByteWriter().U32(0x20000).U16(14).ToArray()),
            PptRecords.Atom(0x0FA5, new ByteWriter().U16(0).U32(0x20000).U16(0).ToArray()),
            PptRecords.Atom(0x0FA9, new ByteWriter().U32(2).U16(0x0407).ToArray()),
            PptRecords.Atom(0x0FAB, new ByteWriter().U32(1).U16(500).ToArray()),
            PptRecords.Atom(MasterStyle, new ByteWriter().U16(1).U32(0x800).U16(2).U32(0x20000).U16(18).ToArray(), 4));
        var deck = new PptDeck();
        deck.DocumentRecords.Add(environment);

        using Presentation presentation = deck.Load();

        ParagraphProperties first = presentation.DefaultTextStyle.GetLevel(0)!;
        Assert.AreEqual(TextAlignment.Right, first.Alignment);
        Assert.AreEqual(Length.FromPoints(14), first.DefaultRunProperties.Size);
        Assert.AreEqual("de-DE", first.DefaultRunProperties.Language);
        Assert.IsFalse(first.EastAsianLineBreak);
        Assert.AreEqual(793_750, first.DefaultTabSize!.Value.Emu);
        Assert.AreEqual(Length.FromPoints(14), presentation.DefaultTextStyle.GetLevel(4)!.DefaultRunProperties.Size);
    }

    [TestMethod]
    public void Load_HalfBodies_DeclareTheirStyleOnTheLayout()
    {
        byte[] half = PptRecords.Atom(MasterStyle, new ByteWriter().U16(1).U16(0).U32(0).U32(0x20000).U16(26).ToArray(), 7);
        var deck = new PptDeck(half);
        deck.AddSlide(256, PptDeck.SlideAtom(8, PptDeck.MasterId, 7, PptDeck.Title, PptDeck.Body, PptDeck.Body));

        using Presentation presentation = deck.Load();

        AutoShape[] bodies = [.. presentation.Slides[0].Layout!.Shapes.Shapes.OfType<AutoShape>().Where(static s => s.Placeholder?.Size == PlaceholderSize.Half)];
        Assert.HasCount(2, bodies);
        Assert.IsTrue(bodies.All(static b => b.TextBody!.ListStyle.GetLevel(0)!.DefaultRunProperties.Size == Length.FromPoints(26)));
    }

    [TestMethod]
    public void Load_PlaceholderWithoutLayoutCounterpart_DeclaresTheStyleOfItsType()
    {
        // The subtitle style of the master is centered; the slide has the blank layout.
        byte[] centered = PptRecords.Atom(MasterStyle, new ByteWriter().U16(1).U16(0).U32(0x800).U16(1).U32(0).ToArray(), 5);
        var deck = new PptDeck(centered);
        deck.AddSlide(
            256,
            PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7),
            null,
            PptDeck.Drawing(PptDeck.Shape(2050, 0, 0, 500, 500, PptDeck.SlideSubTitle, -1, 0, [PptText.Header(5), PptText.Bytes("Sub")])));

        using Presentation presentation = deck.Load();

        TextBody body = ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!;
        Assert.AreEqual(TextAlignment.Center, body.ListStyle.GetLevel(0)!.Alignment);
        Assert.AreEqual(TextAlignment.Center, body.Paragraphs[0].GetEffective().Alignment);
    }

    [TestMethod]
    [DataRow("ppt-basic-legacy")]
    [DataRow("ppt-text-legacy")]
    public void Load_RealDeck_HasTheEffectiveValuesOfThePowerPointConversion(string name)
    {
        using Presentation actual = PptCorpus.Load(name);
        using Presentation expected = PptCorpus.Load(name + "-converted");

        int runs = Compare(expected.Masters[0], actual.Masters[0]);
        Assert.HasCount(expected.Slides.Count, actual.Slides);
        for (int i = 0; i < expected.Slides.Count; i++)
        {
            runs += Compare(expected.Slides[i], actual.Slides[i]);
        }

        Assert.IsGreaterThan(10, runs);
    }

    private static int Compare(SlideBase expected, SlideBase actual)
    {
        Paragraph[] left = Paragraphs(expected);
        Paragraph[] right = Paragraphs(actual);
        Assert.HasCount(left.Length, right);
        int runs = 0;
        for (int i = 0; i < left.Length; i++)
        {
            string where = $"paragraph {i} of slide {(expected as Slide)?.Number}";
            EffectiveParagraphProperties a = left[i].GetEffective();
            EffectiveParagraphProperties b = right[i].GetEffective();
            Assert.AreEqual(left[i].Level, right[i].Level, where);
            Assert.AreEqual(
                (a.Alignment, a.MarginLeft, a.Indent, a.LineSpacing, a.SpaceBefore, a.SpaceAfter, a.Bullet.Kind, a.Bullet.Character),
                (b.Alignment, b.MarginLeft, b.Indent, b.LineSpacing, b.SpaceBefore, b.SpaceAfter, b.Bullet.Kind, b.Bullet.Character),
                where);
            Run[] expectedRuns = [.. left[i].Items.OfType<Run>()];
            Run[] actualRuns = [.. right[i].Items.OfType<Run>()];
            Assert.HasCount(expectedRuns.Length, actualRuns, where);
            for (int j = 0; j < expectedRuns.Length; j++, runs++)
            {
                EffectiveRunProperties c = expectedRuns[j].GetEffective();
                EffectiveRunProperties d = actualRuns[j].GetEffective();
                Assert.AreEqual(expectedRuns[j].Text, actualRuns[j].Text, where);
                Assert.AreEqual(
                    (c.Size, c.Bold, c.Italic, c.Underline, c.Baseline, c.Latin.Typeface, c.Language),
                    (d.Size, d.Bold, d.Italic, d.Underline, d.Baseline, d.Latin.Typeface, d.Language),
                    where + ", run " + j);
            }
        }

        return runs;
    }

    private static Paragraph[] Paragraphs(SlideBase page)
    {
        return [.. page.Shapes.Descendants().OfType<ITextBodyOwner>().Where(static o => o.TextBody is not null).SelectMany(static o => o.TextBody!.Paragraphs)];
    }

    [TestMethod]
    public void Apply9And10_ExtendTheStyle()
    {
        var style = new ListStyle();
        var table = new TextStyleTable();
        table[PptTextType.Body][0] = new TextLevelState(0, 0, true, '-');

        // Level 1: numbered with scheme 3 (arabic with a period) from 5; level 2 has no bullet.
        TextMasterStyleMapper.Apply9(
            new ByteWriter().U16(2).U32(0x3000000).U16(1, 3, 5).U32(0).U32(0x3000000).U16(1, 3, 5).U32(0).ToArray(), PptTextType.Body, style, table, null);
        TextMasterStyleMapper.Apply10(new ByteWriter().U16(1).U32(0x3000000).U16(0, 1).ToArray(), style, PptText.Context(out _, PptText.FontsOf10("East", "Complex")));

        Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 5), style.GetLevel(0)!.Bullet);
        Assert.IsNull(style.GetLevel(1)?.Bullet);
        Assert.AreEqual("East", style.GetLevel(0)!.DefaultRunProperties.EastAsian!.Typeface);
        Assert.AreEqual("Complex", style.GetLevel(0)!.DefaultRunProperties.ComplexScript!.Typeface);
    }
}
