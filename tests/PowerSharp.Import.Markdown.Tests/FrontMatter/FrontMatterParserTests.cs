// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown.FrontMatter;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.FrontMatter;

/// <summary>Tests of the front matter parser (T40.11.02, FR-ENH-062).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-062")]
public sealed class FrontMatterParserTests
{
    [TestMethod]
    public void Read_EachKeyWithPlainQuotedBooleanAndNumberScalars()
    {
        FrontMatterResult result = FrontMatterReader.Read("---\ntitle: \"A \\\"b\\\"\" # c\ntemplate: 'it''s'\ntheme: Office # c\nsize: 16\nfooter:\npaginate: true\n---\nbody\n");

        Assert.IsEmpty(result.Problems);
        Assert.AreEqual("A \"b\"", result.Values["title"]);
        Assert.AreEqual("it's", result.Values["template"]);
        Assert.AreEqual("Office", result.Values["theme"]);
        Assert.AreEqual(16.0, result.Values["size"]);
        Assert.AreEqual(string.Empty, result.Values["footer"]);
        Assert.AreEqual(true, result.Values["paginate"]);
        Assert.AreEqual("body\n", result.Body);
        Assert.AreEqual(9, result.BodyStartLine);
    }

    [TestMethod]
    public void Read_UnknownKeyIsAWarning()
    {
        FrontMatterResult result = FrontMatterReader.Read("---\nauthor: x\n---\n");

        Assert.AreEqual(2, result.Problems.Single().Line);
        Assert.IsFalse(result.Problems.Single().IsError);
        Assert.IsEmpty(result.Values);
    }

    [TestMethod]
    [DataRow("title: &a x")]
    [DataRow("title: *a")]
    [DataRow("title: !!str x")]
    [DataRow("title: [a]")]
    [DataRow("title: {a: 1}")]
    [DataRow("title: |")]
    [DataRow("--- second")]
    [DataRow("%YAML 1.2")]
    [DataRow("  nested: 1")]
    [DataRow("title: \"open")]
    public void Read_RejectsOtherYamlWithItsLine(string line)
    {
        FrontMatterResult result = FrontMatterReader.Read("---\n" + line + "\n---\n");

        Assert.AreEqual(2, result.Problems.Single().Line);
        Assert.IsTrue(result.Problems.Single().IsError);
        Assert.IsEmpty(result.Values);
    }

    [TestMethod]
    public void Read_WithoutClosingLineThereIsNoFrontMatter()
    {
        FrontMatterResult result = FrontMatterReader.Read("---\ntitle: x\n");

        Assert.IsEmpty(result.Values);
        Assert.AreEqual("---\ntitle: x\n", result.Body);
    }
}
