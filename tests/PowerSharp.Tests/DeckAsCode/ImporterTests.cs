// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.DeckAsCode;
using PowerSharp.Diffing;
using PowerSharp.Testing;
using PowerSharp.Tests.DeckMerge;

namespace PowerSharp.Tests.DeckAsCode;

/// <summary>What an import takes and what it refuses (T40.05.04). The files are untrusted.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-021")]
[Requirement("FR-ENH-023")]
[Requirement("FR-ENH-406")]
public sealed class ImporterTests
{
    [TestMethod]
    public void AFolder_GivesTheSameDeck_AndTheSameFilesAgain()
    {
        using var folder = new CodeFolder();
        using var second = new CodeFolder();
        using Presentation deck = CodeFolder.NewDeck();
        DeckAsCodeExporter.ToFolder(deck, folder.Path);

        using Presentation again = DeckAsCodeImporter.FromFolder(folder.Path);

        DeckDiff diff = Presentation.Diff(deck, again);
        Assert.IsTrue(diff.IsEmpty, string.Join('\n', diff.Changes));
        Assert.AreEqual("Say \"hello\" & <smile>", again.Slides[0].Notes!.Text);
        DeckAsCodeExporter.ToFolder(again, second.Path);
        SortedDictionary<string, byte[]> old = folder.Files();
        SortedDictionary<string, byte[]> young = second.Files();
        CollectionAssert.AreEqual(old.Keys.ToArray(), young.Keys.ToArray());
        Assert.IsEmpty(string.Join(',', old.Keys.Where(path => !old[path].AsSpan().SequenceEqual(young[path]))));
    }

    [TestMethod]
    public void AnEditedFile_ChangesTheDeck()
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        folder.Replace(Slide(deck, 0), "\"First point\"", "\"Edited by hand\"");
        folder.Replace(Slide(deck, 0), "\"#C86432\"", "\"accent2\"");

        using Presentation again = DeckAsCodeImporter.FromFolder(folder.Path);

        Assert.AreEqual("Edited by hand|Second point|Third point", MergeDecks.Lines(again, "Text"));
        DeckDiff diff = Presentation.Diff(deck, again);
        Assert.AreEqual(
            "First point -> Edited by hand",
            string.Join(' ', TextChanges().Select(static change => change.BeforeValue!.Value.GetString())) + " -> " + string.Join(' ', TextChanges().Select(static change => change.AfterValue!.Value.GetString())));
        Assert.AreEqual("fill", string.Join(',', diff.Changes.Except(TextChanges()).Select(static change => change.PropertyPath)));

