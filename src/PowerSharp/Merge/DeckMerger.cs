// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes;

namespace PowerSharp.Diffing;

/// <summary>Runs a three-way merge (spec 40 FR-ENH-006): first a trial that finds what the properties of the merge do not cover, then the merge, then the comparison of the result.</summary>
internal static class DeckMerger
{
    /// <summary>Merges two sides of a base.</summary>
    internal static MergeResult Merge(Presentation ancestor, Presentation ours, Presentation theirs, MergeOptions options)
    {
        ArgumentNullException.ThrowIfNull(ancestor);
        ArgumentNullException.ThrowIfNull(ours);
        ArgumentNullException.ThrowIfNull(theirs);
        using var savedBase = SavedDeck.Of(ancestor);
        using var savedOurs = SavedDeck.Of(ours);
        using var savedTheirs = SavedDeck.Of(theirs);
        DiffOptions diff = options.EveryChange;

        // The base that the changes are keyed by is the saved one, so that every deck of the merge went through the same save and load.
        using var baseDeck = Presentation.Load(savedBase.Bytes);
        using var theirDeck = Presentation.Load(savedTheirs.Bytes);
        var input = new MergeInput(baseDeck, theirDeck, new ChangeSet(baseDeck, theirDeck, diff), savedBase, savedTheirs);

        // What both sides changed is known after a merge; the trial needs it, so the first merge is made for that alone when there is any.
        var residues = MergeResidues.Create();
        Attempt attempt = Run(input, savedOurs, residues, options);
        try
        {
            if (attempt.Applier.BothChanged.Count > 0 || attempt.Applier.BothThemes.Count > 0)
            {
                Try(input, savedBase, attempt.Applier, residues, options);
                if (residues.Shapes.Count > 0 || residues.Themes.Count > 0)
                {
                    attempt.Dispose();
                    attempt = Run(input, savedOurs, residues, options);
                }
            }

            IReadOnlyList<MergeConflict> conflicts = attempt.Conflicts.Conflicts;
            if (conflicts.Count > 0 && options.Policy == MergePolicy.Fail)
            {
                attempt.Dispose();
                return new MergeResult(null, [], [], [.. conflicts], []);
            }

            // The merge read files without encryption. Its result is a new version of ours, so it is no less protected.
            attempt.Merged.Security.TakeProtectionOf(ours.ExistingSecurity);
            attempt.Merged.LoadedFonts = ours.LoadedFonts;
            return new MergeResult(
                attempt.Merged,
                ChangeSetBuilder.Applied(attempt.Ours.Diff, conflicts, isOurs: true),
                ChangeSetBuilder.Applied(input.TheirChanges.Diff, conflicts, isOurs: false),
                [.. conflicts],
                [.. attempt.Applier.Remapped]);
        }
        catch
        {
            attempt.Dispose();
            throw;
        }
    }

    private static Attempt Run(MergeInput input, SavedDeck savedOurs, MergeResidues residues, MergeOptions options)
    {
        var merged = Presentation.Load(savedOurs.Bytes);
        try
        {
            var ours = new ChangeSet(input.Base, merged, options.EveryChange);
            var conflicts = new ConflictResolver(options.Policy);
            var applier = new MergeApplier(input, merged, ours, savedOurs, conflicts, residues);
            applier.Run();
            using (var saved = SavedDeck.Of(merged))
            {
                applier.Verify(saved, applier.Refuse);
            }

            return new Attempt(merged, ours, conflicts, applier);
        }
        catch
        {
            merged.Dispose();
            throw;
        }
    }

    // The changes of theirs alone, on the base: what then differs from theirs has a change that the merge does not know.
    private static void Try(MergeInput input, SavedDeck savedBase, MergeApplier first, MergeResidues residues, MergeOptions options)
    {
        using var copy = Presentation.Load(savedBase.Bytes);
        var none = new ChangeSet(input.Base, copy, options.EveryChange);
        var applier = new MergeApplier(input, copy, none, savedBase, new ConflictResolver(MergePolicy.PreferTheirs), MergeResidues.Create());
        applier.Trial(first.BothChanged, first.BothThemes);
        using var saved = SavedDeck.Of(copy);
        applier.Verify(saved, check =>
        {
            _ = check.BaseShape is { } shape ? residues.Shapes.Add(shape) : residues.Themes.Add((SlideMaster)check.BasePage!);
        });
    }

    private sealed record Attempt(Presentation Merged, ChangeSet Ours, ConflictResolver Conflicts, MergeApplier Applier) : IDisposable
    {
        public void Dispose()
        {
            Merged.Dispose();
        }
    }
}
