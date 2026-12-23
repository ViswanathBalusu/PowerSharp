// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>T14.24.04: PSL1406, PSL3826 and PSL3827 with corrupt, stretched and low-resolution pictures (spec 14 section 12.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-680")]
[Requirement("FR-IMG-682")]
public sealed class PictureRenderingLintTests
{
    [TestMethod]
    public void Psl1406_ACorruptImage()
    {
        using var deck = new CompressionDeck();
        _ = deck.Picture(deck.Add(CompressionDeck.Png(10, 10)), CompressionDeck.Inch / 100 * 5, CompressionDeck.Inch / 100 * 5);
        Assert.IsEmpty(Findings(deck, "PSL1406"));

        // A PNG header with no pixel data behind it.
        byte[] broken = CompressionDeck.Png(40, 40)[..45];
        PictureFrame frame = deck.Picture(deck.Add(broken), CompressionDeck.Inch, CompressionDeck.Inch);

        Assert.AreEqual(ElementRef.Of(frame).ToString(), Findings(deck, "PSL1406").Single().Ref.ToString());
    }

    [TestMethod]
    public void Psl3826_AStretchedPicture_IsCroppedToFill()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(400, 200));
        PictureFrame frame = deck.Picture(image, 400 * CompressionDeck.Px, 202 * CompressionDeck.Px);

        // 1% off is within the 2% of the rule.
        Assert.IsEmpty(Findings(deck, "PSL3826"));
        frame.Transform = frame.Transform! with { Extent = new Size2D(new Length(400 * CompressionDeck.Px), new Length(400 * CompressionDeck.Px)) };

        LintFinding finding = Findings(deck, "PSL3826").Single();
        ApplyResult result = deck.Presentation.Apply([.. finding.SuggestedOps], ApplyOptions.Default);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.IsEmpty(Findings(deck, "PSL3826"));
    }

    [TestMethod]
    public void Psl3827_TooFewPixels_GivesTheSizeThatIsNeeded()
    {
        using var deck = new CompressionDeck();
        PictureFrame frame = deck.Picture(deck.Add(CompressionDeck.Png(300, 150)), 2 * CompressionDeck.Inch, CompressionDeck.Inch);

        // 300 pixels over 2 inches are 150 pixels per inch.
        Assert.IsEmpty(Findings(deck, "PSL3827"));
        frame.Transform = frame.Transform! with { Extent = new Size2D(new Length(4 * CompressionDeck.Inch), new Length(2 * CompressionDeck.Inch)) };

        LintFinding finding = Findings(deck, "PSL3827").Single();

        StringAssert.Contains(finding.Message, "75 pixels per inch", System.StringComparison.Ordinal);
        StringAssert.Contains(finding.Message, "600 by 300", System.StringComparison.Ordinal);
    }

    private static List<LintFinding> Findings(CompressionDeck deck, string rule)
    {
        LintRuleRegistry registry = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule()).Build();
        return [.. new DeckLinter(registry).Lint(deck.Presentation).Findings.Where(finding => finding.RuleId == rule)];
    }
}
