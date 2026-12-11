using System.Security.Cryptography;
using System.Text;
using PowerSharp.UnicodeGen;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the pinned UCD input of tools/UnicodeGen (T12.07.01, FR-LYT-100): eng/unicode/versions.json, SHA-256
/// verification and loading. The last tests read the committed Unicode 17.0 files.
/// </summary>
[TestClass]
public sealed class UnicodeGenInputTests
{
    private const string Hash = "2e1efc1dcb59c575eedf5ccae60f95229f706ee6d031835247d843c11d96470c";

    [TestMethod]
    public void Catalog_ListsEveryFileOnceWithAnUnicodeOrgUrl()
    {
        Assert.AreEqual(UcdCatalog.Files.Count, UcdCatalog.Files.Select(f => f.Name).Distinct(StringComparer.Ordinal).Count());
        foreach (UcdFileSpec spec in UcdCatalog.Files)
        {
            Assert.AreEqual($"https://www.unicode.org/Public/17.0.0/{spec.RelativePath}", UcdCatalog.UrlFor("17.0.0", spec));
            Assert.EndsWith("/" + spec.Name, spec.RelativePath, StringComparison.Ordinal);
            Assert.AreEqual(spec.Format == UcdFormat.Values, spec.Property is not null, spec.Name);
        }
    }

    [TestMethod]
    public void Manifest_ToJson_RoundTripsAndIsDeterministic()
    {
        UcdManifest manifest = new("17.0.0", [new UcdVersionEntry("17.0.0", [new UcdFileEntry("UnicodeData.txt", "https://www.unicode.org/Public/17.0.0/ucd/UnicodeData.txt", Hash)])]);

        string json = manifest.ToJson();
        var parsed = UcdManifest.Parse(json);

        Assert.AreEqual(json, parsed.ToJson());
        Assert.AreEqual("17.0.0", parsed.Current);
        Assert.AreEqual(Hash, parsed.Find("17.0.0")!.Files[0].Sha256);
        Assert.IsNull(parsed.Find("16.0.0"));
        Assert.DoesNotContain("\r", json);
        Assert.EndsWith("}\n", json, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Manifest_With_AddsVersionsInNumericOrderAndKeepsCurrent()
    {
        UcdManifest manifest = new("17.0.0", [new UcdVersionEntry("17.0.0", [])]);

        UcdManifest updated = manifest.With(new UcdVersionEntry("9.0.0", [])).With(new UcdVersionEntry("17.1.0", []));

        AssertSequence(updated.Versions.Select(v => v.Version), "9.0.0", "17.0.0", "17.1.0");
        Assert.AreEqual("17.0.0", updated.Current);
    }

    [TestMethod]
    [DataRow("""{ "schemaVersion": 2, "current": "17.0.0", "versions": [] }""", "schemaVersion")]
    [DataRow("""{ "schemaVersion": 1, "current": "17.0.0", "versions": [] }""", "not in the list")]
    [DataRow("""{ "schemaVersion": 1, "current": "17", "versions": [ { "version": "17", "files": [] } ] }""", "17.0.0")]
    [DataRow("""{ "schemaVersion": 1, "current": "17.0.0", "versions": [ { "version": "17.0.0", "files": [] }, { "version": "17.0.0", "files": [] } ] }""", "listed twice")]
    [DataRow("""{ "schemaVersion": 1, "current": "17.0.0", "versions": [ { "version": "17.0.0", "files": [ { "name": "../x.txt", "url": "https://www.unicode.org/x", "sha256": "2e1efc1dcb59c575eedf5ccae60f95229f706ee6d031835247d843c11d96470c" } ] } ] }""", "plain file name")]
    [DataRow("""{ "schemaVersion": 1, "current": "17.0.0", "versions": [ { "version": "17.0.0", "files": [ { "name": "x.txt", "url": "http://www.unicode.org/x", "sha256": "2e1efc1dcb59c575eedf5ccae60f95229f706ee6d031835247d843c11d96470c" } ] } ] }""", "https URL")]
    [DataRow("""{ "schemaVersion": 1, "current": "17.0.0", "versions": [ { "version": "17.0.0", "files": [ { "name": "x.txt", "url": "https://example.com/x", "sha256": "2e1efc1dcb59c575eedf5ccae60f95229f706ee6d031835247d843c11d96470c" } ] } ] }""", "https URL")]
    [DataRow("""{ "schemaVersion": 1, "current": "17.0.0", "versions": [ { "version": "17.0.0", "files": [ { "name": "x.txt", "url": "https://www.unicode.org/x", "sha256": "2E1EFC1DCB59C575EEDF5CCAE60F95229F706EE6D031835247D843C11D96470C" } ] } ] }""", "lower-case hexadecimal")]
    [DataRow("""{ "schemaVersion": 1, "current": "17.0.0", "versions": [ { "version": "17.0.0", "files": [ { "name": "x.txt", "url": "https://www.unicode.org/x" } ] } ] }""", "lacks the property 'sha256'")]
    [DataRow("{ not json", "not valid JSON")]
    public void Manifest_Parse_RejectsBrokenFiles(string json, string message)
    {
        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => UcdManifest.Parse(json));

        Assert.Contains(message, exception.Message);
    }

    [TestMethod]
    public void Manifest_Parse_DuplicateFileInAVersion_Fails()
    {
        const string Json = """
            { "schemaVersion": 1, "current": "17.0.0", "versions": [ { "version": "17.0.0", "files": [
              { "name": "a.txt", "url": "https://www.unicode.org/a", "sha256": "2e1efc1dcb59c575eedf5ccae60f95229f706ee6d031835247d843c11d96470c" },
              { "name": "a.txt", "url": "https://www.unicode.org/a", "sha256": "2e1efc1dcb59c575eedf5ccae60f95229f706ee6d031835247d843c11d96470c" } ] } ] }
            """;

        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => UcdManifest.Parse(Json));

        Assert.Contains("listed twice", exception.Message);
    }

