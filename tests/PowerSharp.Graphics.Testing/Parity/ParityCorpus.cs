// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FilePath = System.IO.Path;

namespace PowerSharp.Graphics.Testing.Parity;

/// <summary>A page of the parity corpus: a slide of a deck of the corpus store.</summary>
/// <param name="Tag">The tag that finds the deck.</param>
/// <param name="Slide">The number of the slide, from 1.</param>
public sealed record ParityPage(string Tag, int Slide);

/// <summary>The pages that <c>tests/PowerSharp.Conformance/Parity/parity-corpus.json</c> adds to the conformance scenes (TR-CHR-037).</summary>
public static class ParityCorpus
{
    /// <summary>Lists the pages.</summary>
    /// <param name="repositoryRoot">The root folder of the repository.</param>
    /// <returns>The pages, deck by deck.</returns>
    public static IReadOnlyList<ParityPage> Pages(string repositoryRoot)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(FilePath.Combine(repositoryRoot, "tests", "PowerSharp.Conformance", "Parity", "parity-corpus.json")));
        return
        [
            .. file.RootElement.GetProperty("decks").EnumerateArray().SelectMany(static deck =>
            {
                string tag = deck.GetProperty("tag").GetString()!;
                return Enumerable.Range(1, deck.GetProperty("slides").GetInt32()).Select(slide => new ParityPage(tag, slide));
            }),
        ];
    }
}
