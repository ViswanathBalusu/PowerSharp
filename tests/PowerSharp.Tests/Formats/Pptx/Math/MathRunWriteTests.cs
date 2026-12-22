// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Omml.OmmlReadHarness;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>Writing of <c>m:r</c> and <c>m:ctrlPr</c> (T19.03.02, SR-MTH-050 to SR-MTH-054, FR-MTH-052).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-050")]
[Requirement("SR-MTH-051")]
[Requirement("SR-MTH-052")]
[Requirement("SR-MTH-054")]
[Requirement("FR-MTH-052")]
public sealed class MathRunWriteTests
{
    // A run that is made in code has the math font (FR-MTH-054).
    private const string Font = "<a:rPr><a:latin typeface=\"Cambria Math\"/></a:rPr>";

    [TestMethod]
    [DataRow("x", false)]
    [DataRow("", false)]
    [DataRow("a b", false)]
    [DataRow(" x", true)]
    [DataRow("x ", true)]
    [DataRow("a  b", true)]
    [DataRow("a\tb", true)]
    [DataRow("\u2003x", false)]
    public void WhiteSpaceThatAParserMayDrop_IsPreserved(string text, bool preserve)
    {
        string body = text.Length == 0 ? "/>" : ">" + text + "</m:t>";
        Assert.AreEqual("<m:r>" + Font + "<m:t" + (preserve ? " xml:space=\"preserve\"" : string.Empty) + body + "</m:r>", OmmlWriteHarness.Write(new MathRun(text)));
    }

    [TestMethod]
    public void NormalText_IsWrittenWithoutALetterStyle_BecauseTheSchemaHasOneOrTheOther()
    {
        Assert.AreEqual("<m:r><m:rPr><m:nor m:val=\"1\"/></m:rPr><m:t>x</m:t></m:r>", OmmlWriteHarness.RoundTrip("<m:r><m:rPr><m:nor/><m:scr m:val=\"roman\"/><m:sty m:val=\"p\"/></m:rPr><m:t>x</m:t></m:r>"));
        Assert.AreEqual("<m:r><m:rPr><m:sty m:val=\"p\"/></m:rPr><m:t>x</m:t></m:r>", OmmlWriteHarness.RoundTrip("<m:r><m:rPr><m:nor m:val=\"0\"/><m:sty m:val=\"p\"/></m:rPr><m:t>x</m:t></m:r>"));
        Assert.AreEqual("<m:r><m:rPr><m:nor m:val=\"0\"/></m:rPr><m:t>x</m:t></m:r>", OmmlWriteHarness.RoundTrip("<m:r><m:rPr><m:nor m:val=\"off\"/></m:rPr><m:t>x</m:t></m:r>"));
    }

    [TestMethod]
    public void TheFormattingOfARun_IsWrittenAsDrawingProperties()
    {
        var run = new MathRun("x", new RunProperties { Bold = true });

        Assert.AreEqual("<m:r><a:rPr b=\"1\"><a:latin typeface=\"Cambria Math\"/></a:rPr><m:t>x</m:t></m:r>", OmmlWriteHarness.Write(run));
    }

    [TestMethod]
    public void WordProperties_StayInTheControlProperties_BehindTheDrawingProperties()
    {
        const string Word = "<w:ins w:id=\"3\" w:author=\"A\"><w:rPr><w:b/></w:rPr></w:ins>";
        string xml = "<m:rad><m:radPr><m:ctrlPr><a:rPr b=\"1\"/>" + Word + "</m:ctrlPr></m:radPr><m:deg/>" + Arg("e", "x") + "</m:rad>";

        Assert.AreEqual(xml, OmmlWriteHarness.RoundTrip(xml));
    }

    [TestMethod]
    public void ControlPropertiesThatWereOnlyLookedAt_AreNotWritten()
    {
        var bar = new MathBar();
        _ = bar.ControlProperties;
        _ = bar.Base.ControlProperties;

        Assert.AreEqual("<m:bar><m:e/></m:bar>", OmmlWriteHarness.Write(bar));
    }
}
