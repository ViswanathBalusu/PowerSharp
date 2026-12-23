// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Inspection;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Inspection;

/// <summary>Tests of the geometry detectors (T40.12.03, FR-ENH-080).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-080")]
public sealed class GeometryDetectorTests
{
    private static readonly SolidFill s_solid = new(ColorSpec.FromSrgb(10, 20, 30));

    [TestMethod]
    public void OffSlide_ReportsOnlyShapesFullyOutside()
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        AutoShape outside = Add(deck, -5_000, 0, 5_000, 5_000);
        _ = Add(deck, -5_000, 0, 5_001, 5_000);

        CollectionAssert.AreEqual(new[] { Ref(outside) }, Refs(deck, InspectionCategory.OffSlideContent));
    }

    [TestMethod]
    public void Covered_ReportsFullCoverByTheUnionOfOpaqueShapesAbove_NotPartialOrRotatedOnes()
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        AutoShape hidden = Add(deck, 1_000, 1_000, 1_000, 1_000);
        _ = Add(deck, 3_000, 1_000, 1_000, 1_000);
        _ = Add(deck, 6_000, 1_000, 1_000, 1_000);
        _ = Add(deck, 900, 900, 600, 1_200, s_solid);
        _ = Add(deck, 1_500, 900, 600, 1_200, s_solid);
        _ = Add(deck, 3_500, 900, 1_000, 1_200, s_solid);
        AutoShape turned = Add(deck, 5_000, 0, 3_000, 3_000, s_solid);
        turned.Transform = new DeclaredTransform(turned.Transform!.Offset, turned.Transform.Extent, Angle.FromDegrees(1), null, null);

        CollectionAssert.AreEqual(new[] { Ref(hidden) }, Refs(deck, InspectionCategory.CoveredShapes));
    }

    [TestMethod]
    public void Text_ReportsTinyAndNearlyTransparentRuns()
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        AutoShape tiny = Add(deck, 0, 0, 1_000_000, 500_000, text: "small");
        tiny.TextBody!.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(2);
        AutoShape faint = Add(deck, 0, 600_000, 1_000_000, 500_000, text: "faint");
        faint.TextBody!.Paragraphs[0].Runs.First().Properties.Fill = new SolidFill(ColorSpec.FromSrgb(0, 0, 0).WithAlpha(Ratio.FromPercent(5)));
        AutoShape fine = Add(deck, 0, 1_200_000, 1_000_000, 500_000, text: "fine");

        CollectionAssert.AreEqual(new[] { Ref(tiny), Ref(faint) }, Refs(deck, InspectionCategory.TinyOrTransparentText));
    }

    private static AutoShape Add(Presentation deck, long x, long y, long width, long height, Fill? fill = null, string? text = null)
    {
        AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height)), text);
        shape.Format.Fill = fill ?? Fill.None;
        return shape;
    }

    private static string Ref(Shape shape)
    {
        return PowerSharp.AgentInterface.ElementRef.Of(shape).ToString();
    }

    private static string[] Refs(Presentation deck, InspectionCategory category)
    {
        return [.. GeometryDetectors.Detect(deck, InspectionOptions.Default with { Categories = [category] }).SelectMany(static finding => finding.Refs).Select(static reference => reference.ToString())];
    }
}