        IEnumerable<DiffChange> TextChanges()
        {
            return diff.Changes.Where(static change => change.ElementKind == DiffElementKind.Text);
        }
    }

    [TestMethod]
    [DataRow("\"kind\": \"slide\"", "\"kind\": \"page\"", "/kind")]
    [DataRow("\"schemaVersion\": 1", "\"schemaVersion\": 2", "/schemaVersion")]
    [DataRow("\"name\": \"Opening\"", "\"nmae\": \"Opening\"", "")]
    [DataRow("\"#C86432\"", "\"red!\"", "/shapes/1/fill")]
    [DataRow("\"First point\"", "5", "/shapes/0/text/0/runs/0/text")]
    [DataRow("\"First point\"", "\"First\\u000cpoint\"", "/shapes/0")]
    [DataRow("\"name\": \"Opening\"", "\"name\": \"\\u0001\"", "/name")]
    public void AViolationOfTheSchema_NamesTheFileAndThePlace(string old, string with, string place)
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        folder.Replace(Slide(deck, 0), old, with);

        DeckAsCodeException exception = Refused(folder);

        Assert.AreEqual(Slide(deck, 0), exception.File);
        Assert.StartsWith(place, exception.JsonPointer);
        Assert.AreEqual("PSA4012", exception.Code.ToString());
    }

    [TestMethod]
    public void ADocumentWithoutTheSchemaVersion_IsRefused()
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        string text = File.ReadAllText(folder.FileOf(Slide(deck, 0)));
        File.WriteAllText(folder.FileOf(Slide(deck, 0)), text.Replace(",\n  \"schemaVersion\": 1", string.Empty, StringComparison.Ordinal));

        Assert.Contains("schemaVersion", Refused(folder).Message);
    }

    [TestMethod]
    [DataRow("slides/README.txt")]
    [DataRow("slides/1-256.json")]
    [DataRow("media/picture.png")]
    [DataRow("other.json")]
    [DataRow("other/0001-1.json")]
    public void AFileThatIsNotOfTheLayout_IsRefused(string path)
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(folder.FileOf(path))!);
        File.WriteAllText(folder.FileOf(path), "{}");

        Assert.AreEqual(path.StartsWith("other/", StringComparison.Ordinal) ? "other" : path, Refused(folder).File);
    }

    [TestMethod]
    public void FilesOfVersionControl_AreLeftAlone()
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        _ = Directory.CreateDirectory(folder.FileOf(".git"));
        File.WriteAllText(folder.FileOf(".git/config"), "x");

        using Presentation again = DeckAsCodeImporter.FromFolder(folder.Path);

        Assert.HasCount(deck.Slides.Count, again.Slides);
    }

    [TestMethod]
    [DataRow("../../etc/hosts")]
    [DataRow("/etc/hosts")]
    [DataRow("..\\\\..\\\\hosts")]
    public void AMediaNameThatIsAPath_IsRefusedByTheSchema(string name)
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        string media = Path.GetFileName(Directory.EnumerateFiles(folder.FileOf("media"), "*.png").Single());
        folder.Replace(Slide(deck, 0), media, name);

        DeckAsCodeException exception = Refused(folder);

        Assert.AreEqual(Slide(deck, 0), exception.File);
        Assert.EndsWith("/part/media", exception.JsonPointer);
    }

    [TestMethod]
    [DataRow("ppt/../../x.xml")]
    [DataRow("../x.xml")]
    public void APartNameThatLeavesThePackage_IsRefused(string name)
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        folder.Replace("deck.json", "\"ppt/slides/slide1.xml\"", "\"" + name + "\"");

        Assert.AreEqual("deck.json", Refused(folder).File);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [DataRow("deck.json")]
    [DataRow("slides")]
    [DataRow("page")]
    public void ALink_IsNotFollowed(string which)
    {
        using var folder = new CodeFolder();
        using var elsewhere = new CodeFolder();
        using Presentation deck = Export(folder);
        string path = which == "page" ? Slide(deck, 0) : which;
        string target = elsewhere.FileOf("target");
        if (which == "slides")
        {
            Directory.Move(folder.FileOf(path), target);
            _ = Directory.CreateSymbolicLink(folder.FileOf(path), target);
        }
        else
        {
            File.Move(folder.FileOf(path), target);
            _ = File.CreateSymbolicLink(folder.FileOf(path), target);
        }

        Assert.AreEqual(path, Refused(folder).File);
        Assert.AreEqual(path, Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeExporter.ToFolder(deck, folder.Path)).File);
    }

    [TestMethod]
    public void WhatIsOverALimit_IsRefused()
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);

        DeckAsCodeException files = Refused(folder, new DeckAsCodeLimits { MaxFiles = 3 });
        DeckAsCodeException json = Refused(folder, new DeckAsCodeLimits { MaxJsonBytes = 200 });
        DeckAsCodeException total = Refused(folder, new DeckAsCodeLimits { MaxTotalBytes = 20_000 });

        Assert.Contains("more files", files.Message);
        Assert.AreEqual("deck.json", json.File);
        Assert.Contains("larger", total.Message);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DeckAsCodeImporter.FromFolder(folder.Path, new DeckAsCodeLimits { MaxFiles = 0 }));
    }

    [TestMethod]
    public void ChangedMedia_AreFound()
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        string media = Directory.EnumerateFiles(folder.FileOf("media")).First();
        File.WriteAllBytes(media, [1, 2, 3]);

        Assert.AreEqual("media/" + Path.GetFileName(media), Refused(folder).File);
    }

    [TestMethod]
    [DataRow("<p:sp", "<p:sp><!DOCTYPE x [<!ENTITY e SYSTEM 'file:///etc/hosts'>]>")]
    [DataRow("\"markup\": \"<p:sld", "\"markup\": \"</scope><p:sld")]
    public void MarkupWithMoreThanItsElement_IsRefused(string old, string with)
    {
        using var folder = new CodeFolder();
        using Presentation deck = Export(folder);
        string text = File.ReadAllText(folder.FileOf(Slide(deck, 0)));
        int at = text.IndexOf(old, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, at);
        File.WriteAllText(folder.FileOf(Slide(deck, 0)), string.Concat(text.AsSpan(0, at), with, text.AsSpan(at + old.Length)));

        Assert.AreEqual(Slide(deck, 0), Refused(folder).File);
    }

    private static string Slide(Presentation deck, int index)
    {
        return $"slides/{index + 1:0000}-{deck.Slides[index].Id}.json";
    }

    private static Presentation Export(CodeFolder folder)
    {
        Presentation deck = CodeFolder.NewDeck();
        DeckAsCodeExporter.ToFolder(deck, folder.Path);
        return deck;
    }

    private static DeckAsCodeException Refused(CodeFolder folder, DeckAsCodeLimits? limits = null)
    {
        return Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromFolder(folder.Path, limits).Dispose());
    }
}
