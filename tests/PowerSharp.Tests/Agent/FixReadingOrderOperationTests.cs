// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Accessibility.Fixtures.AccessibilityDeckBuilder;

namespace PowerSharp.Tests.AgentInterface;

/// <summary><c>fixReadingOrder</c> (T40.28.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-221")]
[Requirement("FR-ENH-900")]
public sealed class FixReadingOrderOperationTests
{
    [TestMethod]
    public void ShapesThatDoNotOverlap_GetTheVisualOrder()
    {
        using Presentation deck = NewDeck(out Slide slide);
        AutoShape third = AddText(slide.Shapes.Shapes, "third", 50, 300);
        _ = AddText(slide.Shapes.Shapes, "first", 50, 100);
        _ = AddText(slide.Shapes.Shapes, "second", 50, 200);
        Assert.HasCount(1, FindingsOf(deck, "PSL3811"));

        ApplyResult result = Apply(deck, new FixReadingOrderOperation());

        Assert.AreEqual("Title first second third", Order(slide.Shapes.Shapes));
        Assert.IsEmpty(FindingsOf(deck, "PSL3811"));
        JsonElement entry = Data(result).GetProperty("slides").EnumerateArray().Single();
        Assert.AreEqual(Ref(slide), entry.GetProperty("ref").GetString());
        CollectionAssert.AreEqual(new[] { Ref(third) }, Refs(entry, "moved"));
        Assert.AreEqual(0, entry.GetProperty("skipped").GetArrayLength());
        Assert.IsTrue(entry.GetProperty("clearsFinding").GetBoolean());
        CollectionAssert.Contains(result.Operations[0].Changed.Select(static reference => reference.ToString()).ToArray(), Ref(third));
    }

    [TestMethod]
    public void AShapeThatCoversAnother_StaysInFrontAndIsReported()
    {
        using Presentation deck = NewDeck(out Slide slide);
        AutoShape panel = AddText(slide.Shapes.Shapes, "panel", 50, 160, 300, 200);
        AutoShape label = AddText(slide.Shapes.Shapes, "label", 60, 100, 100, 100);

        ApplyResult result = Apply(deck, new FixReadingOrderOperation());

        Assert.AreEqual("Title panel label", Order(slide.Shapes.Shapes));
        JsonElement entry = Data(result).GetProperty("slides").EnumerateArray().Single();
        Assert.AreEqual(0, entry.GetProperty("moved").GetArrayLength());
        JsonElement skipped = entry.GetProperty("skipped").EnumerateArray().Single();
        Assert.AreEqual(Ref(label), skipped.GetProperty("ref").GetString());
        Assert.AreEqual("overlaps", skipped.GetProperty("reason").GetString());
        Assert.AreEqual(Ref(panel), skipped.GetProperty("with").EnumerateArray().Single().GetString());
        Assert.IsFalse(entry.GetProperty("clearsFinding").GetBoolean());
    }

    // Two columns that are read one after the other are close enough to the visual order for the rule, but not for who names the slide.
    [TestMethod]
    public void ASlideThatTheRuleAccepts_IsChangedOnlyWhenItIsNamed()
    {
        using Presentation deck = NewDeck(out Slide slide);
        for (int i = 0; i < 8; i++)
        {
            _ = AddText(slide.Shapes.Shapes, "row" + i, 50, 100 + (i * 50));
        }

        slide.Shapes.Shapes.Move(1, 2);
        string before = Order(slide.Shapes.Shapes);
        Assert.IsEmpty(FindingsOf(deck, "PSL3811"));

        ApplyResult all = Apply(deck, new FixReadingOrderOperation());
        Assert.AreEqual(before, Order(slide.Shapes.Shapes));
        Assert.AreEqual(0, Data(all).GetProperty("slides").GetArrayLength());

        _ = Apply(deck, new FixReadingOrderOperation { Targets = [Ref(slide), Ref(slide)] });
        Assert.AreEqual("Title row0 row1 row2 row3 row4 row5 row6 row7", Order(slide.Shapes.Shapes));
    }

    [TestMethod]
    public void DryRunAndRollback_KeepTheOrder()
    {
        using Presentation deck = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "second", 50, 300);
        _ = AddText(slide.Shapes.Shapes, "first", 50, 100);
        long version = deck.Version;

        ApplyResult dry = deck.Apply([new FixReadingOrderOperation()], new ApplyOptions(DryRun: true));
        ApplyResult failed = deck.Apply([new FixReadingOrderOperation(), new SetRotationOperation { Target = "slide:999/shape:1", Degrees = 1 }]);

        Assert.AreEqual(1, Data(dry).GetProperty("movedCount").GetInt32());
        Assert.AreEqual(ApplyStatus.Rejected, failed.Status);
        Assert.AreEqual("Title second first", Order(slide.Shapes.Shapes));
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void TargetsThatAreNoSlides_AreRefused()
    {
        using Presentation deck = NewDeck(out Slide slide);

        ApplyResult shape = deck.Apply([new FixReadingOrderOperation { Targets = [Ref(slide.Shapes.Shapes[0])] }]);
        ApplyResult none = deck.Apply([new FixReadingOrderOperation { Targets = Array.Empty<string>() }]);

        Assert.AreEqual("/ops/0/targets/0", shape.Errors.Single().JsonPointer);
        Assert.AreEqual((PsaCodes.ValueOutOfRange, "/ops/0/targets"), (none.Errors.Single().Code, none.Errors.Single().JsonPointer));
    }
}
