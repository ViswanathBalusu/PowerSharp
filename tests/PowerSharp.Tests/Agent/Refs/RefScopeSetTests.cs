// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>The set of refs that restricts a describe or lint call to subtrees (FR-AIX-111, FR-AIX-161): what it covers, and what lies on the path to it (T38.14.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-161")]
public sealed class RefScopeSetTests
{
    private static readonly string[] s_all =
    [
        "deck", "slide:256", "slide:257", "notes:256", "notes:257", "slide:256/shape:2", "slide:256/shape:2/text", "slide:256/shape:3", "notes:256/shape:2", "layout:256", "master:256",
    ];

    [TestMethod]
    [DataRow("deck", "deck slide:256 slide:257 notes:256 notes:257 slide:256/shape:2 slide:256/shape:2/text slide:256/shape:3 notes:256/shape:2 layout:256 master:256", "")]
    [DataRow("slide:256", "slide:256 notes:256 slide:256/shape:2 slide:256/shape:2/text slide:256/shape:3 notes:256/shape:2", "deck")]
    [DataRow("notes:256", "notes:256 notes:256/shape:2", "deck slide:256")]
    [DataRow("slide:256/shape:2", "slide:256/shape:2 slide:256/shape:2/text", "deck slide:256")]
    [DataRow("notes:256/shape:2", "notes:256/shape:2", "deck notes:256 slide:256")]
    [DataRow("layout:256", "layout:256", "deck")]
    [DataRow("slide:257 slide:256/shape:3", "slide:257 notes:257 slide:256/shape:3", "deck slide:256")]
    [DataRow("slide:999", "", "deck")]
    public void Set_CoversWhatItNamesAndBelow_AndTouchesWhatHoldsIt(string scope, string covered, string holding)
    {
        using var presentation = new Presentation();
        var set = new RefScopeSet(presentation, [.. scope.Split(' ').Select(static text => ElementRef.Parse(text))]);

        Assert.AreEqual(covered, string.Join(' ', s_all.Where(item => set.Contains(ElementRef.Parse(item)))), "covered");
        string[] touched = [.. s_all.Where(item => set.Touches(ElementRef.Parse(item)) && !set.Contains(ElementRef.Parse(item)))];
        Assert.AreEqual(holding, string.Join(' ', touched.Order(StringComparer.Ordinal)), "on the path");
    }

    [TestMethod]
    public void Set_OfASection_CoversTheSlidesOfTheSectionAndTheirNotes()
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        Slide first = presentation.Slides.Add(layout);
        Slide second = presentation.Slides.Add(layout);
        _ = presentation.Sections.Add("A", first);
        Section section = presentation.Sections.Add("B", second);

        var reference = new ElementRef(RefScope.Section((uint)section.RefNumber));
        var set = new RefScopeSet(presentation, [reference]);

        Assert.IsTrue(set.Contains(ElementRef.Of(second)));
        Assert.IsTrue(set.Touches(ElementRef.Parse(ElementRef.Of(second) + "/shape:2")));
        Assert.IsTrue(set.Contains(ElementRef.Parse("notes:" + second.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        Assert.IsTrue(set.Contains(reference));
        Assert.IsFalse(set.Contains(ElementRef.Of(first)));
        Assert.IsFalse(set.Touches(ElementRef.Of(first)));
    }
}
