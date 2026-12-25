// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Tables.Visual;

/// <summary>The reference deck of the built-in styles: every style with the default flags, each single flag and all flags (spec 13, TR-TBL-002).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-002")]
public sealed class BuiltInStyleReferenceManifestTests
{
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void TheDeck_HasEveryStyleInEveryVariant()
    {
        using Presentation deck = PowerPointRenders.Deck("table-render-styles");

        Assert.AreEqual(74, deck.Slides.Count);
        var styles = new HashSet<TableStyleReference>();
        foreach (Slide slide in deck.Slides)
        {
            Table[] tables = [.. slide.Shapes.Shapes.OfType<Table>()];
            Assert.AreEqual(8, tables.Length);
            TableStyleReference style = tables[0].Style;
            Assert.IsTrue(tables.All(table => table.Style == style));
            _ = styles.Add(style);
            for (int flag = 1; flag <= 6; flag++)
            {
                TableOptions o = tables[flag].Options;
                bool[] set = [o.FirstRow, o.FirstColumn, o.LastRow, o.LastColumn, o.BandedRows, o.BandedColumns];
                CollectionAssert.AreEqual(Enumerable.Range(1, 6).Select(i => i == flag).ToArray(), set);
            }

            Assert.AreEqual(new TableOptions(true, true, true, true, true, true, false), tables[7].Options);
        }

        Assert.AreEqual(74, styles.Count);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void TheReference_HasARenderForEverySlide()
    {
        CorpusFile? file = CorpusApi.Query("feature:table-render-styles-reference").FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive("The corpus cache has no PowerPoint renders of the table styles.");
        }

        using var zip = new ZipArchive(new MemoryStream(file!.ReadAllBytes()), ZipArchiveMode.Read);
        CollectionAssert.AreEquivalent(
            Enumerable.Range(1, 74).Select(static slide => $"slide{slide}.png").ToArray(), zip.Entries.Select(static entry => entry.FullName).ToArray());
    }
}
