// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effective;

/// <summary>The cache of effective formatting and its explanations (T10.05.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-208")]
[Requirement("FR-FMT-211")]
[Requirement("NFR-FMT-007")]
public sealed class FormatCacheTests
{
    [TestMethod]
    public void OneVersion_GivesOneSnapshot_AndAMutationReplacesIt()
    {
        var deck = new FormatDeck();
        deck.Slide.Format.Fill = Fill.Solid(FormatDeck.Red);

        EffectiveShapeFormat first = deck.Slide.GetEffectiveFormat();
        Assert.AreSame(first, deck.Slide.GetEffectiveFormat());

        deck.Slide.Format.Fill = null;
        deck.Layout.Format.Fill = Fill.Solid(FormatDeck.Green);
        EffectiveShapeFormat second = deck.Slide.GetEffectiveFormat();

        Assert.AreNotSame(first, second);
        Assert.AreEqual(Fill.Solid(FormatDeck.Green), second.Fill.Value);
        Assert.AreEqual(SourceLevel.Layout, second.Fill.Source);
    }

    [TestMethod]
    public void EightReaders_AgreeOnEveryValue()
    {
        var deck = new FormatDeck();
        deck.Master.Format.Fill = Fill.Solid(FormatDeck.Blue);
        deck.Layout.Format.Line = LineProperties.Solid(FormatDeck.Green, Length.FromPoints(3));
        var seen = new ConcurrentBag<(Fill Fill, Length Width)>();

        _ = Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            for (int i = 0; i < 200; i++)
            {
                EffectiveShapeFormat format = deck.Slide.GetEffectiveFormat();
                seen.Add((format.Fill.Value, format.Line.Width.Value));
            }
        });

        Assert.HasCount(1600, seen);
        Assert.IsTrue(seen.All(static value => value.Fill.Equals(Fill.Solid(FormatDeck.Blue)) && value.Width == Length.FromPoints(3)));
    }

    [TestMethod]
    public void Explanations_ListEveryLevelOfEveryProperty()
    {
        var deck = new FormatDeck();
        deck.Layout.Format.Fill = Fill.Solid(FormatDeck.Green);
        deck.Master.Format.Fill = Fill.Solid(FormatDeck.Blue);

        System.Collections.Generic.IReadOnlyList<EffectiveExplanation> all = deck.Slide.GetEffectiveFormatExplained();

        CollectionAssert.AreEqual(
            "Fill Line.Fill Line.Width Line.Cap Line.Compound Line.Alignment Line.Dash Line.Join Line.Head Line.Tail Line.Sketch Effects Scene3D Shape3D".Split(' '),
            all.Select(static item => item.Property).ToArray());
        EffectiveExplanation fill = all[0];
        CollectionAssert.AreEqual(
            new[] { SourceLevel.Declared, SourceLevel.Layout, SourceLevel.Master, SourceLevel.ShapeStyle, SourceLevel.BuiltInDefault },
            fill.Steps.Select(static step => step.Level).ToArray());
        Assert.AreEqual(SourceLevel.Layout, fill.Source);
        Assert.AreEqual(Fill.Solid(FormatDeck.Green), fill.Value);
        Assert.AreEqual(Fill.Solid(FormatDeck.Blue), fill.Steps[2].Value);
        Assert.AreEqual(deck.Slide.Format.GetEffectiveExplained().Count, all.Count);
    }
}
