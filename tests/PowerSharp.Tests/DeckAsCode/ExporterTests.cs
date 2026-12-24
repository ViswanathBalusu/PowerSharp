// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.DeckAsCode;
using PowerSharp.Testing;
using PowerSharp.Tests.DeckMerge;

namespace PowerSharp.Tests.DeckAsCode;

/// <summary>The folder of a deck as code (T40.05.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-020")]
[Requirement("FR-ENH-022")]
public sealed class ExporterTests
{
    [TestMethod]
    public void TheFolder_HasTheLayout_AndCanonicalJson()
    {
        using var folder = new CodeFolder();
        using Presentation deck = CodeFolder.NewDeck();
        long version = deck.Version;

        DeckAsCodeExporter.ToFolder(deck, folder.Path);

        SortedDictionary<string, byte[]> files = folder.Files();
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(string.Join(',', deck.Slides.Select(static (slide, i) => $"slides/{i + 1:0000}-{slide.Id}.json")), string.Join(',', files.Keys.Where(static path => path.StartsWith("slides/", StringComparison.Ordinal))));
        Assert.HasCount(deck.Masters.Count, files.Keys.Where(static path => path.StartsWith("masters/", StringComparison.Ordinal)).ToArray());
        Assert.HasCount(deck.Masters.Sum(static master => master.Layouts.Count), files.Keys.Where(static path => path.StartsWith("layouts/", StringComparison.Ordinal)).ToArray());
        Assert.Contains("deck.json", files.Keys);
        Assert.IsTrue(files.Keys.All(static path => path == "deck.json" || DeckCode.IsPagePath(path) || (path.StartsWith("media/", StringComparison.Ordinal) && DeckCode.IsMediaName(path[6..]))), string.Join('\n', files.Keys));
        foreach ((string path, byte[] content) in files.Where(static file => file.Key.EndsWith(".json", StringComparison.Ordinal)))
        {
            string text = Encoding.UTF8.GetString(content);
            Assert.IsTrue(text.StartsWith("{\n  \"", StringComparison.Ordinal) && text.EndsWith("\n}\n", StringComparison.Ordinal) && !text.Contains('\r'), path);
            AssertOrdered(JsonElement.Parse(text), path);
        }

        static void AssertOrdered(JsonElement element, string path)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                string[] names = [.. element.EnumerateObject().Select(static property => property.Name)];
                CollectionAssert.AreEqual(names.Order(StringComparer.Ordinal).ToArray(), names, path);
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    AssertOrdered(property.Value, path);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in element.EnumerateArray())
                {
                    AssertOrdered(item, path);
                }
            }
        }
    }

    [TestMethod]
    public void WhatPeopleEdit_IsAMember_AndNotInTheMarkup()
    {
        using var folder = new CodeFolder();
        using Presentation deck = CodeFolder.NewDeck();

        DeckAsCodeExporter.ToFolder(deck, folder.Path);

        JsonElement page = Page(folder, deck, 0);
        Assert.AreEqual("Opening", page.GetProperty("name").GetString());
        JsonElement box = page.GetProperty("shapes").EnumerateArray().Single(static shape => shape.GetProperty("name").GetString() == "Box");
        Assert.AreEqual("A box|rect|#C86432|635000", box.GetProperty("description").GetString() + "|" + box.GetProperty("geometry").GetString() + "|" + box.GetProperty("fill").GetString() + "|" + box.GetProperty("x").GetRawText());
        JsonElement run = page.GetProperty("shapes").EnumerateArray().Single(static shape => shape.GetProperty("name").GetString() == "Text").GetProperty("text")[1];
        Assert.AreEqual(1, run.GetProperty("level").GetInt32());
        Assert.AreEqual("Second point|True|24", run.GetProperty("runs")[0].GetProperty("text").GetString() + "|" + run.GetProperty("runs")[0].GetProperty("bold").GetBoolean() + "|" + run.GetProperty("runs")[0].GetProperty("size").GetRawText());
        Assert.DoesNotContain("Second point", page.GetProperty("markup").GetString()!);
        Assert.IsTrue(Page(folder, deck, 2).GetProperty("hidden").GetBoolean());
    }

    [TestMethod]
    public void AnEditOfOneSlide_ChangesOnlyItsFile()
    {
        using var before = new CodeFolder();
        using var after = new CodeFolder();
        using Presentation deck = CodeFolder.NewDeck();
        DeckAsCodeExporter.ToFolder(deck, before.Path);

        MergeDecks.TextOf(deck, "Text").Paragraphs[0].Runs.First().Text = "Changed";
        DeckAsCodeExporter.ToFolder(deck, after.Path);

        string slide = $"slides/0001-{deck.Slides[0].Id}.json";
        SortedDictionary<string, byte[]> old = before.Files();
        SortedDictionary<string, byte[]> young = after.Files();
        CollectionAssert.AreEqual(old.Keys.ToArray(), young.Keys.ToArray());

        // The number of words of the deck, which a save counts, is with the deck.
        Assert.AreEqual(Encoding.UTF8.GetString(old["deck.json"]), Encoding.UTF8.GetString(young["deck.json"]).Replace("<Words>15<", "<Words>16<", StringComparison.Ordinal));
        Assert.AreEqual("deck.json," + slide, string.Join(',', old.Keys.Where(path => !old[path].AsSpan().SequenceEqual(young[path]))));
    }

    [TestMethod]
    public void ANewSlideInFront_ChangesOnlyTheNamesOfTheOtherFiles()
    {
        using var before = new CodeFolder();
        using var after = new CodeFolder();
        using Presentation deck = CodeFolder.NewDeck();
        DeckAsCodeExporter.ToFolder(deck, before.Path);

        Slide added = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        deck.Slides.Move(added, 0);
        DeckAsCodeExporter.ToFolder(deck, after.Path);

        SortedDictionary<string, byte[]> old = before.Files();
        SortedDictionary<string, byte[]> young = after.Files();
        for (int i = 1; i < deck.Slides.Count; i++)
        {
            // The field on the notes shows the number of the slide, which is another one now.
            string expected = Encoding.UTF8.GetString(old[$"slides/{i:0000}-{deck.Slides[i].Id}.json"]).Replace($"slidenum\\\"><a:t>{i}<", $"slidenum\\\"><a:t>{i + 1}<", StringComparison.Ordinal);
            Assert.AreEqual(expected, Encoding.UTF8.GetString(young[$"slides/{i + 1:0000}-{deck.Slides[i].Id}.json"]));
        }
    }

    [TestMethod]
    public void APictureOnTwoSlides_IsOneFile()
    {
        using var folder = new CodeFolder();
        using Presentation deck = CodeFolder.NewDeck();

        DeckAsCodeExporter.ToFolder(deck, folder.Path);

        string picture = Assert.ContainsSingle(folder.Files().Keys.Where(static path => path.StartsWith("media/", StringComparison.Ordinal) && path.EndsWith(".png", StringComparison.Ordinal)));
        Assert.IsTrue(Page(folder, deck, 0).GetRawText().Contains(picture["media/".Length..], StringComparison.Ordinal) && Page(folder, deck, 2).GetRawText().Contains(picture["media/".Length..], StringComparison.Ordinal));
    }

    [TestMethod]
    public void ASecondExport_RemovesTheFilesOfWhatIsGone_AndNoOther()
    {
        using var folder = new CodeFolder();
        using Presentation deck = CodeFolder.NewDeck();
        DeckAsCodeExporter.ToFolder(deck, folder.Path);
        string gone = folder.FileOf($"slides/0003-{deck.Slides[2].Id}.json");
        File.WriteAllText(folder.FileOf(".gitattributes"), "*.json text eol=lf");
        File.WriteAllText(folder.FileOf("slides/notes.txt"), "Mine");

        deck.Slides.RemoveAt(2);
        DeckAsCodeExporter.ToFolder(deck, folder.Path);

        Assert.IsFalse(File.Exists(gone));
        Assert.IsTrue(File.Exists(folder.FileOf(".gitattributes")) && File.Exists(folder.FileOf("slides/notes.txt")));
    }

    private static JsonElement Page(CodeFolder folder, Presentation deck, int index)
    {
        return JsonElement.Parse(File.ReadAllText(folder.FileOf($"slides/{index + 1:0000}-{deck.Slides[index].Id}.json")));
    }
}
