// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Privacy;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Privacy;

/// <summary>The walk over every text (T40.13.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-083")]
public sealed class TextSourceEnumeratorTests
{
    [TestMethod]
    public void EveryPlace_IsAText()
    {
        byte[] file = PiiDeck.Build();
        Assert.AreEqual(string.Join(", ", PiiDeck.Places.Order(StringComparer.Ordinal)), string.Join(", ", PiiDeck.Search(file)));
        using Presentation deck = ObjectDecks.Load(file);

        List<TextSource> sources = TextSourceEnumerator.Read(deck, null, CancellationToken.None).Sources;

        string[] missing = [.. PiiDeck.Places.Where(place => !sources.Any(source => source.Text.Contains(PiiDeck.At(place), StringComparison.Ordinal)))];
        Assert.IsEmpty(missing, string.Join(", ", missing));
    }

    [TestMethod]
    public void Pieces_LeadToTheRuns()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());

        var source = (ObjectTextSource)TextSourceEnumerator.Read(deck, null, CancellationToken.None).Sources.Single(static source => source.Place == PiiPlace.SlideText && source.Text.Contains(PiiDeck.At("split"), StringComparison.Ordinal));

        Assert.AreEqual(PiiPlace.SlideText, source.Place);
        StringAssert.StartsWith(source.Ref!.ToString(), "slide:");
        CollectionAssert.AreEqual(new[] { (0, 7), (7, 12), (19, 11) }, source.Pieces.Select(static piece => (piece.Start, piece.Length)).ToArray());
        Assert.AreEqual("Call split@pii.example.com now", source.Text);
    }

    [TestMethod]
    public void Reading_ChangesNothing()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());
        long version = deck.Version;
        byte[] before = ObjectDecks.Save(deck);

        PiiReport report = Redactor.Find(deck);

        Assert.IsGreaterThan(30, report.Count);
        Assert.AreEqual(version, deck.Version);
        CollectionAssert.AreEqual(before, ObjectDecks.Save(deck));
    }
}
