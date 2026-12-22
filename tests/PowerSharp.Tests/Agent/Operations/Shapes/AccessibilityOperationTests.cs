// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of setAltText and setDecorative (T09.15.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-430")]
public sealed class AccessibilityOperationTests
{
    [TestMethod]
    public void SetAltText_SetsAndRemoves()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        _ = Kit.Apply(deck.Presentation, new SetAltTextOperation { Target = Ref(a), AltText = "A box", Title = "Box" }).Applied();
        Assert.AreEqual(("A box", "Box"), (a.AltText, a.AltTextTitle));
        _ = Kit.Apply(deck.Presentation, new SetAltTextOperation { Target = Ref(a), AltText = null }).Applied();
        Assert.AreEqual((null, "Box"), (a.AltText, a.AltTextTitle));
        _ = Kit.Apply(deck.Presentation, new SetAltTextOperation { Target = Ref(a), AltText = "", Title = "" }).Applied();
        Assert.AreEqual((null, null), (a.AltText, a.AltTextTitle));
    }

    [TestMethod]
    public void SetDecorative_RemovesTheTextUnlessToldNotTo()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        a.AltText = b.AltText = "Text";

        _ = Kit.Apply(deck.Presentation, new SetDecorativeOperation { Target = Ref(a), Decorative = true }).Applied();
        _ = Kit.Apply(deck.Presentation, new SetDecorativeOperation { Target = Ref(b), Decorative = true, ClearAltText = false }).Applied();
        Assert.AreEqual((true, null), (a.IsDecorative, a.AltText));
        Assert.AreEqual((true, "Text"), (b.IsDecorative, b.AltText));

        _ = Kit.Apply(deck.Presentation, new SetDecorativeOperation { Target = Ref(b), Decorative = false }).Applied();
        Assert.AreEqual((false, "Text"), (b.IsDecorative, b.AltText));
    }

    [TestMethod]
    public void ADecorativeShape_TakesTextWithAWarning()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        a.IsDecorative = true;

        ApplyResult result = Kit.Apply(deck.Presentation, new SetAltTextOperation { Target = Ref(a), AltText = "A box" }).Applied().Result;

        Assert.AreEqual("PSA0911", Assert.ContainsSingle(result.Operations[0].Diagnostics).Code);
        Assert.AreEqual("A box", a.AltText);
    }

    [TestMethod]
    public void TextThatIsTooLong_AndUnknownTargets_AreRefused()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        Assert.AreEqual("PSA3806", SingleError(deck, new SetAltTextOperation { Target = Ref(a), AltText = new string('a', 4001) }).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, new SetAltTextOperation { Target = Ref(a), AltText = "a", Title = new string('a', 256) }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new SetAltTextOperation { Target = "slide:256/shape:99", AltText = "a" }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new SetDecorativeOperation { Target = "slide:256/shape:99", Decorative = true }).Code);
    }

    [TestMethod]
    public void Json_KeepsANullText()
    {
        string json = JsonSerializer.Serialize(new SetAltTextOperation { Target = "slide:256/shape:2", AltText = null }, ShapeOperationJsonContext.Default.SetAltTextOperation);

        Assert.Contains("\"altText\":null", json);
        Assert.IsNull(JsonSerializer.Deserialize(json, ShapeOperationJsonContext.Default.SetAltTextOperation)!.AltText);
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        (ShapeDeck dry, _, _, _) = Three();
        (ShapeDeck real, AutoShape a, _, _) = Three();
        _ = Kit.DryRunEqualsRealRun(dry.Presentation, real.Presentation, ApplyOptions.Default, new SetAltTextOperation { Target = Ref(a), AltText = "A box" });
        Assert.IsNotNull(real.Presentation.History!.Undo());
        Assert.IsNull(a.AltText);

        a.AltText = "Text";
        _ = Kit.Apply(real.Presentation, new SetDecorativeOperation { Target = Ref(a), Decorative = true }).Applied();
        Assert.IsNotNull(real.Presentation.History!.Undo());
        Assert.AreEqual((false, "Text"), (a.IsDecorative, a.AltText));
    }
}
