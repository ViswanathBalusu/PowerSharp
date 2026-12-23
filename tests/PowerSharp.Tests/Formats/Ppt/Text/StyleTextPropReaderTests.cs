// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>The splitting of style runs (T22.06.02, FR-PPT-094 to FR-PPT-096, FR-PPT-101).</summary>
[TestClass]
public sealed class StyleTextPropReaderTests
{
    [TestMethod]
    public void Read_ExactCounts_CoverTheTextAndItsTerminator()
    {
        // "ab\rcd": two paragraphs of 3 characters each with the terminator, three character runs.
        byte[] data = new ByteWriter()
            .U32(3).U16(0).U32(0).U32(3).U16(2).U32(0x800).U16(1)
            .U32(1).U32(1).U16(1).U32(4).U32(0).U32(1).U32(0x20000).U16(12).ToArray();

        TextStyleRuns runs = StyleTextPropReader.Read(data, 5);

        Assert.IsFalse(runs.IsRepaired);
        PptText.AssertSequence(runs.Paragraphs.Select(static r => r.End).ToArray(), 3, 6);
        PptText.AssertSequence(runs.Paragraphs.Select(static r => r.IndentLevel).ToArray(), 0, 2);
        PptText.AssertSequence(runs.Characters.Select(static r => r.End).ToArray(), 1, 5, 6);
        Assert.AreEqual(1, runs.Paragraphs[1].Properties.Alignment);
        Assert.AreEqual(12, runs.Characters[2].Properties.FontSize);
    }

    [TestMethod]
    public void Read_ShortCounts_ExtendTheLastRun()
    {
        byte[] data = new ByteWriter().U32(6).U16(0).U32(0).U32(2).U32(1).U16(1).ToArray();

        TextStyleRuns runs = StyleTextPropReader.Read(data, 5);

        Assert.IsTrue(runs.IsRepaired);
        Assert.HasCount(1, runs.Characters);
        Assert.AreEqual(6, runs.Characters[0].End);
        Assert.IsTrue(runs.Characters[0].Properties.GetStyle(CFMasks.Bold));
    }

    [TestMethod]
    public void Read_LongCounts_AreCutAtTheEnd()
    {
        byte[] data = new ByteWriter().U32(uint.MaxValue).U16(9).U32(0).U32(600).U32(1).U16(1).ToArray();

        TextStyleRuns runs = StyleTextPropReader.Read(data, 5);

        Assert.IsTrue(runs.IsRepaired);
        Assert.AreEqual(6, runs.Paragraphs.Single().End);
        Assert.AreEqual(4, runs.Paragraphs.Single().IndentLevel);
        Assert.AreEqual(6, runs.Characters.Single().End);
    }

    [TestMethod]
    public void Read_WithoutAtom_IsOneRunWithoutFormatting()
    {
        TextStyleRuns runs = StyleTextPropReader.Read([], 0);

        Assert.IsFalse(runs.IsRepaired);
        Assert.AreEqual(new TextParagraphRun(1, 0, default), runs.Paragraphs.Single());
        Assert.AreEqual(new TextCharacterRun(1, default), runs.Characters.Single());
    }

    [TestMethod]
    public void Read_AnyCutOfTheData_StillCovers()
    {
        byte[] data = new ByteWriter()
            .U32(3).U16(0).U32(0x3FFDFF).U16(15, 8226, 0, 100).U8(1, 2, 3, 254).U16(0, 100, 0, 0, 0, 0, 576, 1, 10, 0, 0, 7, 0)
            .U32(3).U16(2).U32(0)
            .U32(6).U32(0xEFFFFF).U16(0, 0, 0, 0, 0, 18).U8(1, 2, 3, 254).U16(0).ToArray();
        for (int length = 0; length <= data.Length; length++)
        {
            TextStyleRuns runs = StyleTextPropReader.Read(System.MemoryExtensions.AsSpan(data, 0, length), 5);
            Assert.AreEqual(6, runs.Paragraphs[^1].End);
            Assert.AreEqual(6, runs.Characters[^1].End);
            Assert.AreEqual(length != 0 && length != data.Length, runs.IsRepaired, length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void ReadMasterLevels_GivesTheLevels()
    {
        byte[] data = new ByteWriter().U32(4).U16(0).U32(3).U16(1).ToArray();

        TextStyleRuns runs = StyleTextPropReader.ReadMasterLevels(data, 6);

        Assert.IsFalse(runs.IsRepaired);
        PptText.AssertSequence(runs.Paragraphs.Select(static r => r.IndentLevel).ToArray(), 0, 1);
    }

    [TestMethod]
    public void Fill_ShortCounts_ReportPS2207()
    {
        var text = new PptText(
            PptText.Header(4),
            PptText.Bytes("abc"),
            PptRecords.Atom(PptText.StyleType, new ByteWriter().U32(4).U16(0).U32(0).U32(1).U32(2).U16(2).ToArray()));

        TextBody body = text.Fill();

        CollectionAssert.Contains(text.Codes, "PS2207");
        Assert.IsTrue(body.Paragraphs.Single().Runs.Single().Properties.Italic);
    }

    [TestMethod]
    public void Fill_MasterLevels_BecomeParagraphLevels()
    {
        var text = new PptText(
            PptText.Header(1),
            PptText.Bytes("a\rb"),
            PptRecords.Atom(PptText.MasterLevelsType, new ByteWriter().U32(2).U16(0).U32(2).U16(3).ToArray()));

        TextBody body = text.Fill();

        PptText.AssertSequence(body.Paragraphs.Select(static p => p.Level).ToArray(), 0, 3);
        Assert.IsEmpty(text.Codes);
    }
}
