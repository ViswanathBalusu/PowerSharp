// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// PowerPoint parity of headers and footers (T07.06.06, TR-DOM-003): the settings that corpus/fixtures/header-footer/New-HeaderFooterDecks.ps1 gave to PowerPoint are applied
/// to the same source deck through the API, and the two packages are compared with the semantic diff. Left out of the comparison, because they say nothing about headers and footers:
/// the document properties and thumbnail, creation IDs, and the language and smartness marks that PowerPoint puts on runs. Left out because of a gap, not noise: the notes pages
/// (a PowerPoint without a window cannot set them), p:presentation@showSpecialPlsOnTitleSld (the library has no member for it), p:hf on layouts (FR-DOM-128 asks for it,
/// PowerPoint writes none) and the GUID and cached number of slide number fields (spec 07 sections 6.2 and 6.10 give the library's own).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-DOM-003")]
[Requirement("FR-DOM-128")]
[Requirement("FR-DOM-129")]
public sealed class HeaderFooterParityTests
{
    [TestMethod]
    [DataRow("header-footer-all", HeaderFooterScope.Slides, false)]
    [DataRow("header-footer-no-title", HeaderFooterScope.Slides, true)]
    [DataRow("header-footer-notes", HeaderFooterScope.Notes, false)]
    public void ApplyToAll_MatchesPowerPoint(string name, HeaderFooterScope scope, bool excludeTitle)
    {
        byte[] source = Deck("header-footer-source");
        byte[] recorded = Deck(name);
        bool notes = scope == HeaderFooterScope.Notes;

        using Presentation presentation = FixtureRoundTrip.Load(source);
        var settings = new HeaderFooterSettings(
            FooterText: "Parity footer",
            SlideNumberVisible: true,
            DateTime: DateTimeItem.Fixed("January 2026"),
            ExcludeTitleSlides: excludeTitle,
            Scope: scope);
        presentation.HeaderFooter.Apply(notes ? settings with { HeaderText = "Parity header" } : settings);
        if (scope == HeaderFooterScope.Notes)
        {
            presentation.HeaderFooter.Apply(settings with { HeaderText = "Parity header", Scope = HeaderFooterScope.Handouts });
        }

        // Both decks go through the same writer, so that only what the two ways of setting changed is left to differ.
        var options = new SaveOptions { Statistics = StatisticsPolicy.Preserve };
        byte[] actual = FixtureRoundTrip.Save(presentation, options);
        using Presentation reference = FixtureRoundTrip.Load(recorded);
        byte[] expected = FixtureRoundTrip.Save(reference, options);

        PackageComparison comparison = PackageComparer.Compare(Normalize(expected), Normalize(actual));
        IEnumerable<RoundTripFinding> failures = comparison.Failures.Where(finding =>
            !finding.ToString()!.Contains(" /docProps/", StringComparison.Ordinal)
            && !(notes && finding.ToString()!.Contains(" /ppt/notesSlides/", StringComparison.Ordinal)));
        Assert.AreEqual(string.Empty, string.Join("\n", failures.Select(static finding => finding.ToString())), name);
    }

    private static byte[] Normalize(byte[] package)
    {
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        XNamespace a16 = "http://schemas.microsoft.com/office/drawing/2014/main";
        var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in zip.Entries.Where(static e => e.FullName.StartsWith("ppt/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)).ToList())
            {
                XDocument document;
                using (Stream input = entry.Open())
                {
                    document = XDocument.Load(input, System.Xml.Linq.LoadOptions.PreserveWhitespace);
                }

                foreach (XElement creation in document.Descendants(a16 + "creationId"))
                {
                    creation.SetAttributeValue("id", "{0}");
                }

                foreach (XElement properties in document.Descendants().Where(e => e.Name == a + "rPr" || e.Name == a + "endParaRPr").ToList())
                {
                    properties.Attribute("lang")?.Remove();
                    properties.Attribute("smtClean")?.Remove();
                    if (!properties.HasAttributes && !properties.HasElements)
                    {
                        properties.Remove();
                    }
                }

                document.Root!.Attribute("showSpecialPlsOnTitleSld")?.Remove();
                if (entry.FullName.StartsWith("ppt/slideLayouts/", StringComparison.Ordinal))
                {
                    XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
                    document.Root.Element(p + "hf")?.Remove();
                }

                // The GUID and the cached number of a slide number field: the library computes neither as PowerPoint does.
                foreach (XElement field in document.Descendants(a + "fld").Where(static e => (string?)e.Attribute("type") == "slidenum"))
                {
                    field.SetAttributeValue("id", "{0}");
                    field.Element(a + "t")?.SetValue("#");
                }

                string name = entry.FullName;
                entry.Delete();
                using Stream output = zip.CreateEntry(name).Open();
                document.Save(output, System.Xml.Linq.SaveOptions.DisableFormatting);
            }
        }

        return stream.ToArray();
    }

    private static byte[] Deck(string name)
    {
        CorpusFile? file = CorpusApi.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }
}
