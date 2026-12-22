// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>
/// Every deck of the cached corpus either exports as a consistent package or is refused for a construct that cannot be written yet (T28.02.03).
/// </summary>
[TestClass]
public sealed class XpsCorpusExportTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(300_000)]
    public void EveryDeck_IsAConsistentPackageOrRefused()
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(f => f.Format == "pptx" && f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        int exported = 0;
        int pages = 0;
        int unreadable = 0;
        var refused = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (CorpusFile file in files)
        {
            Presentation presentation;
            try
            {
                presentation = Presentation.Load(file.CachePath);
            }
            catch (PowerSharpException)
            {
                unreadable++;
                continue;
            }

            using (presentation)
            {
                using var output = new MemoryStream();
                try
                {
                    _ = presentation.SaveAsXps(output);
                }
                catch (NotSupportedException refusal)
                {
                    refused[refusal.Message] = refused.GetValueOrDefault(refusal.Message) + 1;
                    continue;
                }
                catch (XpsExportException refusal) when (refusal.Code.ToString() == "PS2801")
                {
                    refused[refusal.Message] = refused.GetValueOrDefault(refusal.Message) + 1;
                    continue;
                }

                int count = XpsTestPackage.Check(output.ToArray());
                Assert.AreEqual(presentation.Slides.Count(s => !s.Hidden), count, file.Id);
                exported++;
                pages += count;
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{files.Length} files, {unreadable} not loaded, {exported} decks exported ({pages} pages), {refused.Values.Sum()} refused."));
        foreach ((string reason, int count) in refused)
        {
            TestContext.WriteLine(FormattableString.Invariant($"{count}: {reason}"));
        }
    }
}
