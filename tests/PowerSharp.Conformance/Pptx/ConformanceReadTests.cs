// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The conformance classes on reading (T21.06.04, FR-PPTX-180): a Strict, a Transitional and a first-edition form of one deck load into models with the same <see cref="DeckView"/> at the full
/// level. PowerPoint saved the Strict and the Transitional form from one open presentation (<c>corpus/fixtures/conformance/New-ConformancePairs.ps1</c>, the corpus entries with the manual tags
/// <c>conformance-pair:&lt;deck&gt;</c> and <c>conformance-form:&lt;class&gt;</c>). It has no format for the first edition, so that form is made here from the Transitional one.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-PPTX-180")]
public sealed class ConformanceReadTests
{
    private const string PairTag = "conformance-pair:";
    private const string FormTag = "conformance-form:";

    private static readonly XNamespace s_mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Load_StrictAndTransitionalOfOneDeck_GiveTheSameDeckView()
    {
        foreach ((string deck, byte[] transitional, byte[] strict) in Pairs())
        {
            Assert.AreEqual(Describe(transitional, OoxmlConformance.Transitional, deck), Describe(strict, OoxmlConformance.Strict, deck), deck);
        }
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Load_TheFirstEditionFormOfADeck_GivesTheSameDeckView()
    {
        foreach ((string deck, byte[] transitional, _) in Pairs())
        {
            byte[] first = ToFirstEdition(transitional);

            Assert.AreEqual(Describe(transitional, OoxmlConformance.Transitional, deck, withSections: false), Describe(first, OoxmlConformance.Transitional, deck, withSections: false), deck);
        }
    }

    private static List<(string Deck, byte[] Transitional, byte[] Strict)> Pairs()
    {
        var pairs = new List<(string, byte[], byte[])>();
        foreach (IGrouping<string, CorpusFile> pair in CorpusApi.Query("format:pptx and not malformed")
            .Where(static file => file.IsCached && Tag(file, PairTag) is not null)
            .GroupBy(static file => Tag(file, PairTag)!)
            .OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            var forms = pair.ToDictionary(static file => Tag(file, FormTag)!);
            if (forms.TryGetValue("transitional", out CorpusFile? transitional) && forms.TryGetValue("strict", out CorpusFile? strict))
            {
                pairs.Add((pair.Key, transitional.ReadAllBytes(), strict.ReadAllBytes()));
            }
        }

        if (pairs.Count == 0)
        {
            Assert.Inconclusive("The cache has no pair of the corpus with the tag " + PairTag + "<deck>. Fill it with: " + CorpusApi.FetchCommand);
        }

        return pairs;
    }

    private static string? Tag(CorpusFile file, string prefix)
    {
        return file.ManualTags.FirstOrDefault(tag => tag.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
    }

    // The sizes of kept content count the namespace names, which differ in length between the editions.
    private static void RemoveKeptSizes(JsonNode? node)
    {
        if (node is JsonObject item)
        {
            foreach (string name in (string[])["preserved", "preservedParts"])
            {
                foreach (JsonNode? kept in item[name] as JsonArray ?? [])
                {
                    _ = kept!.AsObject().Remove("bytes");
                }
            }

            foreach (KeyValuePair<string, JsonNode?> member in item)
            {
                RemoveKeptSizes(member.Value);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? member in array)
            {
                RemoveKeptSizes(member);
            }
        }
    }

    // The version and the entity tag identify the loaded document, not its content.
    private static string Describe(byte[] package, OoxmlConformance conformance, string deck, bool withSections = true)
    {
        using var presentation = Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        Assert.AreEqual(conformance, presentation.SourceConformance, deck);
        Assert.IsEmpty(presentation.LoadReport.Repairs, deck);
        JsonObject view = JsonNode.Parse(presentation.Describe(new DescribeOptions { Detail = DetailLevel.Full }).ToJson())!.AsObject();
        Assert.IsGreaterThan(300, view.ToJsonString().Length, deck);
        _ = view.Remove("version");
        _ = view.Remove("etag");
        ConformanceClassMembers.CheckAndRemove(view, conformance, deck);
        RemoveKeptSizes(view);
        if (!withSections)
        {
            RemoveSections(view);
            RemoveLaterContent(view);
        }

        return view.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
    }

    // A first-edition file has no extension lists and no alternate content, so they are not among what is kept.
    private static void RemoveLaterContent(JsonNode? node)
    {
        if (node is JsonObject value)
        {
            if (value["preserved"] is JsonArray kept)
            {
                _ = kept.RemoveAll(static item => (string?)item!["kind"] is "extension" or "alternateContent");
                if (kept.Count == 0)
                {
                    _ = value.Remove("preserved");
                }
            }

            _ = value.Remove("unknownExtensions");

            // The creation identifiers of slides, the family of a theme, and the identifiers of table columns and rows, are stored in extension lists too.
            _ = value.Remove("creationId");
            _ = value.Remove("themeFamily");

            // The exact duration of a transition is an attribute of the 2010 namespace; the first edition only knows a speed.
            if (value["transition"] is JsonObject transition)
            {
                _ = transition.Remove("durationMs");
            }

            if (value["tableDetails"] is JsonObject details)
            {
                _ = details.Remove("columnIds");
                _ = details.Remove("rowIds");
                if (details.Count == 0)
                {
                    _ = value.Remove("tableDetails");
                }
            }

            foreach (KeyValuePair<string, JsonNode?> member in value)
            {
                RemoveLaterContent(member.Value);
            }
        }
        else if (node is JsonArray items)
        {
            foreach (JsonNode? item in items)
            {
                RemoveLaterContent(item);
            }
        }
    }

    // Sections came with PowerPoint 2010 and are stored in an extension list, so a first-edition file has none.
    private static void RemoveSections(JsonNode? node)
    {
        if (node is JsonObject value)
        {
            _ = value.Remove("sections");
            _ = value.Remove("section");
            foreach (KeyValuePair<string, JsonNode?> member in value)
            {
                RemoveSections(member.Value);
            }
        }
        else if (node is JsonArray items)
        {
            foreach (JsonNode? item in items)
            {
                RemoveSections(item);
            }
        }
    }

    // The namespaces of the first edition are those of the Transitional class. What later editions and Office versions add is in extension lists, which go, and in alternate content, of which the
    // fallback stays; the conformance attribute did not exist.
    private static byte[] ToFirstEdition(byte[] package)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(package, writable: false)))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using var content = new MemoryStream();
                using (Stream stream = entry.Open())
                {
                    stream.CopyTo(content);
                }

                byte[] bytes = content.ToArray();
                if (entry.FullName.StartsWith("ppt/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
                {
                    content.Position = 0;
                    var document = XDocument.Load(content, System.Xml.Linq.LoadOptions.PreserveWhitespace);
                    document.Root!.Attribute("conformance")?.Remove();
                    foreach (XElement block in document.Descendants(s_mc + "AlternateContent").Reverse().ToArray())
                    {
                        block.ReplaceWith(block.Element(s_mc + "Fallback")?.Nodes());
                    }

                    document.Descendants().Where(static element => element.Name.LocalName == "extLst").Remove();
                    bytes = Encoding.UTF8.GetBytes(document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
                }

                using Stream written = target.CreateEntry(entry.FullName).Open();
                written.Write(bytes);
            }
        }

        return output.ToArray();
    }
}