    [TestMethod]
    public void Verify_MatchingFiles_HasNoProblems()
    {
        using var folder = TempUcdFolder.Create();

        List<string> problems = UcdVerifier.Verify(folder.Path, folder.Version);

        Assert.IsEmpty(problems);
    }

    [TestMethod]
    public void Verify_ChangedMissingAndUnpinnedFiles_AreEachReported()
    {
        using var folder = TempUcdFolder.Create();
        File.AppendAllText(Path.Combine(folder.Path, "Scripts.txt"), "0041 ; Latin\n");
        File.Delete(Path.Combine(folder.Path, "LineBreak.txt"));
        UcdVersionEntry withoutBlocks = folder.Version with { Files = [.. folder.Version.Files.Where(f => f.Name != "Blocks.txt")] };

        List<string> problems = UcdVerifier.Verify(folder.Path, withoutBlocks);

        Assert.HasCount(3, problems);
        Assert.IsTrue(problems.Any(p => p.StartsWith("Scripts.txt: SHA-256 mismatch", StringComparison.Ordinal)), string.Join("\n", problems));
        Assert.IsTrue(problems.Any(p => p.StartsWith("LineBreak.txt: missing", StringComparison.Ordinal)), string.Join("\n", problems));
        Assert.IsTrue(problems.Any(p => p.StartsWith("Blocks.txt: not pinned", StringComparison.Ordinal)), string.Join("\n", problems));
    }

    [TestMethod]
    public void Load_FileWithAnotherHash_FailsBeforeParsing()
    {
        using var folder = TempUcdFolder.Create();
        File.WriteAllText(Path.Combine(folder.Path, "Scripts.txt"), "this is not a UCD file at all");

        UcdVerificationException exception = Assert.ThrowsExactly<UcdVerificationException>(() => UcdDataSet.Load(folder.Path, folder.Version));

        Assert.HasCount(1, exception.Problems);
        Assert.Contains("Scripts.txt: SHA-256 mismatch", exception.Message);
    }

    [TestMethod]
    public void Load_HeaderOfAnotherVersion_Fails()
    {
        using var folder = TempUcdFolder.Create(("Scripts.txt", "# Scripts-16.0.0.txt\n# @missing: 0000..10FFFF; Unknown\n0041 ; Latin\n"));

        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => UcdDataSet.Load(folder.Path, folder.Version));

