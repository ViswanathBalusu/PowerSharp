// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of setShapeStyle (T08.08.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
[Requirement("FR-THM-201")]
public sealed class SetShapeStyleOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Style_IsSetKeptAndRemoved()
    {
        using Presentation probe = Deck();
        string shape = ElementRef.Of(probe.Slides[0].Shapes.Shapes.First(static item => item is AutoShape)).ToString();

        (Presentation deck, _) = PartOps.Apply($$"""
            { "op": "setShapeStyle", "shape": "{{shape}}", "line": { "index": 1, "color": "accent2" }, "fill": { "index": 1001 }, "font": { "collection": "minor" } },
            { "op": "setShapeStyle", "shape": "{{shape}}", "fill": null, "effect": { "index": 1 } }
            """);
        using (deck)
        {
            ShapeStyleReference style = ((AutoShape)deck.Slides[0].Shapes.Shapes.First(static item => item is AutoShape)).Style!;
            Assert.AreEqual(1, style.Line.Index);
            Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Accent2), style.Line.Color);
            Assert.AreEqual(0, style.Fill.Index);
            Assert.AreEqual(1, style.Effect.Index);
            Assert.AreEqual(ThemeFontCollectionIndex.Minor, style.Font.Collection);
        }

        (Presentation cleared, _) = PartOps.Apply($$"""
            { "op": "setShapeStyle", "shape": "{{shape}}", "line": { "index": 1 } },
            { "op": "setShapeStyle", "shape": "{{shape}}", "line": null, "fill": null, "effect": null, "font": null }
            """);
        using (cleared)
        {
            Assert.IsNull(((AutoShape)cleared.Slides[0].Shapes.Shapes.First(static item => item is AutoShape)).Style);
        }

        _ = Error($$"""{ "op": "setShapeStyle", "shape": "{{shape}}", "fill": { "index": 99 } }""", "PSA0809", "/index");
        _ = Error($$"""{ "op": "setShapeStyle", "shape": "{{shape}}" }""", "PSA3805", "");
    }
}
