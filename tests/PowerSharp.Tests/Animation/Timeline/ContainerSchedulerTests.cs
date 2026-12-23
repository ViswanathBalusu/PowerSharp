// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>How parallel, sequence and exclusive containers run their children (T20.16.03, FR-ANI-403, FR-ANI-406).</summary>
[TestClass]
public sealed class ContainerSchedulerTests
{
    // Children that show themselves by moving the box by an amount of their own while they run.
    private static string Child(string by, int duration, string condition = "<p:cond delay=\"0\"/>")
    {
        return $"<p:par><p:cTn id=\"#\" fill=\"remove\"><p:stCondLst>{condition}</p:stCondLst><p:childTnLst>{TimelineDeck.Anim("ppt_x", duration, frames: [(0, "#ppt_x+" + by), (100000, "#ppt_x+" + by)])}</p:childTnLst></p:cTn></p:par>";
    }

    private static string Container(string kind, string children, string attributes = "", string more = "")
    {
        return $"<p:{kind}><p:cTn id=\"#\" {attributes}>{more}<p:childTnLst>{children}</p:childTnLst></p:cTn></p:{kind}>";
    }

    private static string Offsets(string content, params int[] times)
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, content, "emph", 0))));
        return string.Join(" ", times.Select(time => Math.Round(timeline.At(1, time).Offset.X, 6).ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    public void Parallel_ChildrenRunTogether()
    {
        // The one that started later lies on top; when it is over the other one shows again.
        Assert.AreEqual("0.1 0.2 0.1 0", Offsets(Container("par", Child("0.1", 1000) + Child("0.2", 300, "<p:cond delay=\"200\"/>")), 100, 300, 600, 1000));
    }

    [TestMethod]
    public void Sequence_ChildrenRunOneAfterAnother()
    {
        Assert.AreEqual("0.1 0.1 0.2 0.2 0", Offsets(Container("seq", Child("0.1", 400) + Child("0.2", 300)), 0, 399, 400, 699, 700));
    }

    [TestMethod]
    public void Sequence_DelayCountsFromTheEndOfTheChildBefore()
    {
        Assert.AreEqual("0.1 0 0.2 0", Offsets(Container("seq", Child("0.1", 400) + Child("0.2", 300, "<p:cond delay=\"100\"/>")), 399, 450, 500, 800));
    }

    [TestMethod]
    public void Exclusive_ChildThatStartsEndsTheOther()
    {
        // Unlike in the parallel container the first child does not come back.
        Assert.AreEqual("0.1 0.2 0 0", Offsets(Container("excl", Child("0.1", 1000) + Child("0.2", 300, "<p:cond delay=\"200\"/>")), 100, 300, 600, 1000));
    }

    [TestMethod]
    public void Nested_AllThreeKinds()
    {
        // A sequence of a parallel container (0 to 300), an exclusive one (300 to 600, its second child from 400) and a sequence (600 to 800).
        string content = Container(
            "seq",
            Container("par", Child("0.1", 300) + Child("0.2", 100, "<p:cond delay=\"100\"/>"))
            + Container("excl", Child("0.3", 1000) + Child("0.4", 200, "<p:cond delay=\"100\"/>"))
            + Container("seq", Child("0.5", 100) + Child("0.6", 100)));

        Assert.AreEqual("0.1 0.2 0.1 0.3 0.4 0.5 0.6 0", Offsets(content, 50, 150, 250, 350, 450, 650, 750, 800));
    }

    [TestMethod]
    [DataRow("first", 200)]
    [DataRow("last", 600)]
    [DataRow("all", 600)]
    public void EndSync_DecidesWhichChildEndsTheContainer(string node, int expected)
    {
        string inner = Container("par", Child("0.1", 200) + Child("0.2", 600), more: $"<p:endSync evt=\"end\" delay=\"0\"><p:rtn val=\"{node}\"/></p:endSync>");

        Assert.AreEqual("0.2 0.3", Offsets(Container("seq", inner + Child("0.3", 100)), expected - 1, expected));
    }

    [TestMethod]
    public void EndCondition_EndsANodeEarly()
    {
        string cut = $"<p:par><p:cTn id=\"30\" fill=\"remove\"><p:endCondLst><p:cond evt=\"end\" delay=\"50\"><p:tn val=\"31\"/></p:cond></p:endCondLst><p:childTnLst>{TimelineDeck.Move(1000)}</p:childTnLst></p:cTn></p:par>";
        string other = $"<p:par><p:cTn id=\"31\"><p:childTnLst>{TimelineDeck.Visibility("visible")}{TimelineDeck.Filter("fade", 200)}</p:childTnLst></p:cTn></p:par>";

        Assert.AreEqual("0.08 0.0996 0", Offsets(cut + other, 200, 249, 250));
    }

    [TestMethod]
    public void ContainerWithADuration_CutsItsChildrenOff()
    {
        Assert.AreEqual("0.1 0.2", Offsets(Container("seq", Container("par", Child("0.1", 1000), "dur=\"250\"") + Child("0.2", 100)), 249, 250));
    }
}
