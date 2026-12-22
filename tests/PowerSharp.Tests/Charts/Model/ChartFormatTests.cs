// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the format wrappers (T16.01.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-190")]
[Requirement("FR-CHM-191")]
[Requirement("FR-CHM-192")]
[Requirement("FR-CHM-193")]
public sealed class ChartFormatTests
{
    [TestMethod]
    public void Fill_AbsentIsNotNoFill()
    {
        ChartElementFormat format = NewChart().Format;
        Assert.IsNull(format.Fill);
        Assert.IsFalse(format.IsDeclared);

        format.Fill = Fill.None;

        Assert.AreEqual(Fill.None, format.Fill);
        Assert.IsTrue(format.IsDeclared);
    }

    [TestMethod]
    public void IsDeclared_EndsWithTheLastMember()
    {
        ChartElementFormat format = NewChart().Format;
        format.Fill = Fill.None;
        format.Line = new LineProperties { Fill = Fill.None };

        format.Fill = null;
        Assert.IsTrue(format.IsDeclared);
        format.Line = null;

        Assert.IsFalse(format.IsDeclared);
    }

    [TestMethod]
    public void EmptyElementOfAFile_IsDeclaredUntilAMemberIsSet()
    {
        ChartElementFormat format = NewChart().Format;
        format.LoadDeclared();
        Assert.IsTrue(format.IsDeclared);

        format.Fill = null;

        Assert.IsFalse(format.IsDeclared);
    }

    [TestMethod]
    public void CopyFromAndCopyTo_MoveOnlyTheFirstParagraph()
    {
        var body = new TextBody();
        body.SetText("one\ntwo");
        body.Paragraphs[0].Properties.Alignment = TextAlignment.Center;
        body.Paragraphs[0].Properties.DefaultRunProperties.Bold = true;
        body.Paragraphs[1].Properties.Alignment = TextAlignment.Right;
        ChartTextFormat format = NewChart().TextFormat;

        format.CopyFrom(body);

        Assert.AreEqual(TextAlignment.Center, format.Paragraph.Alignment);
        Assert.IsTrue(format.DefaultRun.Bold);
        format.DefaultRun.Bold = false;
        Assert.IsTrue(body.Paragraphs[0].Properties.DefaultRunProperties.Bold);

        format.Paragraph.Alignment = TextAlignment.Justify;
        format.CopyTo(body);

        Assert.AreEqual(TextAlignment.Justify, body.Paragraphs[0].Properties.Alignment);
        Assert.IsFalse(body.Paragraphs[0].Properties.DefaultRunProperties.Bold);
        Assert.AreEqual(TextAlignment.Right, body.Paragraphs[1].Properties.Alignment);
        Assert.AreEqual("one\ntwo", body.GetPlainText().ReplaceLineEndings("\n"));
    }
}
