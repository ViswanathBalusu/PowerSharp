// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the layout and master operations (T07.20.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class LayoutOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AddRenameAndPlaceholder_AreAsTheTypedCalls()
    {
        _ = Same("""{ "op": "addLayout", "master": "@M", "type": "titleOnly", "name": "Heading" }""", static deck => deck.Masters[0].Layouts.Add(SlideLayoutType.TitleOnly, "Heading"));
        using Presentation probe = Deck();
        string layout = ElementRef.Of(probe.Masters[0].Layouts[0]).ToString();
        _ = Same($$"""{ "op": "renameLayout", "layout": "{{layout}}", "name": "Cover" }""", static deck => deck.Masters[0].Layouts[0].Name = "Cover");
        _ = Same(
            $$"""{ "op": "addPlaceholder", "layout": "{{layout}}", "kind": "content", "bounds": { "x": 0, "y": 0, "width": 914400, "height": 914400 } }""",
            static deck => deck.Masters[0].Layouts[0].AddPlaceholder(PlaceholderKind.Content, new Rect2D(Length.Zero, Length.Zero, new Length(914400), new Length(914400))));
        _ = Error("""{ "op": "addLayout", "master": "@M", "type": "nope", "name": "x" }""", "PSA0717", "/type");
        _ = Error("""{ "op": "addPlaceholder", "layout": "@M", "kind": "content", "bounds": { "x": 0, "y": 0, "width": 1, "height": 1 } }""", "PSA0719", "/layout");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Delete_NeedsReassignment_AndMovesTheSlides()
    {
        using Presentation probe = Deck();
        SlideLayout used = probe.Slides[0].Layout!;
        SlideLayout other = used.Master!.Layouts.First(item => item != used);
        string from = ElementRef.Of(used).ToString();
        string to = ElementRef.Of(other).ToString();

        _ = Error($$"""{ "op": "deleteLayout", "layout": "{{from}}" }""", "PSA0718", "/layout");
        (Presentation deck, ApplyResult result) = PartOps.Apply($$"""{ "op": "deleteLayout", "layout": "{{from}}", "reassignTo": "{{to}}" }""");
        using (deck)
        {
            Assert.AreEqual(other.Name, deck.Slides[0].Layout!.Name);
            Assert.IsFalse(deck.Masters[0].Layouts.Any(item => ElementRef.Of(item).ToString() == from));
            Assert.AreEqual(from, result.Operations[0].Deleted[0].ToString());
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void RemoveUnused_And_DeleteMaster()
    {
        (Presentation deck, ApplyResult result) = PartOps.Apply("""{ "op": "removeUnusedLayouts" }, { "op": "removeUnusedMasters" }""");
        using (deck)
        {
            Assert.IsTrue(deck.Masters.SelectMany(static master => master.Layouts).All(static layout => layout.Preserve || layout.DependentSlides.Count > 0));
            Assert.IsNotEmpty(result.Operations[0].Deleted);
        }

        _ = Error("""{ "op": "deleteMaster", "master": "@M" }""", "PSA0718", "/master");
        using Presentation two = Deck();
        SlideMaster first = two.Masters[0];
        SlideMaster copy = two.Masters.AddClone(first);
        ApplyResult moved = Engine.ApplyJson(two, "{ \"ops\": [ { \"op\": \"deleteMaster\", \"master\": \"" + ElementRef.Of(first) + "\", \"reassignTo\": \"" + ElementRef.Of(copy) + "\" } ] }");
        Assert.AreEqual(ApplyStatus.Applied, moved.Status, ErrorText(moved));
        Assert.AreSame(copy, two.Masters.Single());
        Assert.IsTrue(two.Slides.All(slide => slide.Layout!.Master == copy));
    }
}
