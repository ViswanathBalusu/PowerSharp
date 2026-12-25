// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.CodeAnalysis;
using PowerSharp.Generators.Emit;
using PowerSharp.Generators.Reading;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Generators.Tests;

/// <summary>The code that the generator writes (T40.29.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-240")]
[Requirement("FR-ENH-241")]
[Requirement("TR-ENH-012")]
public sealed class EmitterSnapshotTests
{
    [TestMethod]
    public void ATypicalTemplate()
    {
        Verify("Typical",
            TemplateFiles.Layout("Title Slide", "title", new("Title 1", "ctrTitle", 0), new("Subtitle 2", "subTitle", 1)),
            TemplateFiles.Layout("Title and Content", "obj", new("Title 1", "title", 0), new("Content Placeholder 2", "obj", 1)));
    }

    [TestMethod]
    public void EveryRoleOfAPlaceholder()
    {
        Verify("Roles", TemplateFiles.Layout(
            "All", "cust", new("Text", "body", 1), new("Photo", "pic", 2), new("Numbers", "tbl", 3), new("Trend", "chart", 4), new("Anything", "obj", 5), new("Film", "media", 6), new("Diagram", "dgm", 7)));
    }

    [TestMethod]
    public void NamesThatAreNoIdentifiers()
    {
        Verify("Names",
            TemplateFiles.Layout("3 columns", "cust", new("class", "body", 1), new("2nd \"text\" <b>", "body", 2), new("", "body", 3), new("Slide", "body", 4), new("\u00dcberschrift", "title", 0)),
            TemplateFiles.Layout("", "blank"),
            TemplateFiles.Layout("Same", "cust", new("Text", "body", 1), new("text", "body", 2), new("Same", "body", 3)),
            TemplateFiles.Layout("same", "cust"),
            TemplateFiles.Layout("Same", "cust"));
    }

    [TestMethod]
    [DataRow("Title and Content", "TitleAndContent")]
    [DataRow("16:9 wide", "_169Wide")]
    [DataRow("class", "Class")]
    [DataRow("a-b_c", "AB_c")]
    [DataRow("\u6807\u9898", "\u6807\u9898")]
    [DataRow("---", "Fallback")]
    [DataRow("e\u0301tat", "E\u0301tat")]
    public void ToIdentifier(string name, string expected)
    {
        Assert.AreEqual(expected, IdentifierSanitizer.ToIdentifier(name, "Fallback"));
    }

    [TestMethod]
    public void AKeyword_GetsAnAtSign()
    {
        Assert.AreEqual("@class", IdentifierSanitizer.ToIdentifier("class", "x", keepsCase: true));
    }

    // Compiles the code too, with every warning as an error.
    private static void Verify(string name, params LayoutInfo[] layouts)
    {
        using var host = new GeneratorHost();
        _ = host.Add("Contoso.potx", TemplateFiles.Package(layouts));
        _ = host.Compile("PS4021", "PS4022");
        GeneratedSourceResult source = Assert.ContainsSingle(host.Run().GeneratedSources);
        string text = source.SourceText.ToString();
        Assert.DoesNotContain("Reflection", text);
        Assert.DoesNotContain("typeof", text);
        Snapshot.Match(text, name);
    }
}
