// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Web;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Benchmarks.Export;

/// <summary>T35.05.06: HTML5 (the player bundle, and a single page where the deck fits one) and Markdown exports of the M and L decks (NFR-NFR-043).</summary>
internal static class WebExportBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Export(Input.Deck(SizeClass.S), "export.html5.single.S", [], static presentation =>
        {
            using var page = new MemoryStream();
            _ = presentation.SaveAsHtml5(page);
        });

        foreach (SizeClass size in new[] { SizeClass.M, SizeClass.L })
        {
            var deck = Input.Deck(size);
            string[] budgets = size == SizeClass.M ? ["NFR-NFR-043"] : [];
            yield return Export(deck, "export.html5." + size, budgets, static presentation =>
            {
                // Files in memory rather than one page: the video of the M deck is over the limit of a single page.
                _ = presentation.SaveAsHtml5(new MemoryExportOutput(), new Html5ExportOptions { Resources = HtmlResourceMode.Link });
            });
            yield return Export(deck, "export.markdown." + size, budgets, static presentation => _ = presentation.ToMarkdown());
            yield return Export(deck, "export.markdown.llm." + size, budgets, static presentation =>
                _ = presentation.ToMarkdown(new MarkdownExportOptions { Profile = MarkdownProfile.LlmFriendly }));
        }
    }

    private static Case<Presentation> Export(Input deck, string id, string[] budgets, Action<Presentation> export)
    {
        return new Case<Presentation>(
            () => deck.Describe(id, "export", budgets),
            () => Presentation.Load(deck.Bytes),
            export);
    }
}
