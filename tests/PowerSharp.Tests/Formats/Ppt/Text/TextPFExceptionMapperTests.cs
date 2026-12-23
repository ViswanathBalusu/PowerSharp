// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>The paragraph formatting (T22.06.03, FR-PPT-097, SR-PPT-030, SR-PPT-031). The bytes are those of [MS-PPT] section 2.9.20.</summary>
[TestClass]
public sealed class TextPFExceptionMapperTests
{
    [TestMethod]
    public void Apply_NoMask_DeclaresNothing()
    {
        ParagraphProperties p = Map(new ByteWriter().U32(0));

        Assert.IsNull(p.Bullet);
        Assert.IsNull(p.Alignment);
        Assert.IsNull(p.MarginLeft);
        Assert.IsNull(p.TabStops);
        Assert.IsNull(p.RightToLeft);
    }

    [TestMethod]
    public void Apply_HasBullet_UsesTheInheritedCharacter()
    {
        Assert.AreEqual(new Bullet.Character("-"), Map(new ByteWriter().U32(1).U16(1), new TextLevelState(0, 0, false, '-')).Bullet);
        Assert.AreEqual(new Bullet.None(), Map(new ByteWriter().U32(1).U16(0), new TextLevelState(0, 0, true, '-')).Bullet);
    }

    [TestMethod]
    public void Apply_BulletChar_CountsWhereABulletIs()
    {
        Assert.AreEqual(new Bullet.Character("*"), Map(new ByteWriter().U32(0x81).U16(1, '*')).Bullet);
        Assert.AreEqual(new Bullet.Character("*"), Map(new ByteWriter().U32(0x80).U16('*'), new TextLevelState(0, 0, true, '-')).Bullet);
        Assert.IsNull(Map(new ByteWriter().U32(0x80).U16('*')).Bullet);
        Assert.AreEqual(new Bullet.Character("\u2022"), Map(new ByteWriter().U32(0x81).U16(1, 0xD800)).Bullet);
    }

    [TestMethod]
    public void Apply_BulletFont()
    {
        FontTable fonts = PptText.FontsOf("Alpha", "Beta");
        var font = (BulletTypeface.Explicit)Map(new ByteWriter().U32(0x12).U16(2, 1), fonts: fonts).BulletFont!;
        Assert.AreEqual("Beta", font.Font.Typeface);
        Assert.AreEqual(new BulletTypeface.FollowText(), Map(new ByteWriter().U32(0x12).U16(0, 1), fonts: fonts).BulletFont);
        Assert.IsNull(Map(new ByteWriter().U32(0x12).U16(2, 9), fonts: fonts).BulletFont);
    }

    [TestMethod]
    public void Apply_BulletColor()
    {
        Assert.AreEqual(
            new BulletColor.Explicit(ColorSpec.FromSrgb(1, 2, 3)), Map(new ByteWriter().U32(0x24).U16(4).U8(1, 2, 3, 0xFE)).BulletColor);
        Assert.AreEqual(
            new BulletColor.Explicit(ColorSpec.FromScheme(SchemeColor.Accent1)), Map(new ByteWriter().U32(0x24).U16(4).U8(0, 0, 0, 4)).BulletColor);
        Assert.AreEqual(new BulletColor.FollowText(), Map(new ByteWriter().U32(0x24).U16(0).U8(1, 2, 3, 0xFE)).BulletColor);
    }

    [TestMethod]
    public void Apply_BulletSize()
    {
        Assert.AreEqual(new BulletSize.Percent(new Ratio(150_000)), Map(new ByteWriter().U32(0x48).U16(8, 150)).BulletSize);
        Assert.AreEqual(new BulletSize.Percent(new Ratio(400_000)), Map(new ByteWriter().U32(0x48).U16(8, 500)).BulletSize);
        Assert.AreEqual(new BulletSize.Points(Length.FromPoints(12)), Map(new ByteWriter().U32(0x48).U16(8, -12)).BulletSize);
        Assert.AreEqual(new BulletSize.FollowText(), Map(new ByteWriter().U32(0x48).U16(0, 150)).BulletSize);
    }

    [TestMethod]
    [DataRow(0, TextAlignment.Left)]
    [DataRow(1, TextAlignment.Center)]
    [DataRow(2, TextAlignment.Right)]
    [DataRow(3, TextAlignment.Justify)]
    [DataRow(4, TextAlignment.Distributed)]
    [DataRow(5, TextAlignment.ThaiDistributed)]
    [DataRow(6, TextAlignment.JustifyLow)]
    public void Apply_Align(int value, TextAlignment expected)
    {
        Assert.AreEqual(expected, Map(new ByteWriter().U32(0x800).U16(value)).Alignment);
        Assert.IsNull(Map(new ByteWriter().U32(0x800).U16(7)).Alignment);
    }

