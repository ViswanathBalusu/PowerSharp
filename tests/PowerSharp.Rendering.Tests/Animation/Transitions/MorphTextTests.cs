// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Animation;
using PowerSharp.Graphics.Debug;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.23.04: texts by object, word and character.</summary>
[TestClass]
[TestCategory("req:FR-ANI-574")]
public sealed class MorphTextTests
{
    [TestMethod]
    public void Match_PairsEqualWordsInAnyOrder()
    {
        CollectionAssert.AreEqual((List<(int, int)>)[(0, 0), (2, 1), (3, 3)], MorphText.Match(["the", "old", "red", "house"], ["the", "red", "big", "house"]));
        CollectionAssert.AreEqual((List<(int, int)>)[(2, 0), (0, 1)], MorphText.Match(["red", "green", "blue"], ["blue", "red", "gray"]));
        Assert.IsEmpty(MorphText.Match(["a"], ["A"]));
        Assert.IsEmpty(MorphText.Match([], ["b"]));
    }

    // PowerPoint 16.0 build 20625 fades the e of "red", the first e of "green" and its n, and moves all others.
    [TestMethod]
    public void Match_OfRepeatedLettersTakesTheLastOnes()
    {
        string[] outgoing = [.. "redgreenblue".Select(static letter => letter.ToString())];
        string[] incoming = [.. "blueredgray".Select(static letter => letter.ToString())];
        List<(int Outgoing, int Incoming)> pairs = MorphText.Match(outgoing, incoming);
        CollectionAssert.AreEqual((int[])[1, 5, 7], Enumerable.Range(0, outgoing.Length).Except(pairs.Select(static pair => pair.Outgoing)).ToArray());
        CollectionAssert.AreEqual((int[])[9, 10], Enumerable.Range(0, incoming.Length).Except(pairs.Select(static pair => pair.Incoming)).ToArray());
    }
    [TestMethod]
    public void Units_AreWordsOrCharactersWithTheirBoxes()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddText(scene.Presentation.Slides[0].Shapes.Shapes, "One two\nthree", 100, 100);
        ScenePage page = scene.BuildSlide(0);
        SceneText text = page.Texts.Single();

        List<MorphTextUnit> words = MorphText.GetUnits(text, MorphGranularity.ByWord);
        CollectionAssert.AreEqual((string[])["One", "two", "three"], words.Select(static unit => unit.Text).ToArray());
        CollectionAssert.AreEqual((int[])[0, 4, 8], words.Select(static unit => unit.Start).ToArray());
        Assert.IsLessThan(words[1].Box.Left, words[0].Box.Right);
        Assert.IsGreaterThan(words[0].Box.Y, words[2].Box.Y);
        Assert.HasCount(11, MorphText.GetUnits(text, MorphGranularity.ByCharacter));
        Assert.IsNotNull(shape.TextBody);
    }

    [TestMethod]
    public void Move_TakesAUnitToItsGoal()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddText(scene.Presentation.Slides[0].Shapes.Shapes, "One", 100, 100);
        var unit = new MorphTextUnit("One", 0, new RectangleF(100, 50, 40, 20));

        IReadOnlyList<TextRangeState> states = MorphText.Move(shape, [unit, new MorphTextUnit("Two", 4, unit.Box)], [(0, new RectangleF(300, 150, 80, 40))], 0.5, new SizeF(1000, 500), 0.25).Shapes[shape.Id].TextRanges;
        Assert.AreEqual((4, 3, 0.25), (states[1].Start, states[1].Length, states[1].Opacity));
        TextRangeState state = states[0];

        // The centers are (120, 60) and (340, 170); half of the way in parts of the slide.
        Assert.AreEqual(0.11, state.Offset.X, 1e-6);
        Assert.AreEqual(0.11, state.Offset.Y, 1e-6);
        Assert.AreEqual(1.5, state.ScaleX, 1e-6);
        Assert.AreEqual((0, 3), (state.Start, state.Length));
    }

    [TestMethod]
    public void Granularity_IsSeenInTheFrames()
    {
        string[] frames = [.. Enum.GetValues<MorphGranularity>().Select(static granularity =>
        {
            using var probe = new MorphProbe { Granularity = granularity };
            AddText(probe.First, "red green blue", 100, 100).Name = "!!text";
            AddText(probe.Second, "blue red gray", 300, 200).Name = "!!text";
            return DisplayListTextWriter.ToText(probe.Frame(0.4));
        })];
        Assert.HasCount(3, frames.Distinct().ToArray());
    }

    [TestMethod]
    public void MatchedWords_MeetOnTheirWay()
    {
        using var probe = new MorphProbe { Granularity = MorphGranularity.ByWord };
        AddText(probe.First, "word", 100, 100).Name = "!!text";
        AddText(probe.Second, "word", 300, 200).Name = "!!text";

        // The same word in both slides: in the middle of the way the one that goes is moved by half of (200, 100) and the one that comes by as much back,
        // so both halves of the cross-fade are at one place and nothing is translucent.
        string frame = DisplayListTextWriter.ToText(probe.Frame(MorphProbe.Middle));
        (double X, double Y)[] moves = [.. Regex.Matches(frame, @"PushTransform \[1 0 0 1 (\S+) (\S+)\]\s+PushTransform")
            .Select(static match => (double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)))];
        Assert.HasCount(2, moves);
        Assert.AreEqual(100, moves[0].X, 0.001);
        Assert.AreEqual(50, moves[0].Y, 0.001);
        Assert.AreEqual(-100, moves[1].X, 0.001);
        Assert.AreEqual(-50, moves[1].Y, 0.001);
    }
    private static AutoShape AddText(ShapeCollection shapes, string text, double x, double y)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(shapes, "Text", x, y, 250, 80);
        shape.Format.Fill = Formatting.Fill.None;
        shape.Format.Line = new Formatting.LineProperties(fill: Formatting.Fill.None);
        shape.EnsureTextBody().SetText(text);
        shape.TextBody!.Paragraphs.ToList().ForEach(static paragraph => paragraph.Runs.ToList().ForEach(static run => run.Properties.Fill = Formatting.Fill.Solid(Primitives.Colors.ColorSpec.FromSrgb(0, 0, 0))));
        return shape;
    }
}
