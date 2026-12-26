// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Web;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Conformance.Web;

/// <summary>The decks of the corpus and their web exports, for the checks of pages (T30.27.01, T30.27.03, T35.13.02).</summary>
internal static class WebCorpus
{
    /// <summary>Gets the names of the exports, which are the rows of the tests.</summary>
    public static IEnumerable<object[]> Exports => [["Document"], ["SlideShow"], ["SlidePerFile"], ["Html5"]];

    public static RenderOptions Rendering => new() { Fonts = TestFonts.Options, Time = new TestClock() };

    /// <summary>Loads each deck of the corpus. What cannot be loaded has no export; the loading tests cover it.</summary>
    public static IEnumerable<(string Id, Presentation Deck)> Load(CancellationToken ct)
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(static file => file.Format == "pptx" && file.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        foreach (CorpusFile file in files)
        {
            ct.ThrowIfCancellationRequested();
            Presentation deck;
            try
            {
                deck = Presentation.Load(file.CachePath);
            }
            catch (PowerSharpException)
            {
                continue;
            }

            using (deck)
            {
                yield return (file.Id, deck);
            }
        }
    }

    /// <summary>Exports a deck with everything that a page can have beside the slides.</summary>
    /// <returns>The files by their names; those that are not text are empty.</returns>
    public static Dictionary<string, string> Export(Presentation deck, string export)
    {
        var output = new MemoryExportOutput();
        if (export == "Html5")
        {
            _ = deck.SaveAsHtml5(output, new Html5ExportOptions { Rendering = Rendering, Notes = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.Below) });
        }
        else
        {
            _ = deck.SaveAsHtml(output, new HtmlExportOptions { Layout = Enum.Parse<HtmlLayout>(export), Rendering = Rendering, Notes = new HtmlNotesOptions(HtmlSidePlacement.Aside, HtmlSidePlacement.Below) });
        }

        return output.Files.ToDictionary(static file => file.Key, static file => Path.GetExtension(file.Key) is ".html" or ".css" or ".svg" or ".js" ? Encoding.UTF8.GetString(file.Value.Span) : string.Empty);
    }

    /// <summary>Gets the pages of an export, in the order of their names.</summary>
    public static IEnumerable<KeyValuePair<string, string>> PagesOf(Dictionary<string, string> files)
    {
        return files.Where(static file => file.Key.EndsWith(".html", StringComparison.Ordinal)).OrderBy(static file => file.Key, StringComparer.Ordinal);
    }
}
