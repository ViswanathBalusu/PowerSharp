// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text.Json;

namespace PowerSharp.Testing.Suites;

/// <summary>One file of an external suite in the cache.</summary>
/// <param name="CachePath">The path below the cache directory, with forward slashes.</param>
/// <param name="Sha256">The SHA-256 of the cached file, in lower-case hexadecimal digits.</param>
public sealed record ExternalArchive(string CachePath, string Sha256);

/// <summary>An external suite of <c>tests/external-suites.json</c> (FR-TST-373, SR-TST-009).</summary>
/// <param name="Name">The name.</param>
/// <param name="Version">The version or edition.</param>
/// <param name="License">The license.</param>
/// <param name="Archives">The files, in the order of the registry.</param>
public sealed record ExternalSuite(string Name, string Version, string License, IReadOnlyList<ExternalArchive> Archives);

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

    /// <summary>Initializes a registry.</summary>
    /// <param name="cacheDirectory">The cache directory.</param>
    /// <param name="suites">The suites.</param>
    public ExternalSuites(string cacheDirectory, IEnumerable<ExternalSuite> suites)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDirectory);
        ArgumentNullException.ThrowIfNull(suites);
        CacheDirectory = Path.GetFullPath(cacheDirectory);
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
        return new ExternalSuites(cache, Parse(File.ReadAllBytes(Path.Combine(repositoryRoot, "tests", "external-suites.json"))));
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
        return names.SelectMany(name => Get(name).Archives).All(archive => File.Exists(PathOf(archive)));
    }

    /// <summary>Reads the files of a suite from the cache and checks their hashes.</summary>
    /// <param name="name">The name of the suite.</param>
    /// <returns>The content of each file, in the order of the registry.</returns>
    /// <exception cref="SuiteNotCachedException">A file is not in the cache.</exception>
    /// <exception cref="InvalidDataException">A file does not have the registered hash.</exception>
    public IReadOnlyList<byte[]> Read(string name)
    {
        ExternalSuite suite = Get(name);
        List<byte[]> contents = [];
        foreach (ExternalArchive archive in suite.Archives)
        {
            string path = PathOf(archive);
            if (!File.Exists(path))
            {
                throw new SuiteNotCachedException($"The suite '{name}' is not in the cache ({archive.CachePath} is missing in {CacheDirectory}). Fetch it with: {FetchCommand}");
            }

            byte[] content = File.ReadAllBytes(path);
            string actual = Convert.ToHexStringLower(SHA256.HashData(content));
            if (!string.Equals(actual, archive.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{path} has the SHA-256 {actual}, but tests/external-suites.json records {archive.Sha256} for the suite '{name}'. Delete the file and run: {FetchCommand}");
            }

            contents.Add(content);
        }

        return contents;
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
                    string hash = archive.TryGetProperty("memberSha256", out JsonElement member) ? Text(member) : Text(archive.GetProperty("sha256"));
                    string path = Text(archive.GetProperty("cachePath"));
                    if (Path.IsPathRooted(path) || path.Split('/', '\\').Contains(".."))
                    {
                        throw new InvalidDataException($"tests/external-suites.json: the cache path '{path}' leaves the cache.");
                    }

                    archives.Add(new ExternalArchive(path, hash));
                }

                suites.Add(new ExternalSuite(Text(suite.GetProperty("name")), Text(suite.GetProperty("version")), Text(suite.GetProperty("license")), archives));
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

    private string PathOf(ExternalArchive archive)
    {
        return Path.Combine(CacheDirectory, archive.CachePath.Replace('/', Path.DirectorySeparatorChar));
    }
}
