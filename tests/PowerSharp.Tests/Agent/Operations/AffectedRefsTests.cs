// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the warnings about data that depends on what an operation deletes (T07.19.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-407")]
public sealed class AffectedRefsTests
{
    private static OperationDiagnostic[] Warnings(ApplyResult result, string code)
    {
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        return [.. result.Operations.SelectMany(static operation => operation.Diagnostics).Where(diagnostic => diagnostic.Code == code)];
    }

    [TestMethod]
    public void DeleteSlide_NamesTheLinksAndTheSection()
    {
        using Presentation deck = Deck();
        Shape text = deck.Slides[0].Shapes.Shapes.Single(static shape => (shape as AutoShape)?.TextBody?.GetPlainText() == "to second");
        Shape click = deck.Slides[0].Shapes.Shapes.Single(static shape => (shape as AutoShape)?.TextBody?.GetPlainText() == "to third");
        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "deleteSlide", "slides": [ "@B", "@C" ] }"""));

        OperationDiagnostic[] links = Warnings(result, "PS0703");
        Assert.HasCount(2, links);
        StringAssert.StartsWith(links[0].Ref, ElementRef.Of(text).ToString(), StringComparison.Ordinal);
        Assert.AreEqual(ElementRef.Of(click).ToString(), links[1].Ref);
        OperationDiagnostic section = Warnings(result, "PSA0726").Single();
        Assert.AreEqual("section:2", section.Ref);
        StringAssert.Contains(section.Message, "empty now", StringComparison.Ordinal);
        Assert.IsFalse(string.IsNullOrEmpty(section.Hint));
        foreach (OperationDiagnostic link in links)
        {
            Assert.IsTrue(ElementRef.TryParse(link.Ref, out ElementRef? reference) && RefResolver.Default.TryResolve(deck, reference, out _, out _), "The ref " + link.Ref + " does not resolve.");
        }
    }

    [TestMethod]
    public void DeleteElement_NamesTheComments()
    {
        using Presentation deck = Deck();
        Shape shape = deck.Slides[1].Shapes.Shapes[1];
        Comment comment = deck.Slides[1].Comments.Add(deck.CommentAuthors[0], "About the text");
        comment.Anchor = new ShapeAnchor(shape.Id, null);
        ApplyResult result = Engine.Apply(deck, [new PowerSharp.AgentInterface.Operations.Shapes.DeleteElementOperation { Targets = [ElementRef.Of(shape).ToString()] }]);

        OperationDiagnostic warning = Warnings(result, "PS0709").Single();
        Assert.AreEqual(ElementRef.Of(comment).ToString(), warning.Ref);
        Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
    }

    [TestMethod]
    public void DeleteSection_NamesTheSectionThatTakesTheSlides()
    {
        using Presentation deck = Deck();
        string slides = "slide:" + deck.Slides[1].Id + ", slide:" + deck.Slides[2].Id;
        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "deleteSection", "section": "@2" }"""));

        OperationDiagnostic section = Warnings(result, "PSA0726").Single();
        Assert.AreEqual("section:1", section.Ref);
        StringAssert.Contains(section.Message, "gained " + slides, StringComparison.Ordinal);
        Assert.IsEmpty(Warnings(result, "PS0703"));
        using Presentation other = Deck();
        ApplyResult deleted = Engine.Apply(other, Read("""{ "op": "deleteSection", "section": "@2", "deleteSlides": true }"""));
        Assert.HasCount(2, Warnings(deleted, "PS0703"));
        Assert.IsEmpty(Warnings(deleted, "PSA0726"));
    }

    [TestMethod]
    public void MoveSlide_NamesTheSectionsItChanges()
    {
        using Presentation deck = Deck();
        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "moveSlide", "slides": [ "@C" ], "position": 0 }"""));

        CollectionAssert.AreEqual((string[])["section:1", "section:2"], Warnings(result, "PSA0726").Select(static warning => warning.Ref).ToArray());
        Assert.IsEmpty(Codes(Engine.Apply(Deck(), Read("""{ "op": "moveSlidesToSection", "slides": [ "@C" ], "section": "@1" }"""))), "What the operation was asked for needs no warning.");
    }
}