    [TestMethod]
    public void Apply_Spacing_PercentAndPoints()
    {
        // PowerPoint: line spacing 30 points is -240, space before 7.5 points is -60 and half a line after is 50.
        ParagraphProperties p = Map(new ByteWriter().U32(0x7000).U16(-240, -60, 50));

        Assert.AreEqual(TextSpacing.FromPoints(Length.FromPoints(30)), p.LineSpacing);
        Assert.AreEqual(TextSpacing.FromPoints(Length.FromPoints(7.5)), p.SpaceBefore);
        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(50_000)), p.SpaceAfter);
        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(13_200_000)), Map(new ByteWriter().U32(0x1000).U16(32_767)).LineSpacing);
        Assert.AreEqual(Length.FromCentipoints(158_400), Map(new ByteWriter().U32(0x1000).U16(-32_768)).LineSpacing!.Value.Points);
    }

    [TestMethod]
    public void Apply_Margins_AreRelativeInTheModel()
    {
        // 432 and 288 units of 1587.5 EMU: PowerPoint writes marL="685800" indent="-228600".
        ParagraphProperties both = Map(new ByteWriter().U32(0x500).U16(432, 288));
        Assert.AreEqual(685_800, both.MarginLeft!.Value.Emu);
        Assert.AreEqual(-228_600, both.Indent!.Value.Emu);

        // Only one of them: the other one is inherited.
        ParagraphProperties left = Map(new ByteWriter().U32(0x100).U16(468), new TextLevelState(288, 288, false, '-'));
        Assert.AreEqual(742_950, left.MarginLeft!.Value.Emu);
        Assert.AreEqual(-285_750, left.Indent!.Value.Emu);
        ParagraphProperties indent = Map(new ByteWriter().U32(0x400).U16(0), new TextLevelState(144, 144, false, '-'));
        Assert.AreEqual(228_600, indent.MarginLeft!.Value.Emu);
        Assert.AreEqual(-228_600, indent.Indent!.Value.Emu);
    }

    [TestMethod]
    public void Apply_HostileMargins_StayInTheRangeOfTheModel()
    {
        ParagraphProperties p = Map(new ByteWriter().U32(0x500).U16(32_767, -32_768));

        Assert.AreEqual(51_206_400, p.MarginLeft!.Value.Emu);
        Assert.AreEqual(-51_206_400, p.Indent!.Value.Emu);
        Assert.AreEqual(0, Map(new ByteWriter().U32(0x100).U16(-5)).MarginLeft!.Value.Emu);
    }

    [TestMethod]
    public void Apply_Tabs()
    {
        // With a left margin of 144 the position 1200 is still 1905000 EMU (measured in PowerPoint).
        ParagraphProperties p = Map(new ByteWriter().U32(0x108100).U16(144, 576, 4, 1200, 0, 1300, 1, 1400, 2, 1500, 3));

        Assert.AreEqual(914_400, p.DefaultTabSize!.Value.Emu);
        PptText.AssertSequence(p.TabStops!.Select(static t => t.Alignment).ToArray(), TabAlignment.Left, TabAlignment.Center, TabAlignment.Right, TabAlignment.Decimal);
        Assert.AreEqual(1_905_000, p.TabStops![0].Position.Emu);
    }

    [TestMethod]
    [DataRow(0, FontAlignment.Baseline)]
    [DataRow(1, FontAlignment.Top)]
    [DataRow(2, FontAlignment.Center)]
    [DataRow(3, FontAlignment.Bottom)]
    public void Apply_FontAlign(int value, FontAlignment expected)
    {
        Assert.AreEqual(expected, Map(new ByteWriter().U32(0x10000).U16(value)).FontAlignment);
    }

    [TestMethod]
    public void Apply_WrapFlags()
    {
        ParagraphProperties charWrap = Map(new ByteWriter().U32(0x20000).U16(6));
        Assert.IsFalse(charWrap.EastAsianLineBreak);
        Assert.IsNull(charWrap.HangingPunctuation);
        Assert.IsNull(charWrap.LatinLineBreak);
        Assert.IsFalse(Map(new ByteWriter().U32(0x40000).U16(2)).LatinLineBreak);
        Assert.IsTrue(Map(new ByteWriter().U32(0x40000).U16(0)).LatinLineBreak);
        Assert.IsTrue(Map(new ByteWriter().U32(0x80000).U16(4)).HangingPunctuation);
        Assert.IsFalse(Map(new ByteWriter().U32(0x80000).U16(3)).HangingPunctuation);
    }

    [TestMethod]
    public void Apply_Direction()
    {
        Assert.IsTrue(Map(new ByteWriter().U32(0x200000).U16(1)).RightToLeft);
        Assert.IsFalse(Map(new ByteWriter().U32(0x200000).U16(0)).RightToLeft);
    }

    [TestMethod]
    public void Read_AllFields_ConsumesTheStructure()
    {
        byte[] data = new ByteWriter().U32(0x3FFDFF).U16(0, 8226, 1, 100).U8(0, 0, 0, 255).U16(0, 90, -80, 0, 144, 0, 576, 1, 1200, 0, 0, 7, 0).ToArray();
        var cursor = new TextAtomCursor(data);

        var value = TextPFException.Read(ref cursor);

        Assert.AreEqual(data.Length, cursor.Position);
        Assert.IsFalse(cursor.IsTruncated);
        Assert.AreEqual(-80, value.SpaceBefore);
        Assert.AreEqual(144, value.LeftMargin);
        Assert.AreEqual(7, value.WrapFlags);
    }

    private static ParagraphProperties Map(ByteWriter bytes, TextLevelState? state = null, PowerSharp.Formats.Ppt.Document.FontTable? fonts = null)
    {
        var cursor = new TextAtomCursor(bytes.ToArray());
        var value = TextPFException.Read(ref cursor);
        Assert.IsFalse(cursor.IsTruncated);
        Assert.AreEqual(0, cursor.Remaining);
        var target = new ParagraphProperties();
        TextLevelState level = state ?? TextLevelState.Initial;
        TextPFExceptionMapper.Apply(value, target, ref level, PptText.Context(out CollectingDiagnosticsSink sink, fonts));
        Assert.IsEmpty(sink.Diagnostics);
        return target;
    }
}
