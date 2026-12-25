// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Testing.Suites;

/// <summary>One file of an external suite, in the cache or in the repository.</summary>
/// <param name="CachePath">The path below the cache directory, or below the root of the repository when <paramref name="IsInRepository"/> is set, with forward slashes.</param>
/// <param name="Sha256">The SHA-256 of the file, in lower-case hexadecimal digits; empty for a file that nobody has fetched yet, which a test cannot read.</param>
/// <param name="IsInRepository">Whether the file is committed (<c>repositoryPath</c> of the registry), as the files of the Unicode Character Database are.</param>
public sealed record ExternalArchive(string CachePath, string Sha256, bool IsInRepository = false)
{
    /// <summary>Gets the name of the file.</summary>
    public string FileName => CachePath[(CachePath.LastIndexOf('/') + 1)..];
}

/// <summary>A part of a suite that has to pass completely.</summary>
/// <param name="Name">The name of the part, for example of a file of the suite.</param>
/// <param name="Cases">The number of its cases, so that a part that was cut off or is no longer understood does not pass.</param>
public sealed record ExternalSuitePass(string Name, int Cases);

/// <summary>An external suite of <c>tests/external-suites.json</c> (FR-TST-373, SR-TST-009).</summary>
/// <param name="Name">The name.</param>
/// <param name="Version">The version or edition.</param>
/// <param name="License">The license.</param>
/// <param name="Archives">The files, in the order of the registry.</param>
public sealed record ExternalSuite(string Name, string Version, string License, IReadOnlyList<ExternalArchive> Archives)
{
    /// <summary>Gets the parts that have to pass completely, with the numbers of their cases.</summary>
    public IReadOnlyList<ExternalSuitePass> ExpectedPass { get; init; } = [];

    /// <summary>Gets the names of the cases that are known to fail.</summary>
    public IReadOnlyList<string> KnownFailures { get; init; } = [];
}

/// <summary>A suite that a test needs is not in the cache. This is a missing prerequisite, not a failure: a test reports it as inconclusive.</summary>
public sealed class SuiteNotCachedException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    public SuiteNotCachedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The registry of the external suites and their cache. The files are never committed: <see cref="FetchCommand"/> downloads them, and every read
/// checks the hash again, so a changed file never passes as the published one.
/// </summary>
public sealed class ExternalSuites
{
    /// <summary>The command that fills the cache (run from the repository root).</summary>
    public const string FetchCommand = "dotnet run tools/suites/FetchSuites.cs";

    /// <summary>The environment variable that names another cache directory, for example that of the main checkout.</summary>
    public const string CacheVariable = "POWERSHARP_STANDARDS_CACHE";

    private readonly Dictionary<string, ExternalSuite> _suites;
    private readonly string? _repositoryRoot;

