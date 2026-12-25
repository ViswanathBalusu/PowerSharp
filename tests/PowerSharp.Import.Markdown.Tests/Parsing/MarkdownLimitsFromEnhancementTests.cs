// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Enhancements;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

/// <summary>Tests that the Markdown limits of <see cref="EnhancementLimits"/> flow into the parser (T40.37.01, FR-ENH-401).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-401")]
public sealed class MarkdownLimitsFromEnhancementTests
{
    [TestMethod]
    public void From_DefaultRecord_EqualsTheMarkdownDefaults()
    {
        var limits = MarkdownLimits.From(EnhancementLimits.Default);

        Assert.AreEqual(10 * 1024 * 1024, limits.MaxInputLength);
        Assert.AreEqual(64, limits.MaxBlockDepth);
        Assert.AreEqual(64, limits.MaxInlineDepth);
        Assert.AreEqual(1000, limits.MaxTableColumns);
    }

    [TestMethod]
    public void From_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => MarkdownLimits.From(null!));
    }

    [TestMethod]
    public void Parse_WithLimitsOfTheRecord_RejectsInputBeyondEachLimit()
    {
        EnhancementLimits record = EnhancementLimits.Default with { MaxMarkdownInputLength = 20, MaxMarkdownBlockDepth = 2, MaxMarkdownInlineDepth = 2 };
        var limits = MarkdownLimits.From(record);

        _ = MarkdownParser.Parse("> > x\n", limits);
        _ = MarkdownParser.Parse("**a *b***\n", limits);

        ResourceLimitExceededException block = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse("> > > x\n", limits));
        Assert.AreEqual(MarkdownLimits.BlockDepthLimitName, block.LimitId.Name);
        Assert.AreEqual(2, block.ConfiguredValue);

        ResourceLimitExceededException inline = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse("*a **b _c_***\n", limits));
        Assert.AreEqual(MarkdownLimits.InlineDepthLimitName, inline.LimitId.Name);

        ResourceLimitExceededException input = Assert.Throws<ResourceLimitExceededException>(() => MarkdownParser.Parse(new string('a', 21), limits));
        Assert.AreEqual(MarkdownLimits.InputLengthLimitName, input.LimitId.Name);
        Assert.AreEqual(20, input.ConfiguredValue);
    }

    [TestMethod]
    public void Parse_TableWiderThanTheLimitOfTheRecord_StaysAParagraph()
    {
        var limits = MarkdownLimits.From(EnhancementLimits.Default with { MaxMarkdownTableColumns = 2 });
        const string Table = "|a|b|c|\n|-|-|-|\n|1|2|3|\n";

        BlockParseResult narrow = MarkdownParser.Parse(Table, limits);
        BlockParseResult wide = MarkdownParser.Parse(Table);

        Assert.HasCount(1, narrow.Document.Children);
        Assert.HasCount(1, wide.Document.Children);
        Assert.IsInstanceOfType<ParagraphNode>(narrow.Document.Children[0]);
        Assert.IsInstanceOfType<TableNode>(wide.Document.Children[0]);
    }
}
