// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Binding;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Binding;

/// <summary>Finding tags across the runs of a paragraph (T40.07.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-051")]
public sealed class TokenScannerTests
{
    private static Paragraph Of(params string[] runs)
    {
        var paragraph = new Paragraph();
        foreach (string run in runs)
        {
            _ = paragraph.AppendRun(run);
        }

        return paragraph;
    }

    private static string Places(Paragraph paragraph)
    {
        return string.Join(' ', ParagraphTokenScanner.Scan(paragraph)!.Tokens.Select(static token =>
            FormattableString.Invariant($"{token.Node}@{token.Start.Item}.{token.Start.Offset}-{token.End.Item}.{token.End.Offset}")));
    }

    [TestMethod]
    public void ATagInOneRun_HasItsPlaceThere()
    {
        Assert.AreEqual("{{name}}@0.6-0.14", Places(Of("Hello {{name}}!")));
    }

    [TestMethod]
    public void ATagSplitAcrossThreeRuns_StartsInTheFirstAndEndsInTheLast()
    {
        Assert.AreEqual("{{customer.name}}@0.5-2.6", Places(Of("Dear {", "{customer.", "name}}", ",")));
    }

    [TestMethod]
    public void AdjacentTags_ShareNoCharacter()
    {
        Assert.AreEqual("{{a}}@0.0-0.5 {{b}}@0.5-1.4", Places(Of("{{a}}{", "{b}}")));
    }

    [TestMethod]
    public void ATagBesideAField_DoesNotReachIntoIt()
    {
        Paragraph paragraph = Of("{{a}}");
        paragraph.InsertItem(1, new TextField(FieldType.SlideNumber));
        _ = paragraph.AppendRun("{{b}}");

        Assert.AreEqual("{{a}}@0.0-0.5 {{b}}@2.0-2.5", Places(paragraph));
    }

    [TestMethod]
    public void EmptyRunsHoldNothing()
    {
        Assert.AreEqual("{{a}}@1.0-3.4", Places(Of("", "{", "", "{a}}", "")));
    }

    [TestMethod]
    public void AParagraphWithoutTags_HasNoScan()
    {
        Assert.IsNull(ParagraphTokenScanner.Scan(Of("a { b", " } c")));
        Assert.IsNull(ParagraphTokenScanner.Scan(new Paragraph()));
    }
}
