// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.MathML;

/// <summary>Tests of the secure MathML reader (T19.10.01, FR-MTH-144, FR-MTH-232).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-232")]
public sealed class MathMLReaderTests
{
    private static string Code(string mathml)
    {
        return Assert.ThrowsExactly<MathParseException>(() => MathConverter.ParseMathML(mathml)).Code.Value;
    }

    [TestMethod]
    [DataRow("<!DOCTYPE math [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><math><mi>&x;</mi></math>")]
    [DataRow("<!DOCTYPE math [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;\">]><math><mi>&b;</mi></math>")]
    [DataRow("<!DOCTYPE math SYSTEM \"http://example.invalid/mathml.dtd\"><math/>")]
    [DataRow("<math><mi>&nosuchentity;</mi></math>")]
    [DataRow("<math><mi>x</math>")]
    [DataRow("<mathml/>")]
    [DataRow("")]
    public void DtdsExternalEntitiesUnknownNamesAndBrokenXml_AreRefused(string mathml)
    {
        Assert.AreEqual("PSA1903", Code(mathml));
    }

    [TestMethod]
    public void NamedCharactersOfTheW3CTable_AreResolved()
    {
        // U+03B1, U+2264, U+1D504 and the two code points of nvlt, from XML Entity Definitions for Characters.
        var zone = (MathZone)MathConverter.ParseMathML("<math><mi>&alpha;</mi><mo>&le;</mo><mi>&Afr;</mi><mo>&nvlt;</mo><mo>&lt;</mo></math>");

        Assert.AreEqual("\u03B1\u2264\U0001D504<\u20D2<", string.Concat(zone.Nodes.Cast<MathRun>().Select(static r => r.Text)));
    }

    [TestMethod]
    public void ReferencesInCommentsAndCData_AreLeftAlone()
    {
        var zone = (MathZone)MathConverter.ParseMathML("<math><!-- &nosuch; --><mtext><![CDATA[&alpha;]]></mtext></math>");

        Assert.AreEqual("&alpha;", ((MathRun)zone.Nodes[0]).Text);
    }

    [TestMethod]
    public void LengthAndDepth_AreLimited()
    {
        Assert.AreEqual("PSA1906", Assert.ThrowsExactly<MathParseException>(
            () => MathConverter.ParseMathML("<math></math>", new MathMLReadOptions(MaxLength: 5))).Code.Value);
        Assert.AreEqual("PSA1906", Code("<math>" + string.Concat(Enumerable.Repeat("<msqrt>", 70)) + string.Concat(Enumerable.Repeat("</msqrt>", 70)) + "</math>"));
        Assert.AreEqual("PSA1906", Code("<math>" + string.Concat(Enumerable.Repeat("<mrow>", 100_000))));
        string deep = string.Concat(Enumerable.Repeat("<munderover>", 40)) + "<mi>x</mi>"
            + string.Concat(Enumerable.Repeat("<mi>a</mi><mi>b</mi></munderover>", 40));
        Assert.AreEqual("PSA1906", Code("<math>" + deep + "</math>"));

        // Many scripted siblings are not nesting.
        string siblings = string.Concat(Enumerable.Repeat("<mmultiscripts><mi>x</mi><mi>a</mi><mi>b</mi></mmultiscripts>", 100));
        Assert.HasCount(100, ((MathZone)MathConverter.ParseMathML("<math>" + siblings + "</math>")).Nodes);
    }
}
