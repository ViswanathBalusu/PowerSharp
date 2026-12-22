// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>
/// Every slide of the cached corpus either exports as well-formed SVG or is refused for a construct that cannot be written yet (T29.02.03).
/// </summary>
[TestClass]
public sealed class SvgCorpusExportTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(300_000)]
    public void EverySlide_IsWellFormedOrRefused()
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(f => f.Format == "pptx" && f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        int exported = 0;
        var refused = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int unreadable = 0;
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
                foreach (Slide slide in presentation.Slides)
                {
                    using var output = new MemoryStream();
                    try
                    {
                        _ = slide.SaveAsSvg(output);
                    }
                    catch (NotSupportedException refusal)
                    {
                        Assert.AreEqual(0L, output.Length);
                        refused[refusal.Message] = refused.GetValueOrDefault(refusal.Message) + 1;
                        continue;
                    }

                    output.Position = 0;
                    Assert.AreEqual("svg", XDocument.Load(output).Root!.Name.LocalName, file.Id);
                    exported++;
                }
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{files.Length} files, {unreadable} not loaded, {exported} slides exported, {refused.Values.Sum()} refused."));
        foreach ((string reason, int count) in refused)
        {
            TestContext.WriteLine(FormattableString.Invariant($"{count}: {reason}"));
        }
    }
}
