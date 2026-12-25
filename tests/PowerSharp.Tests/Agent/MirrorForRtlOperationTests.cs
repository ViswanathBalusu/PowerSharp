// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Localization;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Localization.Rtl;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The operation <c>mirrorForRtl</c> (T40.21.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-143")]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-905")]
public sealed class MirrorForRtlOperationTests
{
    [TestMethod]
    public void TheWholeDeck_IsMirroredAndEveryPageIsReported()
    {
        (Presentation deck, AutoShape arrow) = Deck();
        using Presentation owned = deck;

        ApplyResult result = deck.Apply([new MirrorForRtlOperation { TargetLanguage = "ar-SA" }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual(660, RtlDecks.X(arrow), 1e-9);
        Assert.IsTrue(arrow.GetEffectiveFrame().Value.FlipHorizontal);
        Assert.IsTrue(arrow.TextBody!.Paragraphs[0].Properties.RightToLeft);
        string[] changed = [.. result.Operations[0].Changed.Select(static reference => reference.ToString())];
        CollectionAssert.Contains(changed, ElementRef.Of(deck.Slides[0]).ToString());
        CollectionAssert.Contains(changed, ElementRef.Of(deck.Masters[0]).ToString());
        CollectionAssert.Contains(changed, ElementRef.Of(deck.Masters[0].Layouts[0]).ToString());
    }

    [TestMethod]
    public void ADryRun_ReportsTheRealRunAndChangesNothing()
    {
        (Presentation deck, AutoShape arrow) = Deck();
        using Presentation owned = deck;
        long version = deck.Version;
        var operation = new MirrorForRtlOperation { TargetLanguage = "he" };

        ApplyResult dry = deck.Apply([operation], new ApplyOptions { DryRun = true });

        Assert.IsEmpty(dry.Errors);
        Assert.IsNotEmpty(dry.Operations[0].Changed);
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(100, RtlDecks.X(arrow), 1e-9);
        _ = new OperationTestKit(new OperationEngine(OperationRegistry.Core)).DryRunThenRealRun(deck, operation);
        Assert.AreEqual(660, RtlDecks.X(arrow), 1e-9);
    }

    [TestMethod]
    public void AKeptRef_OnlyMoves()
    {
        (Presentation deck, AutoShape arrow) = Deck();
        using Presentation owned = deck;

        ApplyResult result = deck.Apply([new MirrorForRtlOperation { TargetLanguage = "ar", KeepUnmirrored = [ElementRef.Of(arrow).ToString()] }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual(660, RtlDecks.X(arrow), 1e-9);
        Assert.IsFalse(arrow.GetEffectiveFrame().Value.FlipHorizontal);
    }

    [TestMethod]
    public void GivenSlides_AreTheOnlyPagesChanged()
    {
        (Presentation deck, AutoShape arrow) = Deck();
        using Presentation owned = deck;
        Slide other = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        AutoShape box = other.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 50, 200, 80));

        ApplyResult result = deck.Apply([new MirrorForRtlOperation { TargetLanguage = "ar", Slides = [ElementRef.Of(other).ToString()] }]);

        Assert.AreEqual(ElementRef.Of(other).ToString(), Assert.ContainsSingle(result.Operations[0].Changed).ToString());
        Assert.AreEqual(660, RtlDecks.X(box), 1e-9);
        Assert.AreEqual(100, RtlDecks.X(arrow), 1e-9);
    }

    [TestMethod]
    [DataRow("en-US")]
    [DataRow("nonsense language")]
    public void ALanguageThatIsNotRightToLeft_FailsWithPsa3806(string language)
    {
        (Presentation deck, AutoShape arrow) = Deck();
        using Presentation owned = deck;

        OpError error = Assert.ContainsSingle(deck.Apply([new MirrorForRtlOperation { TargetLanguage = language }]).Errors);

        Assert.AreEqual("PSA3806", error.Code);
        Assert.AreEqual("/ops/0/targetLanguage", error.JsonPointer);
        Assert.AreEqual(100, RtlDecks.X(arrow), 1e-9);
    }

    [TestMethod]
    public void ARefThatIsNotThere_IsReportedAtItsPlace()
    {
        (Presentation deck, _) = Deck();
        using Presentation owned = deck;

        OpError error = Assert.ContainsSingle(deck.Apply([new MirrorForRtlOperation { TargetLanguage = "ar", KeepUnmirrored = ["slide:999/shape:1"] }]).Errors);

        Assert.AreEqual("/ops/0/keepUnmirrored/0", error.JsonPointer);
    }

    [TestMethod]
    public void TheOperation_IsDestructive()
    {
        Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor("mirrorForRtl", out OperationDescriptor? descriptor));
        Assert.IsTrue(descriptor.Flags.HasFlag(OperationFlags.Destructive));
    }

    private static (Presentation Deck, AutoShape Arrow) Deck()
    {
        Slide slide = RtlDecks.NewSlide();
        return (slide.Presentation!, slide.Shapes.Shapes.AddAutoShape(PresetShape.RightArrow, RtlDecks.Points(100, 50, 200, 80), "Next"));
    }
}
