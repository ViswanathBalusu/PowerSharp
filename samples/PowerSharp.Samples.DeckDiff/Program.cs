// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Compares two versions of a deck and merges the versions of two people. The files go to the folder of the first argument, or to a temporary one that is removed again.

using System.Globalization;
using PowerSharp.Diffing;
using PowerSharp.Samples.DeckDiff;

string folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "powersharp-deck-diff-" + Path.GetRandomFileName());
try
{
    byte[] plan = Decks.Plan();
    byte[] ours = Decks.Edit(plan, static deck => Decks.SetText(deck.Slides[0], "Text", "Grow by twelve percent"));
    byte[] theirs = Decks.Edit(plan, static deck =>
    {
        Decks.SetText(deck.Slides[1], "Text", "Two new offices");
        deck.Slides.RemoveAt(2);
    });

    (int changes, IReadOnlyList<string> files) = Comparison.Write(plan, theirs, folder);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{changes} changes: {string.Join(", ", files)}"));

    (string[]? texts, _) = Comparison.Merge(plan, ours, theirs, MergePolicy.Fail);
    Console.WriteLine("Merged: " + string.Join(", ", texts!));

    byte[] other = Decks.Edit(plan, static deck => Decks.SetText(deck.Slides[0], "Text", "Grow by five percent"));
    (texts, IReadOnlyList<MergeConflict> conflicts) = Comparison.Merge(plan, ours, other, MergePolicy.Fail);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Merged: {(texts is null ? "no" : "yes")}, conflicts: {conflicts.Count}"));
    (texts, _) = Comparison.Merge(plan, ours, other, MergePolicy.PreferTheirs);
    Console.WriteLine("Theirs: " + string.Join(", ", texts!));
}
finally
{
    if (args.Length == 0 && Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }
}
