// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;
using PowerSharp.Tools.Suites;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// The fetcher of the external suites (T36.17.01, FR-TST-373, SR-TST-009) on a repository of its own with a fixture archive, and the registry of the repository. Nothing
/// here uses the network: the downloads come from a dictionary.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-373")]
[Requirement("SR-TST-009")]
public sealed class FetchSuitesTests : IDisposable
{
    private const string Url = "https://example.org/suite.zip";

    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly List<string> _downloads = [];

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
    }

    [TestMethod]
    public async Task Archive_WithTheRecordedHash_IsCachedAndNotFetchedAgain()
    {
        using var directory = new TestTempDirectory();
        byte[] archive = Archive();
        WriteRegistry(directory.Path, $$"""{ "url": "{{Url}}", "sha256": "{{Hash(archive)}}", "cachePath": "suites/fixture/suite.zip" }""");

        Assert.AreEqual(0, await Fetch(directory.Path, archive));
        Assert.AreEqual(0, await Fetch(directory.Path, archive));

        CollectionAssert.AreEqual(new[] { Url }, _downloads);
        Assert.AreEqual("fixture: fetched suites/fixture/suite.zip\nfixture: cached\n", Text(_output));
        CollectionAssert.AreEqual(archive, Open(directory.Path).Read("fixture")[0]);
    }

    [TestMethod]
    public async Task Member_IsKeptInPlaceOfTheArchive()
    {
        using var directory = new TestTempDirectory();
        byte[] archive = Archive();
        WriteRegistry(directory.Path, $$"""{ "url": "{{Url}}", "sha256": "{{Hash(archive)}}", "member": "tests/a.txt", "memberSha256": "{{Hash("a\nb\n"u8.ToArray())}}", "cachePath": "suites/fixture/a.txt" }""");

        Assert.AreEqual(0, await Fetch(directory.Path, archive));

        ExternalSuites suites = Open(directory.Path);
        string[] expected = ["a", "b"];
        CollectionAssert.AreEqual(expected, suites.ReadLines("fixture", "a.txt").ToArray());
        Assert.IsTrue(suites.AreCached("fixture"));
        Assert.ThrowsExactly<ArgumentException>(() => suites.Read("fixture", "b.txt"));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the archive")]
    [DataRow(true, DisplayName = "the member")]
    public async Task HashMismatch_FailsAndKeepsNothing(bool isMember)
    {
        using var directory = new TestTempDirectory();
        byte[] archive = Archive();
        string wrong = new('0', 64);
        WriteRegistry(directory.Path, $$"""{ "url": "{{Url}}", "sha256": "{{(isMember ? Hash(archive) : wrong)}}", "member": "tests/a.txt", "memberSha256": "{{wrong}}", "cachePath": "suites/fixture/a.txt" }""");

        Assert.AreEqual(1, await Fetch(directory.Path, archive));

        Assert.Contains("hash mismatch", Text(_error));
        Assert.Contains(wrong, Text(_error));
        Assert.IsFalse(Directory.Exists(Path.Combine(directory.Path, "docs")));
        Assert.ThrowsExactly<SuiteNotCachedException>(() => Open(directory.Path).Read("fixture"));
    }

    [TestMethod]
    public async Task ChangedCacheFile_IsNotReadAndIsFetchedAgain()
    {
        using var directory = new TestTempDirectory();
        byte[] archive = Archive();
        WriteRegistry(directory.Path, $$"""{ "url": "{{Url}}", "sha256": "{{Hash(archive)}}", "cachePath": "suites/fixture/suite.zip" }""");
        string cached = Path.Combine(directory.Path, "docs", "standards", "cache", "suites", "fixture", "suite.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
        await File.WriteAllTextAsync(cached, "changed");

        Assert.ThrowsExactly<InvalidDataException>(() => Open(directory.Path).Read("fixture"));
        Assert.AreEqual(0, await Fetch(directory.Path, archive));
        CollectionAssert.AreEqual(archive, await File.ReadAllBytesAsync(cached));
    }

    [TestMethod]
    public async Task ArchiveOfTheCorpusStore_IsNotDownloaded()
    {
        using var directory = new TestTempDirectory();
        byte[] archive = Archive();
        WriteRegistry(directory.Path, $$"""{ "url": "{{Url}}", "sha256": "{{Hash(archive)}}", "cachePath": "suites/fixture/suite.zip" }""");
        string stored = Path.Combine(directory.Path, "corpus", ".cache", Hash(archive)[..2], Hash(archive));
        Directory.CreateDirectory(Path.GetDirectoryName(stored)!);
        await File.WriteAllBytesAsync(stored, archive);

        Assert.AreEqual(0, await Fetch(directory.Path, []));

        Assert.IsEmpty(_downloads);
        CollectionAssert.AreEqual(archive, Open(directory.Path).Read("fixture", "suite.zip"));
    }

    [TestMethod]
    public async Task CommittedFile_IsOnlyChecked()
    {
        using var directory = new TestTempDirectory();
        byte[] content = "text"u8.ToArray();
        await File.WriteAllBytesAsync(Path.Combine(directory.Path, "Test.txt"), content);
        WriteRegistry(directory.Path, $$"""{ "url": "{{Url}}", "sha256": "{{Hash(content)}}", "repositoryPath": "Test.txt" }""");

        Assert.AreEqual(0, await Fetch(directory.Path, []));
        string[] expected = ["text"];
        CollectionAssert.AreEqual(expected, Open(directory.Path).ReadLines("fixture", "Test.txt").ToArray());

        await File.WriteAllTextAsync(Path.Combine(directory.Path, "Test.txt"), "changed");
        Assert.AreEqual(1, await Fetch(directory.Path, []));
        Assert.ThrowsExactly<InvalidDataException>(() => Open(directory.Path).Read("fixture"));
        Assert.IsEmpty(_downloads);
    }

    [TestMethod]
    public async Task ArchiveWithoutAHash_IsLeftOutUntilItIsAskedForAndThenPrintsTheHash()
    {
        using var directory = new TestTempDirectory();
        byte[] archive = Archive();
        WriteRegistry(directory.Path, $$"""{ "url": "{{Url}}", "sha256": null, "cachePath": "suites/fixture/suite.zip" }""");

        Assert.AreEqual(0, await Fetch(directory.Path, archive));
        Assert.IsEmpty(_downloads);
        Assert.AreEqual(1, await Fetch(directory.Path, archive, "fixture"));

        Assert.Contains(Hash(archive), Text(_error));
        Assert.IsFalse(Directory.Exists(Path.Combine(directory.Path, "docs")));
        Assert.IsFalse(Open(directory.Path).AreCached("fixture"));
        Assert.Contains("--only fixture", Assert.ThrowsExactly<SuiteNotCachedException>(() => Open(directory.Path).Read("fixture")).Message);
    }

    [TestMethod]
    public async Task FailedDownload_UnknownSuiteAndEscapingPath_HaveTheirExitCodes()
    {
        using var directory = new TestTempDirectory();
        WriteRegistry(directory.Path, $$"""{ "url": "https://example.org/other", "sha256": "{{new string('0', 64)}}", "cachePath": "suites/fixture/suite.zip" }""");
        Assert.AreEqual(1, await Fetch(directory.Path, []));
        Assert.AreEqual(2, await Fetch(directory.Path, [], "other"));

        WriteRegistry(directory.Path, $$"""{ "url": "{{Url}}", "sha256": "{{new string('0', 64)}}", "cachePath": "../suite.zip" }""");
        Assert.AreEqual(2, await Fetch(directory.Path, Archive()));
        Assert.ThrowsExactly<InvalidDataException>(() => Open(directory.Path));
    }

    [TestMethod]
    public void Registry_HasTheSuitesOfSpec36_WithVersionAddressLicenseAndHash()
    {
        string root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
        var suites = ExternalSuites.Open(root);
        string[] required = ["ecma-376-1-strict-schemas", "ecma-376-2-opc-schemas", "ecma-376-4-transitional-schemas", "ecma-388-openxps-schemas", "pngsuite-2017jul19", "ucd-17.0.0-tests", "w3c-svg-1.1-tests"];
        Assert.IsEmpty(required.Except(suites.Names));

        using var registry = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "tests", "external-suites.json")));
        foreach (JsonElement suite in registry.RootElement.GetProperty("suites").EnumerateArray())
        {
            string name = suite.GetProperty("name").GetString()!;
            Assert.IsTrue(Uri.TryCreate(suite.GetProperty("source").GetString(), UriKind.Absolute, out _), name);
            Assert.IsGreaterThan(0, suite.GetProperty("archives").GetArrayLength(), name);
            foreach (JsonElement archive in suite.GetProperty("archives").EnumerateArray())
            {
                Assert.IsTrue(Uri.TryCreate(archive.GetProperty("url").GetString(), UriKind.Absolute, out _), name);
                Assert.AreNotEqual(archive.TryGetProperty("cachePath", out _), archive.TryGetProperty("repositoryPath", out _), name);
                string? hash = archive.GetProperty("sha256").GetString();
                Assert.IsTrue(hash is null || (hash.Length == 64 && hash.All(char.IsAsciiHexDigitLower)), name);
            }
        }
    }

    private static byte[] Archive()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using Stream entry = zip.CreateEntry("tests/a.txt").Open();
            entry.Write("a\nb\n"u8);
        }

        return stream.ToArray();
    }

    private static string Hash(byte[] content)
    {
        return Convert.ToHexStringLower(SHA256.HashData(content));
    }

    private static string Text(StringWriter writer)
    {
        return writer.ToString().ReplaceLineEndings("\n");
    }

    private static string Cache(string root)
    {
        return Path.Combine(root, "docs", "standards", "cache");
    }

    private static void WriteRegistry(string root, string archive)
    {
        string path = Path.Combine(root, "tests", "external-suites.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $$"""{ "schemaVersion": 1, "suites": [ { "name": "fixture", "version": "1", "source": "https://example.org/", "license": "MIT", "archives": [ {{archive}} ], "expectedPass": [ { "name": "a", "cases": 1 } ], "knownFailures": [ "b" ] } ] }""");
    }

    // The cache of the fixture, whatever POWERSHARP_STANDARDS_CACHE says.
    private static ExternalSuites Open(string root)
    {
        ExternalSuite suite = ExternalSuites.Open(root).Get("fixture");
        Assert.AreEqual(new ExternalSuitePass("a", 1), suite.ExpectedPass.Single());
        Assert.AreEqual("b", suite.KnownFailures.Single());
        return new ExternalSuites(Cache(root), [suite], root);
    }

    private Task<int> Fetch(string root, byte[] archive, string? only = null)
    {
        return new SuiteFetcher(root, Cache(root), Download, _output, _error).RunAsync(only);

        Task<byte[]> Download(string url)
        {
            _downloads.Add(url);
            return url == Url ? Task.FromResult(archive) : Task.FromException<byte[]>(new HttpRequestException("not found"));
        }
    }
}
