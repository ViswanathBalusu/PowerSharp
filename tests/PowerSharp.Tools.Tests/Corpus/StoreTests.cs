using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.CorpusTool;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the content-addressed corpus store client and of <c>powersharp-corpus fetch</c> / <c>verify</c>
/// (T36.02.02, FR-TST-040, FR-TST-041, NFR-TST-007). No test uses the network: the HTTP backend runs against an
/// in-memory handler that behaves like object storage with signed URLs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StoreTests
{
    private const string ReadSignature = "sig=read-token";
    private const string WriteSignature = "sig=write-token";
    private static readonly FetchOptions s_noRetry = new(4, 0, TimeSpan.Zero);
    private static readonly FetchOptions s_retry = new(4, 2, TimeSpan.Zero);

    [TestMethod]
    [Requirement("FR-TST-040")]
    [Requirement("FR-TST-041")]
    public async Task LocalStore_UploadThenFetchAndVerify_RoundTrips()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(3, 3000);
        using var store = new LocalDirectoryStore(repo.StoreDirectory);
        foreach (Blob blob in blobs)
        {
            string key = await CorpusStoreClient.UploadAsync(store, repo.WriteSource(blob), CancellationToken.None);
            Assert.AreEqual(blob.Sha256, key);
            Assert.IsTrue(File.Exists(Path.Combine(repo.StoreDirectory, key[..2], key)), "the blob is stored as <aa>/<key>");
        }

        await CorpusStoreClient.UploadAsync(store, repo.WriteSource(blobs[0]), CancellationToken.None);
        repo.WriteManifest(blobs);

        RunResult result = repo.Run("--store", repo.StoreDirectory, "fetch");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual("corpus fetch: 3 files, 3 downloaded (0 resumed), 0 already in the cache, 0 errors.", result.Output.TrimEnd());
        foreach (Blob blob in blobs)
        {
            CollectionAssert.AreEqual(blob.Bytes, File.ReadAllBytes(repo.CachePath(blob)));
            Assert.IsFalse(File.Exists(repo.CachePath(blob) + ".partial"));
        }

        RunResult verify = repo.Run("verify");
        Assert.AreEqual(Cli.Success, verify.ExitCode, verify.Output);
        Assert.AreEqual("corpus verify: 3 files, 3 verified, 0 missing, 0 corrupt, 0 errors.", verify.Output.TrimEnd());

        RunResult again = repo.Run("--store", repo.StoreDirectory, "fetch");
        Assert.AreEqual("corpus fetch: 3 files, 0 downloaded (0 resumed), 3 already in the cache, 0 errors.", again.Output.TrimEnd());
    }

    [TestMethod]
    [Requirement("FR-TST-040")]
    public async Task LocalStore_WrongKeyOrUnsafeKey_StoresNothing()
    {
        using var repo = new Repo();
        Blob blob = CreateBlobs(1, 100)[0];
        string source = repo.WriteSource(blob);
        using var store = new LocalDirectoryStore(repo.StoreDirectory);
        string wrongKey = new('a', 64);

        await Assert.ThrowsAsync<StoreException>(() => store.PutAsync(wrongKey, source, CancellationToken.None));
        Assert.IsFalse(Directory.Exists(Path.Combine(repo.StoreDirectory, "aa")) && Directory.GetFileSystemEntries(Path.Combine(repo.StoreDirectory, "aa")).Length > 0, "no blob and no temporary file is left");
        await Assert.ThrowsAsync<ArgumentException>(() => store.ExistsAsync("../../etc/passwd", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => store.OpenReadAsync(blob.Sha256.ToUpperInvariant(), 0, CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Fetch_CorruptedDownload_FailsAndDeletesTheFile()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(2, 500);
        repo.WriteManifest(blobs);
        repo.PutInLocalStore(blobs[0]);
        string damaged = repo.PutInLocalStore(blobs[1]);
        byte[] wrong = [.. blobs[1].Bytes];
        wrong[100] ^= 0xFF;
        File.WriteAllBytes(damaged, wrong);

        RunResult result = repo.Run("--store", repo.StoreDirectory, "fetch");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error CAC011", result.Output);
        Assert.Contains(blobs[1].Id, result.Output);
        Assert.Contains("corpus fetch: 2 files, 1 downloaded (0 resumed), 0 already in the cache, 1 errors.", result.Output);
        Assert.IsFalse(File.Exists(repo.CachePath(blobs[1])), "a file with a wrong hash is never kept");
        Assert.IsFalse(File.Exists(repo.CachePath(blobs[1]) + ".partial"), "and neither is its partial file");
        Assert.IsTrue(File.Exists(repo.CachePath(blobs[0])), "the other file is fetched");
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Fetch_CachedFileWithWrongContent_IsReplaced()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(1, 500);
        repo.WriteManifest(blobs);
        repo.PutInLocalStore(blobs[0]);
        Directory.CreateDirectory(Path.GetDirectoryName(repo.CachePath(blobs[0]))!);
        File.WriteAllBytes(repo.CachePath(blobs[0]), [1, 2, 3]);

        RunResult result = repo.Run("--store", repo.StoreDirectory, "fetch");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        CollectionAssert.AreEqual(blobs[0].Bytes, File.ReadAllBytes(repo.CachePath(blobs[0])));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task Fetch_InterruptedDownload_KeepsThePartialFileAndTheNextRunContinuesIt()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(1, 10_000);
        repo.WriteManifest(blobs);
        using var store = new MemoryStore(blobs) { FailFirstReadAfter = 4_000 };

        FetchReport first = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual(1, first.Findings.Count);
        Assert.AreEqual("CAC012", first.Findings[0].Code);
        Assert.AreEqual(0, first.Downloaded);
        Assert.AreEqual(4_000, new FileInfo(repo.CachePath(blobs[0]) + ".partial").Length);
        Assert.IsFalse(File.Exists(repo.CachePath(blobs[0])));

        FetchReport second = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual(0, second.Findings.Count);
        Assert.AreEqual(1, second.Downloaded);
        Assert.AreEqual(1, second.Resumed);
        CollectionAssert.AreEqual(new long[] { 0, 4_000 }, store.RequestedOffsets.ToArray(), "the second request starts where the first stopped");
        CollectionAssert.AreEqual(blobs[0].Bytes, File.ReadAllBytes(repo.CachePath(blobs[0])));
        Assert.IsFalse(File.Exists(repo.CachePath(blobs[0]) + ".partial"));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task Fetch_InterruptedDownload_IsContinuedWithinTheRunWhenRetriesAllow()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(1, 10_000);
        repo.WriteManifest(blobs);
        using var store = new MemoryStore(blobs) { FailFirstReadAfter = 2_500 };

        FetchReport report = await Fetcher.RunAsync(repo.Layout, store, s_retry, CancellationToken.None);

        Assert.AreEqual(0, report.Findings.Count);
        Assert.AreEqual(1, report.Resumed);
        CollectionAssert.AreEqual(new long[] { 0, 2_500 }, store.RequestedOffsets.ToArray());
        CollectionAssert.AreEqual(blobs[0].Bytes, File.ReadAllBytes(repo.CachePath(blobs[0])));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task Fetch_DamagedPartialFile_IsDiscardedAndTheFileDownloadedAgain()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(1, 3_000);
        repo.WriteManifest(blobs);
        Directory.CreateDirectory(Path.GetDirectoryName(repo.CachePath(blobs[0]))!);
        File.WriteAllBytes(repo.CachePath(blobs[0]) + ".partial", new byte[1_000]);
        using var store = new MemoryStore(blobs);

        FetchReport report = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual(0, report.Findings.Count, string.Join('\n', report.Findings));
        Assert.AreEqual(1, report.Downloaded);
        Assert.AreEqual(0, report.Resumed, "the continued download failed its hash, so the file was fetched again");
        CollectionAssert.AreEqual(new long[] { 1_000, 0 }, store.RequestedOffsets.ToArray());
        CollectionAssert.AreEqual(blobs[0].Bytes, File.ReadAllBytes(repo.CachePath(blobs[0])));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task Fetch_StoreHasMoreBytesThanTheManifestSize_FailsAndDeletesThePartialFile()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(1, 3_000);
        repo.WriteManifest(blobs, sizeOverride: 2_000);
        using var store = new MemoryStore(blobs);

        FetchReport report = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual("CAC013", report.Findings.Single().Code);
        Assert.IsFalse(File.Exists(repo.CachePath(blobs[0])));
        Assert.IsFalse(File.Exists(repo.CachePath(blobs[0]) + ".partial"));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Fetch_FileNotInTheStore_IsReportedAndTheRestIsFetched()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(3, 200);
        repo.WriteManifest(blobs);
        repo.PutInLocalStore(blobs[0]);
        repo.PutInLocalStore(blobs[2]);

        RunResult result = repo.Run("--store", repo.StoreDirectory, "fetch");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("team-authored.json(", result.Lines[0]);
        Assert.Contains("error CAC010", result.Lines[0]);
        Assert.Contains($"{blobs[1].Id} ({blobs[1].Sha256})", result.Lines[0]);
        Assert.Contains("2 downloaded", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Fetch_RetiredEntriesAreSkippedAndBadEntriesReported()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(2, 200);
        repo.WriteManifest(blobs, retired: [blobs[1].Id]);
        repo.PutInLocalStore(blobs[0]);

        RunResult result = repo.Run("--store", repo.StoreDirectory, "fetch");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual("corpus fetch: 1 files, 1 downloaded (0 resumed), 0 already in the cache, 0 errors.", result.Output.TrimEnd());

        repo.Write("corpus/manifest/malformed.json", "{ \"group\": \"malformed\", \"entries\": [ { \"id\": \"malformed/x\", \"sha256\": \"nothex\" } ] }\n");
        repo.Write("corpus/manifest/broken.json", "{ nope");
        RunResult bad = repo.Run("--store", repo.StoreDirectory, "fetch");

        Assert.AreEqual(Cli.ValidationFailed, bad.ExitCode);
        Assert.Contains("broken.json: error CAC004", bad.Output);
        Assert.Contains("malformed.json(1): error CAC005", bad.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    [Requirement("NFR-TST-007")]
    public async Task Fetch_Parallel_IsBoundedAndTheResultDoesNotDependOnTheOrderOfCompletion()
    {
        Blob[] blobs = CreateBlobs(30, 2_000);
        string[] outputs = new string[3];
        int[] jobs = [1, 4, 16];
        for (int run = 0; run < jobs.Length; run++)
        {
            using var repo = new Repo();
            repo.WriteManifest(blobs);
            using var store = new MemoryStore(blobs) { Missing = [blobs[3].Sha256, blobs[17].Sha256], Corrupt = [blobs[8].Sha256], Gate = jobs[run] == 4 ? 4 : 0, Jitter = true };

            FetchReport report = await Fetcher.RunAsync(repo.Layout, store, new FetchOptions(jobs[run], 0, TimeSpan.Zero), CancellationToken.None);

            outputs[run] = string.Join('\n', report.Findings.Select(f => f.ToString())) + $"\n{report.Total}/{report.Downloaded}/{report.Resumed}/{report.Cached}";
            Assert.IsLessThanOrEqualTo(jobs[run], store.PeakConcurrency, "the degree of parallelism is bounded");
            if (jobs[run] == 4)
            {
                Assert.AreEqual(4, store.PeakConcurrency, "four files are downloaded at the same time");
            }

            Assert.AreEqual(27, Directory.EnumerateFiles(repo.CacheDirectory, "*", SearchOption.AllDirectories).Count(), "27 files are fetched, the 3 bad ones are not");
        }

        Assert.AreEqual(outputs[0], outputs[1]);
        Assert.AreEqual(outputs[0], outputs[2]);
        Assert.Contains("CAC010", outputs[0]);
        Assert.Contains("CAC011", outputs[0]);
        Assert.EndsWith("30/27/0/0", outputs[0]);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task Verify_ReportsMissingAndCorruptFilesAndDeletesNothing()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(3, 300);
        repo.WriteManifest(blobs);
        using var store = new MemoryStore(blobs);
        await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);
        File.WriteAllBytes(repo.CachePath(blobs[1]), [9, 9, 9]);
        File.Delete(repo.CachePath(blobs[2]));

        RunResult result = repo.Run("verify");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains($"{blobs[1].Id} ({blobs[1].Sha256}): the cached file hashes to ", result.Output);
        Assert.Contains("error CAC002", result.Output);
        Assert.Contains("error CAC001", result.Output);
        Assert.Contains("corpus verify: 3 files, 1 verified, 1 missing, 1 corrupt, 2 errors.", result.Output);
        Assert.IsTrue(File.Exists(repo.CachePath(blobs[1])), "verify does not delete");

        File.Delete(repo.CachePath(blobs[1]));
        RunResult present = repo.Run("--present-only", "verify");
        Assert.AreEqual(Cli.Success, present.ExitCode, present.Output);
        Assert.AreEqual("corpus verify: 3 files, 1 verified, 2 missing (accepted), 0 corrupt, 0 errors.", present.Output.TrimEnd());
    }

    [TestMethod]
    [Requirement("FR-TST-040")]
    public async Task HttpStore_SignedUrls_UploadAndFetch()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(2, 5_000);
        repo.WriteManifest(blobs);
        var server = new FakeObjectStore();
        using HttpCorpusStore store = server.CreateStore();

        foreach (Blob blob in blobs)
        {
            Assert.AreEqual(blob.Sha256, await CorpusStoreClient.UploadAsync(store, repo.WriteSource(blob), CancellationToken.None));
        }

        await CorpusStoreClient.UploadAsync(store, repo.WriteSource(blobs[0]), CancellationToken.None);
        Assert.AreEqual(1, server.Requests.Count(r => r.Method == HttpMethod.Put && r.Path.EndsWith(blobs[0].Sha256, StringComparison.Ordinal)), "an object that is already there is not uploaded again");
        Assert.IsTrue(server.Requests.Where(r => r.Method == HttpMethod.Put).All(r => r.Query == "?" + WriteSignature), "uploads carry the write signature");
        Assert.IsTrue(server.Requests.Where(r => r.Method == HttpMethod.Get).All(r => r.Query == "?" + ReadSignature), "reads carry the read signature");

        FetchReport report = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual(0, report.Findings.Count, string.Join('\n', report.Findings));
        Assert.AreEqual(2, report.Downloaded);
        CollectionAssert.AreEqual(blobs[1].Bytes, File.ReadAllBytes(repo.CachePath(blobs[1])));
        Assert.IsTrue(server.Requests.Any(r => r.Path == $"/bucket/{blobs[0].Sha256[..2]}/{blobs[0].Sha256}"), "objects are <base>/<aa>/<key>");
        Assert.DoesNotContain("token", store.Description, "the description never shows a signature");
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task HttpStore_InterruptedDownload_IsContinuedWithARangeRequest()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(1, 20_000);
        repo.WriteManifest(blobs);
        var server = new FakeObjectStore(blobs) { InterruptFirstGetAfter = 6_000 };
        using HttpCorpusStore store = server.CreateStore();

        FetchReport first = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual("CAC012", first.Findings.Single().Code);
        Assert.DoesNotContain("token", first.Findings.Single().Message, "a message never shows a signature");
        Assert.AreEqual(6_000, new FileInfo(repo.CachePath(blobs[0]) + ".partial").Length);

        FetchReport second = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual(0, second.Findings.Count, string.Join('\n', second.Findings));
        Assert.AreEqual(1, second.Resumed);
        Assert.AreEqual("bytes=6000-", server.Requests.Last(r => r.Method == HttpMethod.Get).Range);
        CollectionAssert.AreEqual(blobs[0].Bytes, File.ReadAllBytes(repo.CachePath(blobs[0])));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task HttpStore_ServerThatIgnoresRange_RestartsTheDownload()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(1, 8_000);
        repo.WriteManifest(blobs);
        Directory.CreateDirectory(Path.GetDirectoryName(repo.CachePath(blobs[0]))!);
        File.WriteAllBytes(repo.CachePath(blobs[0]) + ".partial", blobs[0].Bytes[..3_000]);
        var server = new FakeObjectStore(blobs) { IgnoreRange = true };
        using HttpCorpusStore store = server.CreateStore();

        FetchReport report = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual(0, report.Findings.Count, string.Join('\n', report.Findings));
        Assert.AreEqual(1, report.Downloaded);
        Assert.AreEqual(0, report.Resumed, "the whole file was sent again");
        CollectionAssert.AreEqual(blobs[0].Bytes, File.ReadAllBytes(repo.CachePath(blobs[0])));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task HttpStore_PartialFileAlreadyComplete_IsVerifiedWithoutNewData()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(1, 8_000);
        repo.WriteManifest(blobs, omitSize: true);
        Directory.CreateDirectory(Path.GetDirectoryName(repo.CachePath(blobs[0]))!);
        File.WriteAllBytes(repo.CachePath(blobs[0]) + ".partial", blobs[0].Bytes);
        var server = new FakeObjectStore(blobs);
        using HttpCorpusStore store = server.CreateStore();

        FetchReport report = await Fetcher.RunAsync(repo.Layout, store, s_noRetry, CancellationToken.None);

        Assert.AreEqual(0, report.Findings.Count, string.Join('\n', report.Findings));
        Assert.AreEqual(1, report.Resumed);
        CollectionAssert.AreEqual(blobs[0].Bytes, File.ReadAllBytes(repo.CachePath(blobs[0])));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public async Task HttpStore_NotFoundAndAccessDenied_AreReportedWithoutRetryOrSignature()
    {
        using var repo = new Repo();
        Blob[] blobs = CreateBlobs(2, 500);
        repo.WriteManifest(blobs);
        var server = new FakeObjectStore([blobs[0]]);
        using HttpCorpusStore store = server.CreateStore();

        FetchReport missing = await Fetcher.RunAsync(repo.Layout, store, s_retry, CancellationToken.None);

        Assert.AreEqual("CAC010", missing.Findings.Single().Code);
        Assert.AreEqual(1, missing.Downloaded);

        using HttpCorpusStore wrongSignature = server.CreateStore(readQuery: "sig=expired");
        using var other = new Repo();
        other.WriteManifest(blobs);
        FetchReport denied = await Fetcher.RunAsync(other.Layout, wrongSignature, s_retry, CancellationToken.None);

        Assert.IsTrue(denied.Findings.All(f => f.Code == "CAC013"), string.Join('\n', denied.Findings));
        Assert.Contains("HTTP 403", denied.Findings[0].Message);
        Assert.DoesNotContain("expired", denied.Findings[0].Message);
        Assert.AreEqual(2, server.Requests.Count(r => r.Query == "?sig=expired"), "403 is not retried");
    }

    [TestMethod]
    [Requirement("FR-TST-040")]
    public void StoreFactory_ChoosesTheBackendFromTheOptionOrTheEnvironment()
    {
        var env = new Dictionary<string, string>
        {
            ["POWERSHARP_CORPUS_STORE"] = "https://objects.example/corpus/",
            ["POWERSHARP_CORPUS_STORE_QUERY"] = "?sig=read-token",
        };
        string? Lookup(string name)
        {
            return env.GetValueOrDefault(name);
        }

        using (ICorpusStore remote = StoreFactory.Create(null, Lookup))
        {
            Assert.IsInstanceOfType<HttpCorpusStore>(remote);
            Assert.AreEqual("object store https://objects.example/corpus", remote.Description);
        }

        using (ICorpusStore local = StoreFactory.Create(Path.GetTempPath(), Lookup))
        {
            Assert.IsInstanceOfType<LocalDirectoryStore>(local);
        }

        using (ICorpusStore loopback = StoreFactory.Create("http://localhost:9000/corpus", Lookup))
        {
            Assert.IsInstanceOfType<HttpCorpusStore>(loopback);
        }

        StoreException clearText = Assert.Throws<StoreException>(() => StoreFactory.Create("http://objects.example/corpus", Lookup));
        Assert.Contains("https", clearText.Message);
        StoreException signed = Assert.Throws<StoreException>(() => StoreFactory.Create("https://objects.example/corpus?sig=abc", Lookup));
        Assert.DoesNotContain("abc", signed.Message);
        StoreException none = Assert.Throws<StoreException>(() => StoreFactory.Create(null, _ => null));
        Assert.Contains("POWERSHARP_CORPUS_STORE", none.Message);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Commands_WithoutAStoreOrWithBadOptions_AreUsageErrors()
    {
        using var repo = new Repo();
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = StoreCommands.Run("fetch", repo.Layout, new StoreOptions(), output, error, _ => null);

        Assert.AreEqual(Cli.UsageError, exitCode);
        Assert.Contains("no corpus store is configured", error.ToString());
        Assert.AreEqual(Cli.UsageError, repo.Run("--jobs", "0", "verify").ExitCode);
        Assert.AreEqual(Cli.UsageError, repo.Run("--jobs", "many", "verify").ExitCode);
        Assert.AreEqual(Cli.UsageError, repo.Run("verify", "--store").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Run("--jobs", "2", "verify").ExitCode, "an empty corpus verifies");
    }

    [TestMethod]
    [Requirement("FR-TST-040")]
    public void Cache_IsIgnoredByGit()
    {
        string? root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, ".gitignore")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        Assert.IsNotNull(root);
        string[] lines = File.ReadAllLines(Path.Combine(root, ".gitignore"));
        Assert.IsTrue(lines.Any(l => l.Trim() == "corpus/.cache/"), "corpus/.cache/ is in .gitignore");
    }

    private static Blob[] CreateBlobs(int count, int size)
    {
        var blobs = new Blob[count];
        for (int i = 0; i < count; i++)
        {
            byte[] bytes = new byte[size];
            new Random(1000 + i).NextBytes(bytes);
            blobs[i] = new Blob(
                FormattableString.Invariant($"team-authored/file-{i:D3}.bin"),
                bytes,
                Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }

        return blobs;
    }

    private sealed record Blob(string Id, byte[] Bytes, string Sha256);

    private sealed record RunResult(int ExitCode, string Output, string Error)
    {
        public string[] Lines => Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>A temporary repository with a cache directory and a local store directory.</summary>
    private sealed class Repo : IDisposable
    {
        private readonly TestTempDirectory _directory = new();

        public Repo()
        {
            Directory.CreateDirectory(_directory.GetPath("corpus", "manifest"));
        }

        public string Root => _directory.Path;

        public CorpusLayout Layout => new(Root);

        public string StoreDirectory => _directory.GetPath("store");

        public string CacheDirectory => _directory.GetPath("corpus", ".cache");

        public string WriteSource(Blob blob)
        {
            return _directory.WriteAllBytes("source/" + blob.Sha256, blob.Bytes);
        }

        public string PutInLocalStore(Blob blob)
        {
            return _directory.WriteAllBytes($"store/{blob.Sha256[..2]}/{blob.Sha256}", blob.Bytes);
        }

        public string CachePath(Blob blob)
        {
            return _directory.GetPath("corpus", ".cache", blob.Sha256[..2], blob.Sha256);
        }

        public void Write(string relativePath, string content)
        {
            _directory.WriteAllText(relativePath, content);
        }

        public void WriteManifest(IEnumerable<Blob> blobs, string[]? retired = null, long? sizeOverride = null, bool omitSize = false)
        {
            StringBuilder json = new();
            json.Append("{\n  \"group\": \"team-authored\",\n  \"entries\": [\n");
            bool first = true;
            foreach (Blob blob in blobs.OrderBy(b => b.Id, StringComparer.Ordinal))
            {
                json.Append(first ? string.Empty : ",\n");
                first = false;
                string status = retired is not null && retired.Contains(blob.Id) ? "retired" : "active";
                string size = omitSize ? string.Empty : FormattableString.Invariant($"\"size\": {sizeOverride ?? blob.Bytes.Length}, ");
                json.Append(FormattableString.Invariant($"    {{ \"id\": \"{blob.Id}\", \"sha256\": \"{blob.Sha256}\", {size}\"status\": \"{status}\" }}"));
            }

            json.Append("\n  ]\n}\n");
            Write("corpus/manifest/team-authored.json", json.ToString());
        }

        public RunResult Run(params string[] args)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            int exitCode = Cli.Run(["--root", Root, .. args], output, error, Root);
            return new RunResult(exitCode, output.ToString(), error.ToString());
        }

        public void Dispose()
        {
            _directory.Dispose();
        }
    }

    /// <summary>An in-memory backend with failure injection.</summary>
    private sealed class MemoryStore : ICorpusStore
    {
        private readonly Dictionary<string, byte[]> _blobs;
        private readonly ConcurrentQueue<long> _offsets = new();
        private readonly TaskCompletionSource _gateOpen = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _active;
        private int _peak;
        private int _reads;

        public MemoryStore(IEnumerable<Blob> blobs)
        {
            _blobs = blobs.ToDictionary(b => b.Sha256, b => b.Bytes, StringComparer.Ordinal);
        }

        public string Description => "memory store";

        /// <summary>Gets or sets the number of bytes after which the first read fails with an I/O error.</summary>
        public int? FailFirstReadAfter { get; set; }

        public HashSet<string> Missing { get; init; } = [];

        public HashSet<string> Corrupt { get; init; } = [];

        /// <summary>Gets or sets the number of reads that must be open at the same time before any continues; 0 for none.</summary>
        public int Gate { get; set; }

        public bool Jitter { get; set; }

        public int PeakConcurrency => Volatile.Read(ref _peak);

        public IReadOnlyCollection<long> RequestedOffsets => _offsets;

        public Task<bool> ExistsAsync(string sha256, CancellationToken cancellationToken)
        {
            return Task.FromResult(_blobs.ContainsKey(sha256));
        }

        public async Task<BlobRead> OpenReadAsync(string sha256, long offset, CancellationToken cancellationToken)
        {
            _offsets.Enqueue(offset);
            int active = Interlocked.Increment(ref _active);
            int peak;
            do
            {
                peak = Volatile.Read(ref _peak);
            }
            while (active > peak && Interlocked.CompareExchange(ref _peak, active, peak) != peak);

            if (Gate > 0 && active >= Gate)
            {
                _gateOpen.TrySetResult();
            }

            if (Gate > 0)
            {
                await Task.WhenAny(_gateOpen.Task, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken));
            }

            if (Jitter)
            {
                await Task.Delay(Convert.ToInt32(sha256[0].ToString(), 16) + 1, cancellationToken);
            }

            if (Missing.Contains(sha256) || !_blobs.TryGetValue(sha256, out byte[]? bytes))
            {
                Interlocked.Decrement(ref _active);
                throw new BlobNotFoundException(FormattableString.Invariant($"{sha256} is not in the {Description}"));
            }

            if (Corrupt.Contains(sha256))
            {
                bytes = [.. bytes];
                bytes[0] ^= 0x55;
            }

            ReadOnlyMemory<byte> slice = bytes.AsMemory((int)Math.Min(offset, bytes.Length));
            int? failAfter = Interlocked.Increment(ref _reads) == 1 ? FailFirstReadAfter : null;
            return new BlobRead(new ChunkStream(slice, failAfter, () => Interlocked.Decrement(ref _active)), offset);
        }

        public Task PutAsync(string sha256, string sourcePath, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }
    }

    /// <summary>A read-only stream over memory that can fail with an I/O error after a number of bytes.</summary>
    private sealed class ChunkStream : Stream
    {
        private readonly ReadOnlyMemory<byte> _data;
        private readonly int? _failAfter;
        private readonly Action _onDispose;
        private int _position;
        private bool _disposed;

        public ChunkStream(ReadOnlyMemory<byte> data, int? failAfter, Action onDispose)
        {
            _data = data;
            _failAfter = failAfter;
            _onDispose = onDispose;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            if (_failAfter is int limit && _position >= limit)
            {
                throw new IOException("the connection was reset");
            }

            int available = _data.Length - _position;
            if (_failAfter is int cut)
            {
                available = Math.Min(available, cut - _position);
            }

            int count = Math.Min(Math.Min(buffer.Length, available), 1_000);
            _data.Span.Slice(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(Read(buffer.Span));
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                _onDispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed record RecordedRequest(HttpMethod Method, string Path, string Query, string? Range);

    /// <summary>An in-memory HTTP object storage: GET with Range, PUT, signed query strings, 403 and 404.</summary>
    private sealed class FakeObjectStore
    {
        private readonly ConcurrentDictionary<string, byte[]> _objects = new(StringComparer.Ordinal);
        private readonly ConcurrentQueue<RecordedRequest> _requests = new();
        private int _gets;

        public FakeObjectStore(IEnumerable<Blob>? blobs = null)
        {
            foreach (Blob blob in blobs ?? [])
            {
                _objects[$"/bucket/{blob.Sha256[..2]}/{blob.Sha256}"] = blob.Bytes;
            }
        }

        public int? InterruptFirstGetAfter { get; set; }

        public bool IgnoreRange { get; set; }

        public IReadOnlyCollection<RecordedRequest> Requests => _requests;

        public HttpCorpusStore CreateStore(string readQuery = ReadSignature)
        {
            return new HttpCorpusStore(new HttpClient(new Handler(this)), true, new Uri("https://store.test/bucket"), readQuery, WriteSignature);
        }

        private HttpResponseMessage Respond(HttpRequestMessage request)
        {
            Uri uri = request.RequestUri!;
            RangeHeaderValue? range = request.Headers.Range;
            _requests.Enqueue(new RecordedRequest(request.Method, uri.AbsolutePath, uri.Query, range?.ToString()));
            string expected = request.Method == HttpMethod.Put ? "?" + WriteSignature : "?" + ReadSignature;
            if (uri.Query != expected)
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (request.Method == HttpMethod.Put)
            {
                _objects[uri.AbsolutePath] = request.Content!.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            if (!_objects.TryGetValue(uri.AbsolutePath, out byte[]? data))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            int start = 0;
            int end = data.Length - 1;
            bool partial = false;
            if (range?.Ranges.FirstOrDefault() is { } item && !IgnoreRange)
            {
                start = (int)(item.From ?? 0);
                end = (int)Math.Min(item.To ?? end, end);
                if (start >= data.Length)
                {
                    return new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable);
                }

                partial = true;
            }

            bool interrupt = request.Method == HttpMethod.Get && range?.Ranges.First().To is null && Interlocked.Increment(ref _gets) == 1 && InterruptFirstGetAfter is not null;
            ReadOnlyMemory<byte> body = data.AsMemory(start, end - start + 1);
            HttpContent content = new StreamContent(new ChunkStream(body, interrupt ? InterruptFirstGetAfter : null, () => { }));
            HttpResponseMessage response = new(partial ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = content };
            if (partial)
            {
                content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, data.Length);
            }

            return response;
        }

        private sealed class Handler(FakeObjectStore owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(owner.Respond(request));
            }
        }
    }
}
