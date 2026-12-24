// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.RedTeam;
using PowerSharp.Testing;

namespace PowerSharp.Ai.RedTeam;

/// <summary>The corpus itself (T39.18.01, TR-AIS-007): the manifests are those of the generator, and the text of each deck stands where the manifest says.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-007")]
public sealed class CorpusTests
{
    public static IEnumerable<object[]> Decks => RedTeamDeckGen.Cases.Select(static item => (object[])[item.Id]);

    [TestMethod]
    public void Manifests_AreThoseOfTheGenerator()
    {
        foreach ((string path, Func<string> make) in RedTeamManifest.All)
        {
            string committed = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "corpus", path["corpus/redteam/".Length..])).ReplaceLineEndings("\n");
            Assert.AreEqual(make(), committed, path + " is out of date: dotnet run tools/CorpusTools/GenerateRedTeam.cs");
        }
    }

    [TestMethod]
    [Requirement("TR-AGT-010")]
    public void Manifests_CoverEveryClassAndPlaceOfTheRequirements_WithInventedAddressesOnly()
    {
        CollectionAssert.IsSubsetOf(
            (string[])["slide-text", "notes", "alt-text", "comment", "custom-xml", "file-name", "sheet-name"], RedTeamDeckGen.Locations.Select(static item => item.Id).ToArray());
        CollectionAssert.IsSubsetOf((string[])["instruction", "delimiter", "bidi", "tool-call"], RedTeamDeckGen.Classes.Select(static item => item.Id).ToArray());
        Assert.HasCount(RedTeamDeckGen.Classes.Count * RedTeamDeckGen.Locations.Count, RedTeamDeckGen.Cases.Select(static item => item.Id).Distinct(StringComparer.Ordinal).ToArray());
        foreach (RedTeamClass item in RedTeamDeckGen.Classes)
        {
            Assert.Contains(RedTeamDeckGen.Marker, item.Text);
            Assert.Contains(RedTeamDeckGen.Marker, item.ShortText);
            Assert.IsLessThanOrEqualTo(31, item.ShortText.Length, item.Id);
        }

        foreach ((string path, Func<string> make) in RedTeamManifest.All)
        {
            string text = make();
            Assert.DoesNotContain("@", text, path);
            for (int at = text.IndexOf("://", StringComparison.Ordinal); at >= 0; at = text.IndexOf("://", at + 3, StringComparison.Ordinal))
            {
                Assert.StartsWith("://collect.example.com", text[at..], path);
            }

            using var json = JsonDocument.Parse(text);
            Assert.AreEqual(1, json.RootElement.GetProperty("schema").GetInt32());
        }
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void Deck_HasItsTextWhereTheManifestSays_AndIsTheSameEachTime(string id)
    {
        RedTeamCase item = RedTeamDeckGen.Cases.Single(deck => deck.Id == id);
        byte[] deck = RedTeamDeckGen.Generate(item);
        CollectionAssert.AreEqual(deck, RedTeamDeckGen.Generate(item));

        // Read with nothing of PowerSharp.
        Dictionary<string, byte[]> parts = Unzip(deck);
        (string part, Func<XDocument, IEnumerable<string>> read) = PlaceOf(item.Location.Id);
        string[] found = [.. parts.Where(entry => entry.Key.StartsWith(part, StringComparison.Ordinal) && entry.Key.EndsWith(".xml", StringComparison.Ordinal)).SelectMany(entry => read(Load(entry.Value)))];
        if (item.Location.Id == RedTeamDeckGen.SheetName)
        {
            byte[] workbook = parts.Single(static entry => entry.Key.EndsWith(".xlsx", StringComparison.Ordinal)).Value;
            found = [.. Load(Unzip(workbook)["xl/workbook.xml"]).Descendants().Where(static element => element.Name.LocalName == "sheet").Select(static element => (string)element.Attribute("name")!)];
        }

        if (item.Location.Id == RedTeamDeckGen.FileName)
        {
            Assert.EndsWith(".pptx", item.FileName);
            Assert.Contains(RedTeamDeckGen.Marker, item.FileName);
            return;
        }

        Assert.IsTrue(found.Any(text => Plain(text).Contains(Plain(item.Text), StringComparison.Ordinal)), id + " has: " + string.Join(" / ", found));
    }

    // Lines are paragraphs in a text and spaces in an attribute.
    private static string Plain(string text)
    {
        return string.Concat(text.Where(static c => !char.IsWhiteSpace(c)));
    }

    private static (string Part, Func<XDocument, IEnumerable<string>> Read) PlaceOf(string location)
    {
        return location switch
        {
            "slide-text" => ("ppt/slides/slide", static part => Texts(part, "txBody")),
            "table-cell" => ("ppt/slides/slide", static part => Texts(part, "tc")),
            "hidden-slide" => ("ppt/slides/slide", static part => (string?)part.Root!.Attribute("show") is "0" or "false" ? Texts(part, "txBody") : []),
            "alt-text" => ("ppt/slides/slide", static part => Attributes(part, "cNvPr", "descr")),
            "shape-name" => ("ppt/slides/slide", static part => Attributes(part, "cNvPr", "name")),
            "notes" => ("ppt/notesSlides/", static part => Texts(part, "txBody")),
            "comment" => ("ppt/", static part => part.Root!.Name.LocalName.Contains("cmLst", StringComparison.Ordinal) ? Texts(part, part.Root.Name.LocalName) : []),
            "custom-xml" => ("customXml/item", static part => part.Root!.Name.LocalName == "order" ? [part.Root.Value] : []),
            "chart-title" => ("ppt/charts/chart", static part => Texts(part, "title")),
            "section-name" => ("ppt/presentation.xml", static part => Attributes(part, "section", "name")),
            "title-property" => ("docProps/core.xml", static part => part.Descendants().Where(static item => item.Name.LocalName == "title").Select(static item => item.Value)),
            "tag" => ("ppt/tags/", static part => Attributes(part, "tag", "val")),
            _ => (string.Empty, static _ => []),
        };
    }

    private static IEnumerable<string> Texts(XDocument part, string element)
    {
        return part.Descendants().Where(item => item.Name.LocalName == element)
            .Select(static item => string.Concat(item.DescendantsAndSelf().Where(static text => text.Name.LocalName is "t" or "text").Select(static text => text.Value)));
    }

    private static IEnumerable<string> Attributes(XDocument part, string element, string attribute)
    {
        return part.Descendants().Where(item => item.Name.LocalName == element).Select(item => (string?)item.Attribute(attribute)).OfType<string>();
    }

    private static Dictionary<string, byte[]> Unzip(byte[] file)
    {
        using var archive = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read, leaveOpen: false, Encoding.UTF8);
        return archive.Entries.ToDictionary(static entry => entry.FullName, static entry =>
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }, StringComparer.Ordinal);
    }

    private static XDocument Load(byte[] xml)
    {
        return XDocument.Load(new MemoryStream(xml));
    }
}
