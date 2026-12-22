// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Brand;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;

namespace PowerSharp.Tests.AgentInterface;

/// <summary><c>applyBrandKit</c> (T40.16.05): grid and titles, dry run, rollback and PSA4006.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-103")]
[Requirement("FR-ENH-905")]
public sealed class ApplyBrandKitOperationTests
{
    private static ApplyBrandKitOperation Operation(string layout, params string[]? targets)
    {
        string kit = """{ "gridSpacing": 10, "titles": [ { "layout": "LAYOUT", "bounds": { "x": 50, "y": 40, "width": 600, "height": 80 } } ] }"""
            .Replace("LAYOUT", layout, System.StringComparison.Ordinal);
        return new ApplyBrandKitOperation { Kit = JsonElement.Parse(kit), Targets = targets is { Length: > 0 } ? targets : null };
    }

    private static (Presentation Presentation, Slide Slide, AutoShape Box) NewDeck()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        BrandDeckBuilder.Place(BrandDeckBuilder.Title(slide), BrandDeckBuilder.Points(70, 45, 600, 80));
        AutoShape box = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(101, 199, 200, 50), "a");
        return (presentation, slide, box);
    }

    private static Rect2D Frame(Shape shape)
    {
        return shape.GetSlideBounds(BoundsKind.Frame);
    }

    [TestMethod]
    public void Apply_SnapsTheGridAndMovesTheTitle()
    {
        (Presentation presentation, Slide slide, AutoShape box) = NewDeck();

        ApplyResult result = BrandDeckBuilder.ApplyAll(presentation, [Operation(slide.Layout!.Name!)]);

        // Both edges of each axis move by the same point, so the size stays.
        Assert.AreEqual(BrandDeckBuilder.Points(100, 200, 200, 50), Frame(box));
        Assert.AreEqual(BrandDeckBuilder.Points(50, 40, 600, 80), Frame(BrandDeckBuilder.Title(slide)));
        CollectionAssert.AreEquivalent(
            new[] { BrandDeckBuilder.Ref(box), BrandDeckBuilder.Ref(BrandDeckBuilder.Title(slide)) },
            result.Operations[0].Changed.Select(static r => r.ToString()).ToArray());
        Assert.IsNotEmpty(result.Diff);
        Assert.IsEmpty(result.Operations[0].Diagnostics);
    }

    [TestMethod]
    public void DryRun_ReportsAndChangesNothing()
    {
        (Presentation presentation, Slide slide, AutoShape box) = NewDeck();
        long version = presentation.Version;

        ApplyResult result = presentation.Apply([Operation(slide.Layout!.Name!)], new ApplyOptions(DryRun: true));

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.HasCount(2, result.Operations[0].Changed);
        Assert.AreEqual(BrandDeckBuilder.Points(101, 199, 200, 50), Frame(box));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Targets_LimitTheFix()
    {
        (Presentation presentation, Slide slide, AutoShape box) = NewDeck();

        _ = BrandDeckBuilder.ApplyAll(presentation, [Operation(slide.Layout!.Name!, BrandDeckBuilder.Ref(box))]);

        Assert.AreEqual(BrandDeckBuilder.Points(100, 200, 200, 50), Frame(box));
        Assert.AreEqual(BrandDeckBuilder.Points(70, 45, 600, 80), Frame(BrandDeckBuilder.Title(slide)));
    }

    [TestMethod]
    public void AFailingBatch_IsRolledBack()
    {
        (Presentation presentation, Slide slide, AutoShape box) = NewDeck();
        var bad = new ApplyBrandKitOperation { Kit = JsonElement.Parse("""{ "palette": [ "accent1", "nope" ] }""") };

        ApplyResult result = presentation.Apply([Operation(slide.Layout!.Name!), bad]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        OpError error = result.Errors.Single();
        Assert.AreEqual("PSA4006", error.Code);
        Assert.AreEqual("/ops/1/kit/palette/1", error.JsonPointer);
        Assert.AreEqual(BrandDeckBuilder.Points(101, 199, 200, 50), Frame(box));
    }
}
