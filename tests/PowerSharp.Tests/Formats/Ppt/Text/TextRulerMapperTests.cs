// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>Rulers and special information (T22.06.05, FR-PPT-102, FR-PPT-103).</summary>
[TestClass]
public sealed class TextRulerMapperTests
{
    [TestMethod]
    public void Apply_FiveLevels_AreListStyleMargins()
    {
        TextRuler ruler = TextRuler.Read(new ByteWriter()
            .U32(0x1FFF).U16(5, 576, 1, 800, 2).U16(100, 0, 200, 100, 300, 200, 400, 300, 500, 450).ToArray())!;
        var style = new ListStyle();

        TextRulerMapper.Apply(ruler, style, new TextStyleTable()[PptTextType.Other]);

        CollectionAssert.AreEqual(
            new long[] { 158_750, 317_500, 476_250, 635_000, 793_750 },
            Enumerable.Range(0, 5).Select(i => style.GetLevel(i)!.MarginLeft!.Value.Emu).ToArray());
        CollectionAssert.AreEqual(
            new long[] { -158_750, -158_750, -158_750, -158_750, -79_375 },
            Enumerable.Range(0, 5).Select(i => style.GetLevel(i)!.Indent!.Value.Emu).ToArray());
        Assert.AreEqual(1_270_000, style.GetLevel(4)!.TabStops!.Single().Position.Emu);
        Assert.AreEqual(914_400, style.GetLevel(0)!.DefaultTabSize!.Value.Emu);
    }

    [TestMethod]
    public void Apply_MarginWithoutIndent_KeepsTheInheritedFirstLine()
    {
        // A text box of PowerPoint: the ruler has only the margins 2 to 5; PowerPoint reads marL="742950" indent="-285750" for level 2.
        var styles = new TextStyleTable();
        for (int level = 0; level < 5; level++)
        {
            styles[PptTextType.Other][level] = new TextLevelState(288 * level, 288 * level, false, '\u2022');
        }

        var style = new ListStyle();
        TextRulerMapper.Apply(TextRuler.Read(new ByteWriter().U32(0xF0).U16(468, 720, 1008, 1296).ToArray())!, style, styles[PptTextType.Other]);

        Assert.IsNull(style.GetLevel(0));
        Assert.AreEqual(742_950, style.GetLevel(1)!.MarginLeft!.Value.Emu);
        Assert.AreEqual(-285_750, style.GetLevel(1)!.Indent!.Value.Emu);
        Assert.AreEqual(2_057_400, style.GetLevel(4)!.MarginLeft!.Value.Emu);
        Assert.AreEqual(-228_600, style.GetLevel(4)!.Indent!.Value.Emu);
    }

    [TestMethod]
    public void Read_CutRuler_IsNoRuler()
    {
        Assert.IsNull(TextRuler.Read(new ByteWriter().U32(0x1FFF).U16(5, 576, 9999, 1, 1).ToArray()));
    }

    [TestMethod]
    public void Fill_SpecialInfo_MapsLanguagesAndErrors()
    {
        byte[] info = new ByteWriter()
            .U32(2).U32(7).U16(1, 0x0407, 0x0411)
            .U32(1).U32(2).U16(0xFADE)
            .U32(1).U32(2).U16(0x0400)
            .U32(1).U32(0x60).U16(1).U32(0x3).ToArray();
        var text = new PptText(PptText.Header(4), PptText.Bytes("aabcd"), PptRecords.Atom(PptText.SpecialInfoType, info));

        RunProperties[] runs = [.. text.Fill().Paragraphs.Single().Runs.Select(static r => r.Properties)];

        Assert.HasCount(4, runs);
        Assert.AreEqual("de-DE", runs[0].Language);
        Assert.AreEqual("ja-JP", runs[0].AlternateLanguage);
        Assert.IsTrue(runs[0].SpellingError);
        Assert.AreEqual("x-lcid-fade", runs[1].Language);
        Assert.IsTrue(runs[2].NoProof);
        Assert.IsNull(runs[2].Language);
        PreservedPayload kept = runs[3].Preserved.Single();
        Assert.AreEqual("TextSIException", kept.LocalName);
        CollectionAssert.AreEqual(new ByteWriter().U32(0x60).U16(1).U32(3).ToArray(), kept.Data.ToArray());
    }
}
