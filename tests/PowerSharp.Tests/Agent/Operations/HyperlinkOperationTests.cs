// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Hyperlinks;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of setHyperlink with every action, and of removeHyperlinks (T07.20.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class HyperlinkOperationTests
{
    private static readonly string[] s_specs =
    [
        """{ "action": "url", "url": "https://example.com" }""",
        """{ "action": "slide", "slide": "@B" }""",
        """{ "action": "firstSlide" }""",
        """{ "action": "lastSlide" }""",
        """{ "action": "nextSlide" }""",
        """{ "action": "previousSlide" }""",
        """{ "action": "lastViewedSlide" }""",
        """{ "action": "endShow" }""",
        """{ "action": "file", "path": "report.docx" }""",
        """{ "action": "presentation", "path": "other.pptx", "slideIndex": 2 }""",
        """{ "action": "macro", "macro": "Go" }""",
        """{ "action": "program", "path": "calc.exe" }""",
        """{ "action": "oleVerb", "verb": 0 }""",
        """{ "action": "media" }""",
        """{ "action": "none", "tooltip": "Nothing", "highlightClick": true }""",
    ];

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryAction_RoundTripsThroughJsonAndAppliesToShapesAndText()
    {
        using Presentation probe = Deck();
        string shape = ElementRef.Of(probe.Slides[0].Shapes.Shapes.First(static item => item is AutoShape { TextBody: not null })).ToString();
        foreach (string spec in s_specs)
        {
            foreach (string target in (string[])[shape, shape + "/text@0..1"])
            {
                string json = $$"""{ "op": "setHyperlink", "target": "{{target}}", "event": "click", "link": {{spec}} }""";
                var operation = (SetHyperlinkOperation)Read(json)[0];
                string written = System.Text.Json.JsonSerializer.Serialize<DeckOperation>(operation, OperationRegistry.Core.SerializerOptions);
                var again = (SetHyperlinkOperation)Read(written)[0];
                Assert.AreEqual(operation.Link, again.Link, spec);
                (Presentation deck, _) = PartOps.Apply(json);
                deck.Dispose();
            }
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void CustomShow_And_UnsafeSchemes()
    {
        using Presentation deck = Deck();
        CustomShow show = deck.CustomShows.Add("Short", [deck.Slides[0]]);
        Shape shape = deck.Slides[0].Shapes.Shapes[0];
        string target = ElementRef.Of(shape).ToString();

        ApplyResult result = Engine.ApplyJson(deck, $$"""{ "ops": [ { "op": "setHyperlink", "target": "{{target}}", "event": "hover", "link": { "action": "customShow", "customShow": {{show.Id}}, "returnAfter": true } }, { "op": "setHyperlink", "target": "{{target}}", "event": "click", "link": { "url": "javascript:x()", "allowUnsafeScheme": true } } ] }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.AreSame(show, shape.HoverAction!.TargetCustomShow);
        Assert.AreEqual("javascript:x()", shape.ClickAction!.Url);
        _ = Error($$"""{ "op": "setHyperlink", "target": "{{target}}", "event": "click", "link": { "url": "javascript:x()" } }""", "PSA0723", "/url");
        _ = Error($$"""{ "op": "setHyperlink", "target": "{{target}}", "event": "click", "link": { "action": "customShow", "customShow": 9 } }""", "PSA0724", "/customShow");
        _ = Error($$"""{ "op": "setHyperlink", "target": "{{target}}", "event": "click", "link": { "action": "macro", "url": "x" } }""", "PSA0725", "/link");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void RemoveHyperlinks_TakesTheDeckOrRefsAndATrigger()
    {
        using Presentation deck = Deck();
        Shape first = deck.Slides[0].Shapes.Shapes[0];
        Shape second = deck.Slides[1].Shapes.Shapes[0];
        first.ClickAction = Hyperlink.NextSlide;
        first.HoverAction = Hyperlink.EndShow;
        second.ClickAction = Hyperlink.NextSlide;

        ApplyResult hover = Engine.ApplyJson(deck, Json("""{ "ops": [ { "op": "removeHyperlinks", "scope": [ "@A" ], "trigger": "hover" } ] }"""));
        Assert.AreEqual(ApplyStatus.Applied, hover.Status, ErrorText(hover));
        Assert.IsNull(first.HoverAction);
        Assert.IsNotNull(first.ClickAction);

        ApplyResult all = Engine.ApplyJson(deck, """{ "ops": [ { "op": "removeHyperlinks", "scope": "deck" } ] }""");
        Assert.AreEqual(ApplyStatus.Applied, all.Status, ErrorText(all));
        Assert.IsNull(first.ClickAction);
        Assert.IsNull(second.ClickAction);
    }
}
