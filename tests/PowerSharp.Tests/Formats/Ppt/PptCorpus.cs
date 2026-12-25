// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>The decks of the corpus that PowerPoint saved in the binary format, and their conversions by PowerPoint.</summary>
internal static class PptCorpus
{
    /// <summary>Loads a deck; the test is inconclusive when the corpus does not hold it here.</summary>
    /// <param name="name">The name in the group of the team.</param>
    /// <returns>The presentation.</returns>
    internal static Presentation Load(string name)
    {
        return Presentation.Load(LoadBytes(name));
    }

    /// <summary>Gives the bytes of a deck; the test is inconclusive when the deck is not on this computer.</summary>
    /// <param name="name">The name of the deck.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] LoadBytes(string name)
    {
        CorpusFile? file = CorpusApi.Default.Files.FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }
}