    /// <summary>Initializes a registry.</summary>
    /// <param name="cacheDirectory">The cache directory.</param>
    /// <param name="suites">The suites.</param>
    /// <param name="repositoryRoot">The root of the repository, for the suites whose files are committed; <see langword="null"/> when there are none.</param>
    public ExternalSuites(string cacheDirectory, IEnumerable<ExternalSuite> suites, string? repositoryRoot = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDirectory);
        ArgumentNullException.ThrowIfNull(suites);
        CacheDirectory = Path.GetFullPath(cacheDirectory);
        _repositoryRoot = repositoryRoot is null ? null : Path.GetFullPath(repositoryRoot);
        _suites = suites.ToDictionary(static suite => suite.Name, StringComparer.Ordinal);
    }

    /// <summary>Gets the cache directory.</summary>
    public string CacheDirectory { get; }

    /// <summary>Gets the names of the suites in ordinal order.</summary>
    public IReadOnlyList<string> Names => [.. _suites.Keys.Order(StringComparer.Ordinal)];

    /// <summary>Reads the registry of a repository.</summary>
    /// <param name="repositoryRoot">The root of the repository.</param>
    /// <returns>The registry. Its cache is <c>docs/standards/cache</c> unless <see cref="CacheVariable"/> names another directory.</returns>
    /// <exception cref="InvalidDataException">The registry is not valid.</exception>
    public static ExternalSuites Open(string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        string? configured = Environment.GetEnvironmentVariable(CacheVariable);
        string cache = string.IsNullOrWhiteSpace(configured) ? Path.Combine(repositoryRoot, "docs", "standards", "cache") : configured;
        return new ExternalSuites(cache, Parse(File.ReadAllBytes(Path.Combine(repositoryRoot, "tests", "external-suites.json"))), repositoryRoot);
    }

    /// <summary>Finds the repository root: the nearest directory from <paramref name="startDirectory"/> upwards that holds <c>tests/external-suites.json</c>.</summary>
    /// <param name="startDirectory">Where to start, usually the directory of the test assembly.</param>
    /// <returns>The root.</returns>
    /// <exception cref="DirectoryNotFoundException">No directory above holds the registry.</exception>
    public static string FindRepositoryRoot(string startDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(startDirectory);
        for (DirectoryInfo? directory = new(Path.GetFullPath(startDirectory)); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "tests", "external-suites.json")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException($"No directory above '{startDirectory}' holds tests/external-suites.json. Run the tests from a checkout of the repository.");
    }

    /// <summary>Gets a suite.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The suite.</returns>
    /// <exception cref="ArgumentException">There is no such suite.</exception>
    public ExternalSuite Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _suites.TryGetValue(name, out ExternalSuite? suite)
            ? suite
            : throw new ArgumentException($"'{name}' is not in tests/external-suites.json; it has: {string.Join(", ", Names)}.", nameof(name));
    }

    /// <summary>Tells whether every file of the suites is in the cache. The hashes are not checked.</summary>
    /// <param name="names">The names of the suites.</param>
    /// <returns><see langword="true"/> when nothing has to be fetched.</returns>
    public bool AreCached(params IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.SelectMany(name => Get(name).Archives).All(archive => archive.Sha256.Length != 0 && File.Exists(PathOf(archive)));
    }

    /// <summary>Reads the files of a suite from the cache and checks their hashes.</summary>
    /// <param name="name">The name of the suite.</param>
    /// <returns>The content of each file, in the order of the registry.</returns>
    /// <exception cref="SuiteNotCachedException">A file is not in the cache.</exception>
    /// <exception cref="InvalidDataException">A file does not have the registered hash.</exception>
    public IReadOnlyList<byte[]> Read(string name)
    {
        return [.. Get(name).Archives.Select(archive => Read(name, archive))];
    }

    /// <summary>Reads one file of a suite and checks its hash.</summary>
    /// <param name="name">The name of the suite.</param>
    /// <param name="fileName">The name of the file, without a directory.</param>
    /// <returns>The content.</returns>
    /// <exception cref="ArgumentException">The suite has no such file.</exception>
    /// <exception cref="SuiteNotCachedException">The file is not in the cache.</exception>
    /// <exception cref="InvalidDataException">The file does not have the registered hash.</exception>
    public byte[] Read(string name, string fileName)
    {
        ExternalArchive archive = Get(name).Archives.FirstOrDefault(archive => archive.FileName == fileName)
            ?? throw new ArgumentException($"The suite '{name}' has no file '{fileName}'.", nameof(fileName));
        return Read(name, archive);
    }

    /// <summary>Reads the lines of a UTF-8 text file of a suite and checks its hash.</summary>
    /// <param name="name">The name of the suite.</param>
    /// <param name="fileName">The name of the file, without a directory.</param>
    /// <returns>The lines, read as they are asked for.</returns>
    /// <exception cref="ArgumentException">The suite has no such file.</exception>
    /// <exception cref="SuiteNotCachedException">The file is not in the cache.</exception>
    /// <exception cref="InvalidDataException">The file does not have the registered hash.</exception>
    public IEnumerable<string> ReadLines(string name, string fileName)
    {
        return Lines(Read(name, fileName));

        static IEnumerable<string> Lines(byte[] content)
        {
            using var reader = new StreamReader(new MemoryStream(content), Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                yield return line;
            }
        }
    }

    internal static IReadOnlyList<ExternalSuite> Parse(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            List<ExternalSuite> suites = [];
            foreach (JsonElement suite in document.RootElement.GetProperty("suites").EnumerateArray())
            {
                List<ExternalArchive> archives = [];
                foreach (JsonElement archive in suite.GetProperty("archives").EnumerateArray())
                {
                    // A null hash stands for a file that is registered before anybody has fetched it.
                    JsonElement hash = archive.TryGetProperty("memberSha256", out JsonElement member) ? member : archive.GetProperty("sha256");
                    bool isInRepository = archive.TryGetProperty("repositoryPath", out JsonElement repositoryPath);
                    string path = Text(isInRepository ? repositoryPath : archive.GetProperty("cachePath"));
                    if (Path.IsPathRooted(path) || path.Split('/', '\\').Contains(".."))
                    {
                        throw new InvalidDataException($"tests/external-suites.json: the path '{path}' leaves the {(isInRepository ? "repository" : "cache")}.");
                    }

                    archives.Add(new ExternalArchive(path, hash.ValueKind == JsonValueKind.Null ? string.Empty : Text(hash), isInRepository));
                }

                suites.Add(new ExternalSuite(Text(suite.GetProperty("name")), Text(suite.GetProperty("version")), Text(suite.GetProperty("license")), archives)
                {
                    ExpectedPass = [.. suite.GetProperty("expectedPass").EnumerateArray().Select(static pass => new ExternalSuitePass(Text(pass.GetProperty("name")), pass.GetProperty("cases").GetInt32()))],
                    KnownFailures = [.. suite.GetProperty("knownFailures").EnumerateArray().Select(Text)],
                });
            }

            return suites;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("tests/external-suites.json is not valid: " + exception.Message, exception);
        }
    }

    private static string Text(JsonElement element)
    {
        return element.GetString() is { Length: > 0 } text ? text : throw new InvalidDataException("tests/external-suites.json has an empty text.");
    }

    private byte[] Read(string name, ExternalArchive archive)
    {
        string path = PathOf(archive);
        if (archive.Sha256.Length == 0 || !File.Exists(path))
        {
            throw new SuiteNotCachedException(archive.Sha256.Length == 0
                ? $"The suite '{name}' has not been fetched by anybody yet: {archive.CachePath} has no SHA-256 in tests/external-suites.json. Run {FetchCommand} -- --only {name}, which prints it, and record it."
                : $"The suite '{name}' is not in the cache ({archive.CachePath} is missing in {(archive.IsInRepository ? _repositoryRoot : CacheDirectory)}). Fetch it with: {FetchCommand}");
        }

        byte[] content = File.ReadAllBytes(path);
        string actual = Convert.ToHexStringLower(SHA256.HashData(content));
        return string.Equals(actual, archive.Sha256, StringComparison.Ordinal)
            ? content
            : throw new InvalidDataException($"{path} has the SHA-256 {actual}, but tests/external-suites.json records {archive.Sha256} for the suite '{name}'. Delete the file and run: {FetchCommand}");
    }

    private string PathOf(ExternalArchive archive)
    {
        string directory = archive.IsInRepository
            ? _repositoryRoot ?? throw new InvalidOperationException("A suite with files in the repository needs the root of the repository.")
            : CacheDirectory;
        return Path.Combine(directory, archive.CachePath.Replace('/', Path.DirectorySeparatorChar));
    }
}