        Assert.Contains("Scripts.txt is for Unicode 16.0.0 but versions.json pins 17.0.0", exception.Message);
    }

    [TestMethod]
    public void Load_MalformedFile_NamesTheFileAndTheLine()
    {
        using var folder = TempUcdFolder.Create(("LineBreak.txt", "# LineBreak-17.0.0.txt\n0041 AL\n"));

        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => UcdDataSet.Load(folder.Path, folder.Version));

        Assert.Contains("LineBreak.txt: line 2: expected 2 fields", exception.Message);
    }

    [TestMethod]
    public void Load_CommittedUcd17_ParsesAndIsConsistent()
    {
        string directory = Path.Combine(RepositoryRoot(), "eng", "unicode");
        var manifest = UcdManifest.Parse(File.ReadAllText(Path.Combine(directory, "versions.json"), Encoding.UTF8));
        UcdVersionEntry entry = manifest.Find("17.0.0")!;

        var data = UcdDataSet.Load(Path.Combine(directory, "17.0.0"), entry);

        Assert.AreEqual(UcdCatalog.Files.Count, entry.Files.Count);
        Assert.IsEmpty(data.CrossCheck());
        Assert.AreEqual("Uppercase_Letter", Property(data, "General_Category", 'A'));
        Assert.AreEqual("Unassigned", Property(data, "General_Category", 0x10FFFF));
        Assert.AreEqual("Latin", Property(data, "Script", 'A'));
        Assert.AreEqual("Arabic", Property(data, "Script", 0x0627));
        Assert.AreEqual("Arabic_Letter", Property(data, "Bidi_Class", 0x0627));
        Assert.AreEqual("Left_To_Right", Property(data, "Bidi_Class", 'A'), "spelled like the long name, not the short name of the data lines");
        Assert.AreEqual("Right_To_Left", Property(data, "Bidi_Class", 0x05D0));
        Assert.AreEqual("Space", Property(data, "Line_Break", ' '));
        Assert.AreEqual("Wide", Property(data, "East_Asian_Width", 0x4E00));
        Assert.AreEqual("Regional_Indicator", Property(data, "Grapheme_Cluster_Break", 0x1F1E6));
        Assert.AreEqual("Yes", Property(data, "Extended_Pictographic", 0x1F600));
        Assert.AreEqual("Yes", Property(data, "Regional_Indicator", 0x1F1E6));
        Assert.AreEqual("Yes", Property(data, "Default_Ignorable_Code_Point", 0x200B));
        Assert.AreEqual("Linker", Property(data, "InCB", 0x094D));
        Assert.AreEqual("Basic_Latin", Property(data, "Block", 'A'), "block names are the long names of PropertyValueAliases.txt");
        Assert.AreEqual("Rotated", Property(data, "Vertical_Orientation", 'A'));
        Assert.AreEqual("Yes", Property(data, "Full_Composition_Exclusion", 0x0958));
        Assert.AreEqual(0x29, data.BidiMirroringGlyphs[0x28]);
        Assert.AreEqual(new BidiBracket(0x29, 'o'), data.BidiBrackets[0x28]);
        Assert.AreEqual(230, data.UnicodeData.CombiningClass.TryGetValue(0x0301, out int ccc) ? ccc : -1);
        Assert.HasCount(1, data.SpecialCasing.Where(e => e.CodePoint == 0xDF));
        Assert.IsTrue(data.CaseFolding.Any(e => e.CodePoint == 0xDF && e.Status == 'F'));
        Assert.IsGreaterThan(1000, data.EmojiZwjSequences.Count);
        Assert.AreEqual(CodePointRange.CodeSpaceSize, data.Properties["Line_Break"].CodePointCount);
        Assert.AreEqual(2025, data.Headers["Scripts.txt"].CopyrightYear);
        Assert.IsFalse(data.Headers.Keys.Any(name => UcdCatalog.Files.Single(f => f.Name == name).Format == UcdFormat.TestData), "the generator does not parse the conformance test files");
    }

    [TestMethod]
    public void Catalog_TestDataFiles_AreTheConformanceInputsAndAreNotParsed()
    {
        string[] expected =
        [
            "BidiTest.txt", "BidiCharacterTest.txt", "NormalizationTest.txt", "LineBreakTest.txt", "GraphemeBreakTest.txt",
            "WordBreakTest.txt", "SentenceBreakTest.txt", "SentenceBreakProperty.txt", "emoji-test.txt",
        ];

        string[] actual = [.. UcdCatalog.Files.Where(f => f.Format == UcdFormat.TestData).Select(f => f.Name)];

        CollectionAssert.AreEqual(expected, actual);
        Assert.IsTrue(UcdCatalog.Files.Where(f => f.Format == UcdFormat.TestData).All(f => f.Property is null));
        Assert.AreEqual("https://www.unicode.org/Public/17.0.0/emoji/emoji-test.txt", UcdCatalog.UrlFor("17.0.0", UcdCatalog.Files.Single(f => f.Name == "emoji-test.txt")));
        Assert.AreEqual("https://www.unicode.org/Public/17.0.0/ucd/auxiliary/LineBreakTest.txt", UcdCatalog.UrlFor("17.0.0", UcdCatalog.Files.Single(f => f.Name == "LineBreakTest.txt")));
    }

    [TestMethod]
    public void Verify_TestDataFile_IsCheckedLikeEveryOtherFile()
    {
        using var folder = TempUcdFolder.Create(("NormalizationTest.txt", "this is not a UCD file at all\n"));
        Assert.IsEmpty(UcdVerifier.Verify(folder.Path, folder.Version));

        File.AppendAllText(Path.Combine(folder.Path, "NormalizationTest.txt"), "changed\n");
        File.Delete(Path.Combine(folder.Path, "emoji-test.txt"));
        List<string> problems = UcdVerifier.Verify(folder.Path, folder.Version);

        Assert.HasCount(2, problems);
        Assert.IsTrue(problems.Any(p => p.StartsWith("NormalizationTest.txt: SHA-256 mismatch", StringComparison.Ordinal)), string.Join("\n", problems));
        Assert.IsTrue(problems.Any(p => p.StartsWith("emoji-test.txt: missing", StringComparison.Ordinal)), string.Join("\n", problems));
    }

    [TestMethod]
    public void CommittedTestDataFiles_NameUnicode17InTheirHeader()
    {
        string directory = Path.Combine(RepositoryRoot(), "eng", "unicode", "17.0.0");
        foreach (UcdFileSpec spec in UcdCatalog.Files.Where(f => f.Format == UcdFormat.TestData))
        {
            string header = string.Join('\n', File.ReadLines(Path.Combine(directory, spec.Name), Encoding.UTF8).Take(12));

            // emoji-test.txt carries "# Version: 17.0" instead of the version in the file name line.
            bool names17 = header.Contains("-17.0.0.txt", StringComparison.Ordinal) || header.Contains("# Version: 17.0", StringComparison.Ordinal);
            Assert.IsTrue(names17, $"{spec.Name} does not say Unicode 17.0 in its header");
        }
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }
    private static string Property(UcdDataSet data, string property, int codePoint)
    {
        Assert.IsTrue(data.Properties[property].TryGetValue(codePoint, out string? value), $"{property} has no value for U+{codePoint:X4}");
        return value;
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>A folder with one small valid file for every catalog entry, pinned by a version entry.</summary>
    private sealed class TempUcdFolder : IDisposable
    {
        private TempUcdFolder(string path, UcdVersionEntry version)
        {
            Path = path;
            Version = version;
        }

        public string Path { get; }

        public UcdVersionEntry Version { get; }

        public static TempUcdFolder Create(params (string Name, string Content)[] overrides)
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "powersharp-unicodegen-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            List<UcdFileEntry> entries = [];
            foreach (UcdFileSpec spec in UcdCatalog.Files)
            {
                string content = overrides.FirstOrDefault(o => o.Name == spec.Name).Content ?? ContentFor(spec);
                byte[] bytes = Encoding.UTF8.GetBytes(content);
                File.WriteAllBytes(System.IO.Path.Combine(path, spec.Name), bytes);
                entries.Add(new UcdFileEntry(spec.Name, UcdCatalog.UrlFor("17.0.0", spec), Convert.ToHexStringLower(SHA256.HashData(bytes))));
            }

            // The pinned hash is of the fixture content; tests that replace a file after Create get a mismatch, tests that pass overrides are pinned with them.
            return new TempUcdFolder(path, new UcdVersionEntry("17.0.0", entries));
        }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }

        private static string ContentFor(UcdFileSpec spec)
        {
            return spec.Format switch
            {
                UcdFormat.UnicodeData => "0041;LATIN CAPITAL LETTER A;Lu;0;L;;;;;N;;;;0061;\n",
                UcdFormat.PropertyValueAliases => "bc ; L ; Left_To_Right\n",
                UcdFormat.Values => $"# {System.IO.Path.GetFileNameWithoutExtension(spec.Name)}-17.0.0.txt\n# @missing: 0000..10FFFF; X\n0041 ; Y\n",
                UcdFormat.NamedProperties => "0041 ; Alphabetic\n",
                UcdFormat.BidiMirroring => "0028; 0029\n",
                UcdFormat.BidiBrackets => "0028; 0029; o\n",
                UcdFormat.SpecialCasing => "00DF; 00DF; 0053 0073; 0053 0053;\n",
                UcdFormat.EmojiSequences => "1F468 200D 1F466 ; RGI_Emoji_ZWJ_Sequence ; family\n",
                UcdFormat.CaseFolding => "0041; C; 0061; # LATIN CAPITAL LETTER A\n",
                UcdFormat.TestData => "# " + System.IO.Path.GetFileNameWithoutExtension(spec.Name) + "-17.0.0.txt\n0041 ; not parsed by the generator\n",
                _ => throw new InvalidOperationException(spec.Format.ToString()),
            };
        }
    }
}
