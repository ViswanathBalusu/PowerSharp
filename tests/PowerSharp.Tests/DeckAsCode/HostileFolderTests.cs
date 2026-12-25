// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.DeckAsCode;
using PowerSharp.Testing;

namespace PowerSharp.Tests.DeckAsCode;

/// <summary>
/// Folders and documents that somebody made to do harm (T40.37.05): paths, links, counts and sizes. The fuzz target <c>deck-as-code</c> tries what nobody thought of.
/// </summary>
/// <remarks>
/// The markup of <c>deck.json</c> in every folder here is no presentation, so an import that began to make a deck would fail with that. All of them are refused before, for the reason that the test names.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-406")]
public sealed class HostileFolderTests
{
    private const string Media = "4bf5122f344554c53bde2ebb8cd2b7e3d1600ad631c385a5d7cce23c7785459a.png";

    private static readonly string[] s_paths = ["../x", "../../etc/passwd", "/etc/passwd", "a/../../x", "..\\x", "C:\\x", "C:x", "\\\\server\\share\\x", "file:///etc/passwd", "%2e%2e/x", "..", ".", "", "x\0.png", "NUL", "slides/../deck.json"];

    public static IEnumerable<object[]> Paths => s_paths.Select(static path => new object[] { path });

    [TestMethod]
    public void TheFolderOfTheseTests_FailsOnlyWhenADeckIsMade()
    {
        using CodeFolder folder = Hostile();

        Assert.AreEqual("deck.json", Refused(folder).File);
        Assert.Contains("markup", Refused(folder).Message + Refused(folder).JsonPointer);
    }

    // Some editors begin a file with a byte order mark.
    [TestMethod]
    public void AByteOrderMark_IsNoError()
    {
        using CodeFolder folder = Hostile();
        string expected = Refused(folder).Message;
        foreach (string file in new[] { "deck.json", "slides/0001-256.json" })
        {
            File.WriteAllText(folder.FileOf(file), File.ReadAllText(folder.FileOf(file)), Encoding.UTF8);
        }

        Assert.AreEqual(expected, Refused(folder).Message);
    }

    [TestMethod]
    [DynamicData(nameof(Paths))]
    public void APathInTheRelationshipsOfAPage_IsRefusedByItsPlace(string path)
    {
        using CodeFolder folder = Hostile();
        Edit(folder, "slides/0001-256.json", page => page["relationships"] = new JsonArray(Relationship("image", new JsonObject { ["contentType"] = "image/png", ["media"] = path })));

        DeckAsCodeException exception = Refused(folder);

        Assert.AreEqual("slides/0001-256.json", exception.File);
        Assert.StartsWith("/relationships/0/part", exception.JsonPointer);
    }

