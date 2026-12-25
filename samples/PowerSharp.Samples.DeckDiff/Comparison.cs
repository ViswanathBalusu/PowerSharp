// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Diffing;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Samples.DeckDiff;

/// <summary>What the sample does with the decks.</summary>
internal static class Comparison
{
    /// <summary>Compares two versions and writes <c>changes.md</c> and an image of each changed slide.</summary>
    /// <param name="before">The older version.</param>
    /// <param name="after">The newer version.</param>
    /// <param name="folder">The folder for the files; it is made when it does not exist.</param>
    /// <returns>The number of changes and the names of the files.</returns>
    internal static (int Changes, IReadOnlyList<string> Files) Write(byte[] before, byte[] after, string folder)
    {
        using Presentation old = Decks.Load(before);
        using Presentation current = Decks.Load(after);
        PowerSharp.Diffing.DeckDiff diff = Presentation.Diff(old, current);

        _ = Directory.CreateDirectory(folder);
        var files = new List<string> { "changes.md" };
        File.WriteAllText(Path.Combine(folder, files[0]), diff.ToMarkdown());
        foreach (VisionImage image in diff.RenderVisualDiff(old, current))
        {
            string name = string.Create(CultureInfo.InvariantCulture, $"slide-{files.Count}.png");
            File.WriteAllBytes(Path.Combine(folder, name), image.Data.ToArray());
            files.Add(name);
        }

        return (diff.Count, files);
    }

    /// <summary>Merges the changes of two people.</summary>
    /// <param name="plan">The version that both began with.</param>
    /// <param name="ours">Our version.</param>
    /// <param name="theirs">Their version.</param>
    /// <param name="policy">What happens where both changed the same thing.</param>
    /// <returns>The texts of the merged deck, or <see langword="null"/> when a conflict stopped the merge, and the conflicts.</returns>
    internal static (string[]? Texts, IReadOnlyList<MergeConflict> Conflicts) Merge(byte[] plan, byte[] ours, byte[] theirs, MergePolicy policy)
    {
        using Presentation start = Decks.Load(plan);
        using Presentation first = Decks.Load(ours);
        using Presentation second = Decks.Load(theirs);
        using MergeResult result = Presentation.Merge(start, first, second, new MergeOptions { Policy = policy });
        string[]? texts = result.Merged is { } merged
            ? [.. merged.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<Shapes.AutoShape>().Where(static shape => shape.Name.StartsWith("Text", StringComparison.Ordinal)).Select(static shape => string.Join('\n', shape.TextBody!.Paragraphs.Select(static paragraph => string.Concat(paragraph.Items.OfType<RichText.Run>().Select(static run => run.Text)))))]
            : null;
        return (texts, result.Conflicts);
    }
}
