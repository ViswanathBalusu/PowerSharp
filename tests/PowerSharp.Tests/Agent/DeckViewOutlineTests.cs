// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Import;

namespace PowerSharp.Tests.Agent;

/// <summary>Tests of the Outline fields of the document model (T07.18.02).</summary>
[TestClass]
[Requirement("FR-DOM-400")]
public sealed class DeckViewOutlineTests
{
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Slides_HaveLayoutAndNotesState()
    {
        using Presentation deck = ImportDecks.Create();
        IReadOnlyList<DeckViewValue> slides = deck.Describe(new DescribeOptions(DetailLevel.Outline, IncludeHidden: true)).Deck["slides"].AsArray();
        DeckViewNode first = slides[0].AsNode();
        SlideLayout layout = deck.Slides[0].Layout!;

        Assert.AreEqual("layout:" + layout.Id, first["layout"].AsObject()["ref"].AsRef().ToString());
        Assert.AreEqual("Title and Content", first["layout"].AsObject()["name"].AsString());
        Assert.AreEqual("obj", first["layout"].AsObject()["type"].AsString());
        Assert.IsTrue(first["hasNotes"].AsBoolean());
        Assert.IsFalse(slides[1].AsNode()["hasNotes"].AsBoolean());
        Assert.IsFalse(first.TryGetField("notes", out _));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("header-footer-notes")]
    [DataRow("hyperlink-custom-show")]
    [DataRow("zoom-slide-section")]
    public void CorpusDeck_MatchesTheGolden(string name)
    {
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Fixture(name));
        Snapshot.Match(deck.Describe(new DescribeOptions(DetailLevel.Outline)).Deck.ToString(), name, ".json");
    }
}
