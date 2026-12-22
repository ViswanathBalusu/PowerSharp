// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Animation;

/// <summary>What no standard defines stays in a timing whose other effects are edited (T20.01.03).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-ANI-009")]
[Requirement("SR-ANI-216")]
public sealed class TimingPreservationTests
{
    private static readonly XNamespace s_unknown = TimingSamples.UnknownNamespace;

    [TestMethod]
    public void UnknownContent_SurvivesTheEditOfAnotherEffect()
    {
        byte[] source = TimingParts.Deck(TimingSamples.Unknown);
        string[] before = FragmentsOf(source);
        Assert.IsGreaterThan(40, before.Length);
        using Presentation presentation = TimingParts.Load(source);
        SlideTiming timing = presentation.Slides[0].Timing!;
        TimeNode effect = timing.FindNode(9)!;
        effect.Timing.Duration = TimeValue.FromMilliseconds(750);
        ((ParallelTimeNode)effect).Timing.Behaviors.AddSet(new SlideTarget()).ToValue = new StringVariant("visible");
        timing.Builds.Add(new ParagraphBuild(3, 7));
        byte[] saved = TimingParts.Save(presentation);
        CollectionAssert.AreEqual(before, FragmentsOf(saved));
        XElement written = TimingParts.Read(saved).Values.Single();
        Assert.AreEqual("750", written.Descendants(TimingParts.P + "cTn").Single(static node => (string?)node.Attribute("id") == "9").Attribute("dur")!.Value);
        Assert.HasCount(1, written.Descendants(TimingParts.P + "set").ToArray());
        Assert.HasCount(1, written.Descendants(TimingParts.P + "bldP").Where(static entry => (string?)entry.Attribute("grpId") == "7").ToArray());
    }

    // Each unknown element with its text and each unknown attribute with its value, with the elements around it.
    private static string[] FragmentsOf(byte[] package)
    {
        XElement timing = TimingParts.Read(package).Values.Single();
        return
        [
            .. timing.DescendantsAndSelf().Where(static element => element.Name.Namespace == s_unknown).Select(static element => PathOf(element) + " " + element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)),
            .. timing.DescendantsAndSelf().Attributes().Where(static attribute => attribute.Name.Namespace == s_unknown).Select(static attribute => PathOf(attribute.Parent!) + " " + attribute),
        ];
    }

    private static string PathOf(XElement element)
    {
        return string.Join('/', element.AncestorsAndSelf().Reverse().Select(static node => node.Name.LocalName)) + " after " + ((element.PreviousNode as XElement)?.Name.LocalName ?? "nothing");
    }
}
