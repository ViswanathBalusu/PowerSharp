// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diffing;
using PowerSharp.Samples.DeckDiff;

namespace PowerSharp.Samples.Tests;

/// <summary>The sample of the diff and the merge (T40.39.01).</summary>
[TestClass]
public sealed class DeckDiffSampleTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TheDiff_IsWrittenAsMarkdownAndImages()
    {
        string folder = Path.Combine(TestContext.TestRunDirectory ?? Path.GetTempPath(), "deck-diff-" + Path.GetRandomFileName());
        byte[] plan = Decks.Plan();
        byte[] edited = Decks.Edit(plan, static deck =>
        {
            Decks.SetText(deck.Slides[1], "Text", "Two new offices");
            deck.Slides.RemoveAt(2);
        });

        (int changes, IReadOnlyList<string> files) = Comparison.Write(plan, edited, folder);

        // Two words of a text and a slide.
        Assert.AreEqual(3, changes);
        Assert.AreSequenceEqual(["changes.md", "slide-1.png", "slide-2.png"], [.. files]);
        string summary = File.ReadAllText(Path.Combine(folder, "changes.md"));
        Assert.Contains("\"One\" to \"Two\"", summary);
        Assert.Contains("Removed slide 3", summary);
        Assert.IsTrue(files.Skip(1).All(name => File.ReadAllBytes(Path.Combine(folder, name)).AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47])));
    }

    [TestMethod]
    public void TheMerge_TakesBothChanges_AndReportsAConflict()
    {
        byte[] plan = Decks.Plan();
        byte[] ours = Decks.Edit(plan, static deck => Decks.SetText(deck.Slides[0], "Text", "Ours"));
        byte[] theirs = Decks.Edit(plan, static deck => Decks.SetText(deck.Slides[1], "Text", "Theirs"));
        byte[] other = Decks.Edit(plan, static deck => Decks.SetText(deck.Slides[0], "Text", "Other"));

        Assert.AreSequenceEqual(["Ours", "Theirs", "Decide in May"], Comparison.Merge(plan, ours, theirs, MergePolicy.Fail).Texts!);
        (string[]? texts, IReadOnlyList<MergeConflict> conflicts) = Comparison.Merge(plan, ours, other, MergePolicy.Fail);
        Assert.IsNull(texts);
        Assert.HasCount(1, conflicts);
        Assert.AreEqual("Other", Comparison.Merge(plan, ours, other, MergePolicy.PreferTheirs).Texts![0]);
    }
}