    [TestMethod]
    [DynamicData(nameof(Paths))]
    public void APathInASingleFile_IsRefused(string path)
    {
        JsonObject page = Page();
        var pages = new JsonObject { ["schemaVersion"] = 1, ["deck"] = Deck(), ["pages"] = new JsonObject { [path] = page } };
        var media = new JsonObject { ["schemaVersion"] = 1, ["deck"] = Deck(), ["pages"] = new JsonObject { ["slides/0001-256.json"] = page.DeepClone() }, ["media"] = new JsonObject { [path] = new JsonObject { ["size"] = 1, ["data"] = "AQ==" } } };

        Assert.StartsWith("/pages", Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(pages.ToJsonString())).JsonPointer);
        Assert.StartsWith("/media", Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(media.ToJsonString())).JsonPointer);
    }

    // The host that has the media beside the document is never asked for another name than that of a hash.
    [TestMethod]
    public void TheCallbackForMedia_GetsNoPath()
    {
        var asked = new List<string>();
        var document = new JsonObject { ["schemaVersion"] = 1, ["deck"] = Deck(), ["pages"] = new JsonObject { ["slides/0001-256.json"] = Page() }, ["media"] = new JsonObject { ["../secret.png"] = new JsonObject { ["size"] = 1 } } };

        _ = Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(document.ToJsonString(), name =>
        {
            asked.Add(name);
            return null;
        }));

        Assert.IsEmpty(asked);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [DataRow("media", true)]
    [DataRow("media/" + Media, false)]
    [DataRow("slides/0002-257.json", false)]
    [DataRow("extra", true)]
    public void ALink_IsRefused_AlsoWhenItLeadsNowhereOrInACircle(string path, bool isFolder)
    {
        foreach (string target in new[] { "/etc", "/nowhere/at/all", "." })
        {
            using CodeFolder folder = Hostile();
            if (!isFolder)
            {
                _ = Directory.CreateDirectory(Path.GetDirectoryName(folder.FileOf(path))!);
            }

            _ = Directory.CreateSymbolicLink(folder.FileOf(path), target);
            try
            {
                Assert.AreEqual(path, Refused(folder).File, target);
            }
            finally
            {
                // Before the folder is deleted, so that nothing behind the link can be.
                File.Delete(folder.FileOf(path));
            }
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void MoreFilesThanTheLimit_AreRefusedByTheirNumber()
    {
        using CodeFolder folder = Hostile();
        for (int i = 0; i < DeckAsCodeLimits.Default.MaxFiles; i++)
        {
            File.WriteAllBytes(folder.FileOf(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"slides/{i + 2:0000}-{i + 257}.json")), []);
        }

        DeckAsCodeException exception = Refused(folder);

        // The empty files are no JSON, and none of them was opened.
        Assert.Contains("more files", exception.Message);
    }

    [TestMethod]
    [DataRow("slides/0001-256.json", 65L << 20)]
    [DataRow("media/" + Media, 5L << 30)]
    public void AHugeFile_IsRefusedByItsLength(string path, long length)
    {
        using CodeFolder folder = Hostile();
        _ = Directory.CreateDirectory(Path.GetDirectoryName(folder.FileOf(path))!);
        using (var stream = new FileStream(folder.FileOf(path), FileMode.OpenOrCreate))
        {
            // Without content on the usual file systems.
            stream.SetLength(length);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        DeckAsCodeException exception = Refused(folder);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(path, exception.File);
        Assert.Contains("larger", exception.Message);
        Assert.IsLessThan(8L << 20, allocated);
    }

    [TestMethod]
    public void ASingleFileOverTheLimit_IsRefusedBeforeItIsParsed()
    {
        string json = new('[', 1000);

        Assert.Contains("larger", Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(json, null, new DeckAsCodeLimits { MaxTotalBytes = 999 })).Message);
        Assert.Contains("JSON", Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(json)).Message);
    }

    [TestMethod]
    public void ManyPagesOfASingleFile_CountAsFiles()
    {
        var pages = new JsonObject();
        for (int i = 0; i < 5; i++)
        {
            pages.Add("slides/000" + (i + 1) + "-" + (256 + i) + ".json", Page(256 + i));
        }

        var document = new JsonObject { ["schemaVersion"] = 1, ["deck"] = Deck(), ["pages"] = pages };

        Assert.Contains("more files", Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(document.ToJsonString(), null, new DeckAsCodeLimits { MaxFiles = 5 })).Message);
    }

    private static CodeFolder Hostile()
    {
        var folder = new CodeFolder();
        _ = Directory.CreateDirectory(folder.FileOf("slides"));
        File.WriteAllText(folder.FileOf("deck.json"), Deck().ToJsonString());
        File.WriteAllText(folder.FileOf("slides/0001-256.json"), Page().ToJsonString());
        return folder;
    }

    private static JsonObject Deck()
    {
        return new JsonObject
        {
            ["schemaVersion"] = 1,
            ["contentType"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml",
            ["namespaces"] = Namespaces(),
            ["markup"] = "<p:presentation><not closed",
            ["slideWidth"] = 12192000,
            ["slideHeight"] = 6858000,
            ["slides"] = new JsonArray(256),
            ["relationships"] = new JsonArray(new JsonObject { ["id"] = "rId1", ["type"] = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide", ["page"] = "slide:256" }),
            ["packageRelationships"] = new JsonArray(new JsonObject { ["id"] = "rId1", ["type"] = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", ["page"] = "deck" }),
        };
    }

    private static JsonObject Page(int id = 256)
    {
        return new JsonObject
        {
            ["schemaVersion"] = 1,
            ["kind"] = "slide",
            ["id"] = id,
            ["namespaces"] = Namespaces(),
            ["markup"] = "<p:sld><p:cSld><p:spTree/></p:cSld></p:sld>",
        };
    }

    private static JsonObject Namespaces()
    {
        return new JsonObject { ["p"] = "http://schemas.openxmlformats.org/presentationml/2006/main", ["r"] = "http://schemas.openxmlformats.org/officeDocument/2006/relationships" };
    }

    private static JsonObject Relationship(string type, JsonObject part)
    {
        return new JsonObject { ["id"] = "rId1", ["type"] = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/" + type, ["part"] = part };
    }

    private static void Edit(CodeFolder folder, string path, Action<JsonNode> change)
    {
        JsonNode document = JsonNode.Parse(File.ReadAllText(folder.FileOf(path)))!;
        change(document);
        File.WriteAllText(folder.FileOf(path), document.ToJsonString());
    }

    private static DeckAsCodeException Refused(CodeFolder folder)
    {
        return Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromFolder(folder.Path).Dispose());
    }
}
