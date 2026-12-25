// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

[TestClass]
public sealed class BudgetedWriterTests
{
    private static readonly HeuristicTokenEstimator s_tokens = HeuristicTokenEstimator.Default;

    private static Presentation Deck(int slides, int paragraphs)
    {
        var presentation = Presentation.Create();
        for (int s = 0; s < slides; s++)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(
                PresetShape.Rectangle, new Rect2D(new Length(0), new Length(0), new Length(914400), new Length(914400)), "slide " + (s + 1));
            for (int p = 1; p < paragraphs; p++)
            {
                _ = shape.TextBody!.AddParagraph("paragraph " + p + " of this slide has a number of words in it");
            }
        }

        return presentation;
    }

    [TestMethod]
    public void EverySlideKeepsItsOutlineAndGetsContentInTurn()
    {
        using Presentation deck = Deck(5, 30);

        DeckView view = deck.Describe(new DescribeOptions { MaxTokens = 1200 });

        Assert.IsLessThanOrEqualTo(1200, s_tokens.Count(view.ToJson()));
        IReadOnlyList<DeckViewNode> slides = [.. view.Deck["slides"].AsArray().Select(static slide => slide.AsNode())];
        Assert.HasCount(5, slides);
        int[] paragraphs = [.. slides.Select(static slide => Paragraphs(slide))];

        // In turn, one node at a time: no slide is more than one node ahead of another.
        Assert.IsLessThanOrEqualTo(1, paragraphs.Max() - paragraphs.Min());
        Assert.IsGreaterThan(0, paragraphs.Min());
        Assert.IsLessThan(30, paragraphs.Max());
        Assert.Contains("\"truncated\":true", view.ToJson());

        // A paragraph is there whole or not at all.
        Assert.DoesNotContain("paragraph 1 of this slide has a number of words in\"", view.ToJson());
    }

    [TestMethod]
    [Requirement("FR-TXT-405")]
    public void TruncationIsDeterministicAndAFittingViewIsNotChanged()
    {
        using Presentation deck = Deck(3, 10);
        var options = new DescribeOptions { MaxTokens = 700 };

        Assert.AreEqual(deck.Describe(options).ToJson(), deck.Describe(options).ToJson());
        Assert.AreEqual(deck.Describe().ToJson(), deck.Describe(new DescribeOptions { MaxTokens = 100_000 }).ToJson());
    }

    [TestMethod]
    public void WhatStandsBesideTheSlides_LeavesRoomForTheOutlines()
    {
        // In full detail the layouts alone are larger than this budget.
        using Presentation deck = Deck(5, 3);
        int whole = s_tokens.Count(deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
        int budget = whole / 4;

        DeckView view = deck.Describe(new DescribeOptions(DetailLevel.Full) { MaxTokens = budget });

        Assert.IsLessThanOrEqualTo(budget, s_tokens.Count(view.ToJson()));
        Assert.HasCount(5, view.Deck["slides"].AsArray());
        Assert.Contains("\"truncated\":true", view.ToJson());
    }

    [TestMethod]
    public void TheCompactProfileFitsFiftySlidesIntoItsBudget()
    {
        using Presentation deck = Deck(50, 8);

        DeckView view = deck.Describe(PromptProfiles.Compact);

        Assert.IsLessThanOrEqualTo(PromptProfiles.CompactTokens, s_tokens.Count(view.ToJson()));
        Assert.AreEqual(50, view.Deck["slides"].AsArray().Count);
    }

    [TestMethod]
    public void TheDefaultEstimateCountsIdeographsAndOtherBytes()
    {
        Assert.AreEqual(0, s_tokens.Count(string.Empty));
        Assert.AreEqual(3, s_tokens.Count("abcdefghi"));
        Assert.AreEqual(3, s_tokens.Count("日本語"));
        Assert.AreEqual(2, s_tokens.Count("ab日"));
        Assert.AreEqual(1, s_tokens.Count("éé"));
    }

    private static int Paragraphs(DeckViewNode node)
    {
        int count = 0;
        var pending = new Stack<DeckViewNode>();
        pending.Push(node);
        while (pending.TryPop(out DeckViewNode? current))
        {
            foreach ((DeckViewField field, DeckViewValue value) in current.Fields)
            {
                if (!field.HoldsNodes)
                {
                    continue;
                }

                IReadOnlyList<DeckViewValue> children = value.Kind == DeckViewValueKind.Node ? [value] : value.AsArray();
                count += field.Name == "paragraphs" ? children.Count : 0;
                foreach (DeckViewValue child in children)
                {
                    pending.Push(child.AsNode());
                }
            }
        }

        return count;
    }
}
