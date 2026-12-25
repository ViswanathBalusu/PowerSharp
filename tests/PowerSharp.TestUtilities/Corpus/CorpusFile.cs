// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;
using System.Security.Cryptography;

namespace PowerSharp.Testing.Corpus;

/// <summary>
/// One file of the test corpus (spec 36 section 3.3): its manifest data and, through <see cref="OpenRead"/>, its
/// content from the verified cache <c>corpus/.cache/&lt;first two digits&gt;/&lt;sha256&gt;</c>. Obtain files from
/// <see cref="Corpus.Query(string)"/> or <see cref="Corpus.Subset(string)"/>.
/// </summary>
/// <remarks>
/// <para>
/// Reading never touches the network (FR-TST-005). When the file is not in the cache the test is marked
/// inconclusive with the command that fetches the corpus; when it is in the cache with another size or SHA-256 than
/// the manifest says, the test fails (FR-TST-041: a file with a wrong hash is never used). The SHA-256 is computed
/// on the first read of a cached file in the process and again when the file changes (size or write time).
/// </para>
/// <para>
/// The cache layout and the manifest fields duplicate the corpus tool (<c>tools/corpus</c>, <c>CorpusCache</c> and
/// <c>CorpusFiles</c>), which the test utilities must not reference; keep both in step.
/// </para>
/// </remarks>
public sealed class CorpusFile
{
    private static readonly ConcurrentDictionary<string, VerifiedStamp> s_verified = new(StringComparer.Ordinal);

    private readonly FrozenSet<string> _tags;

    internal CorpusFile(
        string id,
        string sha256,
        long size,
        string format,
        IEnumerable<string> tags,
        IReadOnlyList<string> manualTags,
        bool privacyReviewPending,
        string cacheDirectory)
    {
        Id = id;
        Sha256 = sha256;
        Size = size;
        Format = format;
        ManualTags = manualTags;
        PrivacyReviewPending = privacyReviewPending;
        CachePath = Path.Combine(cacheDirectory, sha256[..2], sha256);
        _tags = tags.Concat(manualTags).Append("format:" + format).ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>Gets the stable identifier <c>&lt;source-group&gt;/&lt;name&gt;</c>.</summary>
    public string Id { get; }

    /// <summary>Gets the source group, the part of <see cref="Id"/> before the slash.</summary>
    public string Group
    {
        get
        {
            int slash = Id.IndexOf('/', StringComparison.Ordinal);
            return slash < 0 ? Id : Id[..slash];
        }
    }

    /// <summary>Gets the SHA-256 of the content: 64 lower-case hexadecimal digits, the key of the content-addressed store.</summary>
    public string Sha256 { get; }

    /// <summary>Gets the size of the content in bytes, as the manifest records it.</summary>
    public long Size { get; }

    /// <summary>Gets the format the scanner computed (<c>pptx</c>, <c>ppt</c>, <c>odp</c> and so on).</summary>
    public string Format { get; }

    /// <summary>
    /// Gets all tags a query sees: the scanner tags, the manual tags and <c>format:&lt;format&gt;</c> (which the scanner
    /// also writes, so it is never missing from a file whose manifest lists a format).
    /// </summary>
    public IReadOnlySet<string> Tags => _tags;

    /// <summary>
    /// Gets a value indicating whether the manifest expects the file to be valid against the ECMA-376 schemas (<c>expectations.schemaValid</c>, FR-TST-194); an entry
    /// without the property expects it.
    /// </summary>
    public bool SchemaValid { get; internal init; } = true;

    /// <summary>
    /// Gets a value indicating whether the manifest expects PowerPoint to open the file without a repair (<c>expectations.opensWithoutRepair</c>); an entry without the property
    /// expects it.
    /// </summary>
    public bool OpensWithoutRepair { get; internal init; } = true;

    /// <summary>Gets the tags that were added by hand; they are also in <see cref="Tags"/>.</summary>
    public IReadOnlyList<string> ManualTags { get; }

    /// <summary>Gets the absolute path in the cache where the verified file is, whether or not it is there yet.</summary>
    public string CachePath { get; }

    /// <summary>Gets a value indicating whether the file is in the cache. The hash is checked when the file is read, not here.</summary>
    public bool IsCached => File.Exists(CachePath);

    internal bool PrivacyReviewPending { get; }

    /// <summary>Tells whether the file has a tag.</summary>
    /// <param name="tag">The tag, exactly as it is stored.</param>
    /// <returns><see langword="true"/> when the file has the tag.</returns>
    public bool HasTag(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        return _tags.Contains(tag);
    }

    /// <summary>Opens the file for reading from the verified cache.</summary>
    /// <returns>A seekable, read-only stream positioned at the start. The caller disposes it.</returns>
    /// <exception cref="AssertInconclusiveException">The file is not in the cache: fetch the corpus and run the test again.</exception>
    /// <exception cref="AssertFailedException">The cached file has another size or SHA-256 than the manifest.</exception>
    public Stream OpenRead()
    {
        FileStream stream;
        try
        {
            stream = new FileStream(CachePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            Assert.Inconclusive(MissingMessage());
            throw;
        }

        try
        {
            Verify(stream);
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Reads the whole verified file.</summary>
    /// <returns>The content.</returns>
    /// <exception cref="AssertInconclusiveException">The file is not in the cache.</exception>
    /// <exception cref="AssertFailedException">The cached file has another size or SHA-256 than the manifest.</exception>
    public byte[] ReadAllBytes()
    {
        using Stream stream = OpenRead();
        byte[] content = new byte[checked((int)stream.Length)];
        stream.ReadExactly(content);
        return content;
    }

    /// <summary>Gets the identifier, which is how a test report names the file.</summary>
    /// <returns>The <see cref="Id"/>.</returns>
    public override string ToString()
    {
        return Id;
    }

    private void Verify(FileStream stream)
    {
        if (stream.Length != Size)
        {
            Assert.Fail(string.Create(
                CultureInfo.InvariantCulture,
                $"The corpus file '{Id}' in the cache ({CachePath}) is {stream.Length} bytes, but the manifest says {Size}. The cached file is damaged or was replaced; run '{Corpus.FetchCommand}' to replace it."));
        }

        DateTime written = File.GetLastWriteTimeUtc(CachePath);
        VerifiedStamp stamp = new(stream.Length, written.Ticks);
        if (s_verified.TryGetValue(CachePath, out VerifiedStamp known) && known == stamp)
        {
            return;
        }

        string actual = Convert.ToHexStringLower(SHA256.HashData(stream));
        if (!string.Equals(actual, Sha256, StringComparison.Ordinal))
        {
            s_verified.TryRemove(CachePath, out _);
            Assert.Fail(string.Create(
                CultureInfo.InvariantCulture,
                $"The corpus file '{Id}' in the cache ({CachePath}) has the SHA-256 {actual}, but the manifest says {Sha256}. The cached file is damaged or was replaced; run '{Corpus.FetchCommand}' to replace it."));
        }

        s_verified[CachePath] = stamp;
        stream.Position = 0;
    }

    private string MissingMessage()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"The corpus file '{Id}' ({Sha256}) is not in the cache ({CachePath}). Tests never use the network; fetch the corpus once and run the test again: {Corpus.FetchCommand} (the store comes from {Corpus.StoreVariable} or --store).");
    }

    private readonly record struct VerifiedStamp(long Length, long WrittenTicks);
}
