// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Every usage hint of <c>addSlide</c> against the layouts of the default template (T07.28.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-408")]
public sealed class AddSlideHintTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("title", """{ "title": "A", "subtitle": "B" }""", "Title Slide")]
    [DataRow("section", """{ "title": "A" }""", "Section Header")]
    [DataRow("bullets", """{ "title": "A", "body": "B" }""", "Title and Content")]
    [DataRow("twoColumn", """{ "title": "A", "body": "B", "body2": "C" }""", "Two Content")]
    [DataRow("comparison", """{ "title": "A", "body": "B", "body2": "C", "body3": "D", "body4": "E" }""", "Comparison")]
    [DataRow("picture", """{ "title": "A", "body": "B" }""", "Picture with Caption")]
    [DataRow("chart", """{ "title": "A" }""", "Title Only")]
    [DataRow("table", """{ "title": "A" }""", "Title Only")]
    [DataRow("quote", """{ "title": "A", "body": "B" }""", "Content with Caption")]
    [DataRow("blank", "{ }", "Blank")]
    [DataRow("closing", """{ "title": "A" }""", "Title Slide")]
    public void Hint_TakesTheSameLayoutOfTheDefaultTemplateEveryTime(string hint, string content, string expected)
    {
        for (int i = 0; i < 2; i++)
        {
            using Presentation deck = Deck();

            ApplyResult result = Engine.Apply(deck, Read($$"""{ "op": "addSlide", "layout": { "hint": "{{hint}}" }, "placeholders": {{content}} }"""));

            Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
            Assert.AreEqual(expected, deck.Slides[^1].Layout!.Name);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EqualLayouts_AreTakenInLayoutOrder()
    {
        using Presentation deck = Deck();
        SlideLayout first = deck.Masters[0].Layouts.FindByName("Title and Content")!;
        SlideLayout copy = deck.Masters[0].Layouts.AddClone(first);
        copy.Name = "A copy that comes later";

        _ = Engine.Apply(deck, Read("""{ "op": "addSlide", "layout": { "hint": "bullets" }, "placeholders": { "title": "A", "body": "B" } }"""));

        Assert.AreSame(first, deck.Slides[^1].Layout);
    }
}
