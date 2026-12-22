// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Text;

/// <summary>The reference decks of the numbering tests, taken from the corpus.</summary>
internal static class NumberingReferenceDeck
{
    internal static Presentation Load(string name)
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    /// <summary>Gets the paragraphs of the one text box of a slide.</summary>
    internal static IReadOnlyList<Paragraph> Paragraphs(Slide slide)
    {
        return [.. slide.Shapes.Descendants().OfType<AutoShape>().Single().TextBody!.Paragraphs];
    }
}
