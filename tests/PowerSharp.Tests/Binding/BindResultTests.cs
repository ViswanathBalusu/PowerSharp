// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Binding;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>What a binding reports (T40.09.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-049")]
public sealed class BindResultTests
{
    private static Presentation Deck()
    {
        Presentation deck = BindingDecks.Create(2);
        _ = BindingDecks.AddText(deck.Slides[0], "{{long}}");
        _ = BindingDecks.AddText(deck.Slides[0], "{{short}} {{missing}}");
        _ = BindingDecks.AddText(deck.Slides[0], "a long text that no tag wrote");
        _ = BindingDecks.AddMarker(deck.Slides[1], "bind:each=items");
        _ = BindingDecks.AddText(deck.Slides[1], "{{long}}");
        return deck;
    }

    private const string Data = """{ "long": "a very long text", "short": "x", "items": [ 1, 2 ] }""";

    [TestMethod]
    public void OverflowedShapes_AreTheBoundOnesThatTheServiceSays()
    {
        using Presentation deck = Deck();

        BindResult result = BindingDecks.Bind(deck, Data, new BindOptions { Layout = new LayoutServices { TextFit = new Fit() } });

        Assert.IsTrue(result.IsOverflowMeasured);
        CollectionAssert.AreEqual(
            (ElementRef[])[ElementRef.Of(deck.Slides[0].Shapes.Shapes[0]), ElementRef.Of(deck.Slides[1].Shapes.Shapes[0]), ElementRef.Of(deck.Slides[2].Shapes.Shapes[0])],
            result.OverflowedShapes.ToArray());
    }

    [TestMethod]
    public void WithoutAService_NothingIsMeasured()
    {
        using Presentation deck = Deck();

        BindResult result = BindingDecks.Bind(deck, Data);

        Assert.IsFalse(result.IsOverflowMeasured);
        Assert.IsEmpty(result.OverflowedShapes);
        Assert.AreSame(deck, result.Presentation);
        Assert.AreEqual(new UnresolvedBinding("missing", ElementRef.Of(deck.Slides[0].Shapes.Shapes[1]).ToString()), result.UnresolvedPaths.Single());
        Assert.HasCount(2, result.CreatedSlides);
        Assert.HasCount(1, result.RemovedSlides);
    }

    private sealed class Fit : ITextFitService
    {
        public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
        {
            return new TextFitMeasurement(BindingDecks.TextOf((AutoShape)textOwner).Length > 14, Ratio.One, Ratio.Zero, Length.Zero);
        }
    }
}
