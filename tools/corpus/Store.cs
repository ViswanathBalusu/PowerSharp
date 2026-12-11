using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace PowerSharp.CorpusTool;

/// <summary>
/// The SHA-256 helpers of the content-addressed store (FR-TST-040): the key of a blob is the lower-case
/// hexadecimal SHA-256 of its content, 64 digits.
/// </summary>
internal static class Sha256Hex
{
    /// <summary>Gets the length of a key.</summary>
    public const int Length = 64;

    /// <summary>Tells whether a string is a store key: 64 lower-case hexadecimal digits.</summary>
    /// <param name="value">The candidate.</param>
    /// <returns><see langword="true"/> for a valid key.</returns>
    public static bool IsValid([NotNullWhen(true)] string? value)
    {
        if (value is null || value.Length != Length)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Throws when a string is not a store key, so that a key never escapes the store as a path.</summary>
    /// <param name="value">The candidate.</param>
    /// <returns>The same key.</returns>
    public static string Require(string value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentException("A store key is 64 lower-case hexadecimal digits.", nameof(value));
        }

        return value;
    }

    /// <summary>Computes the key of a file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The key.</returns>
    public static async Task<string> OfFileAsync(string path, CancellationToken cancellationToken)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexStringLower(hash);
    }
}

/// <summary>A blob is not in the store. This is a permanent condition, so the fetch does not retry it.</summary>
internal sealed class BlobNotFoundException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    public BlobNotFoundException(string message)
        : base(message)
    {
    }
}

/// <summary>A store that is configured wrongly, or a store request that is refused for good (access denied).</summary>
internal sealed class StoreException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    public StoreException(string message)
        : base(message)
    {
    }
}

/// <summary>An open read of a blob, starting at <see cref="StartOffset"/>.</summary>
internal sealed class BlobRead : IAsyncDisposable
{
    private readonly IDisposable? _owner;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="content">The content from <paramref name="startOffset"/> to the end of the blob.</param>
    /// <param name="startOffset">The offset the content starts at: the requested one, or 0 when the backend ignored it.</param>
    /// <param name="owner">An object to dispose with the stream, for example an HTTP response.</param>
    public BlobRead(Stream content, long startOffset, IDisposable? owner = null)
    {
        Content = content;
        StartOffset = startOffset;
        _owner = owner;
    }

    /// <summary>Gets the content stream.</summary>
    public Stream Content { get; }

    /// <summary>Gets the offset of the first byte of <see cref="Content"/> within the blob.</summary>
    public long StartOffset { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Content.DisposeAsync();
        _owner?.Dispose();
    }
}

/// <summary>
/// A backend of the content-addressed corpus store (FR-TST-040, D-093): blobs are named by their SHA-256 and never
/// change. A local directory serves development, object storage with signed URLs serves CI.
/// </summary>
internal interface ICorpusStore : IDisposable
{
    /// <summary>Gets a description for messages. It never contains a signature or any other secret.</summary>
    string Description { get; }

    /// <summary>Tells whether a blob is in the store.</summary>
    /// <param name="sha256">The key.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns><see langword="true"/> when the store has the blob.</returns>
    Task<bool> ExistsAsync(string sha256, CancellationToken cancellationToken);

    /// <summary>Opens a blob for reading from an offset, to continue an interrupted download.</summary>
    /// <param name="sha256">The key.</param>
    /// <param name="offset">The first byte wanted. A backend that cannot skip returns the whole blob (start 0).</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The read. The caller disposes it.</returns>
    /// <exception cref="BlobNotFoundException">The blob is not in the store.</exception>
    Task<BlobRead> OpenReadAsync(string sha256, long offset, CancellationToken cancellationToken);

    /// <summary>Stores a file under its key. Does nothing when the blob is already there.</summary>
    /// <param name="sha256">The key: the SHA-256 of the file.</param>
    /// <param name="sourcePath">The file.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>A task.</returns>
    Task PutAsync(string sha256, string sourcePath, CancellationToken cancellationToken);
}

/// <summary>
/// The development backend: blobs are files <c>&lt;root&gt;/&lt;first two digits&gt;/&lt;key&gt;</c>, the same key layout
/// as the object storage backend, so a directory can be synchronized to a bucket as it is.
/// </summary>
internal sealed class LocalDirectoryStore : ICorpusStore
{
    private readonly string _root;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="root">The store directory; it is created by the first upload.</param>
    public LocalDirectoryStore(string root)
    {
        _root = Path.GetFullPath(root);
    }

    /// <inheritdoc/>
    public string Description => "local directory " + _root;

    /// <inheritdoc/>
    public Task<bool> ExistsAsync(string sha256, CancellationToken cancellationToken)
    {
        return Task.FromResult(File.Exists(PathOf(sha256)));
    }

    /// <inheritdoc/>
    public Task<BlobRead> OpenReadAsync(string sha256, long offset, CancellationToken cancellationToken)
    {
        string path = PathOf(sha256);
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new BlobNotFoundException(FormattableString.Invariant($"{sha256} is not in the {Description}"));
        }

        if (offset <= 0)
        {
            return Task.FromResult(new BlobRead(stream, 0));
        }

        if (offset >= stream.Length)
        {
            // Nothing left to read: the partial file is complete (or longer, which the hash check reveals).
            stream.Dispose();
            return Task.FromResult(new BlobRead(Stream.Null, offset));
        }

        stream.Seek(offset, SeekOrigin.Begin);
        return Task.FromResult(new BlobRead(stream, offset));
    }

    /// <inheritdoc/>
    public async Task PutAsync(string sha256, string sourcePath, CancellationToken cancellationToken)
    {
        string target = PathOf(sha256);
        if (File.Exists(target))
        {
            return;
        }

        string directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, sha256 + ".tmp-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        try
        {
            using (var hash = SHA256.Create())
            {
                await using FileStream source = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await using FileStream destination = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    hash.TransformBlock(buffer, 0, read, null, 0);
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                hash.TransformFinalBlock([], 0, 0);
                if (!string.Equals(Convert.ToHexStringLower(hash.Hash!), sha256, StringComparison.Ordinal))
                {
                    throw new StoreException(FormattableString.Invariant($"the content of '{Path.GetFileName(sourcePath)}' does not hash to {sha256}; nothing was stored"));
                }
            }

            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    private string PathOf(string sha256)
    {
        Sha256Hex.Require(sha256);
        return Path.Combine(_root, sha256[..2], sha256);
    }
}

/// <summary>
/// The CI backend: object storage reached over HTTP(S) with signed URLs (D-093). A blob is the object
/// <c>&lt;base&gt;/&lt;first two digits&gt;/&lt;key&gt;</c> and every request carries the signature as a query string
/// from the configuration; the code holds no credential. Reads use GET (with <c>Range</c> to resume) only, because a
/// signed URL is valid for one method; writes use PUT with the write signature.
/// </summary>
internal sealed class HttpCorpusStore : ICorpusStore
{
    private readonly HttpClient _client;
    private readonly bool _ownsClient;
    private readonly Uri _baseUri;
    private readonly string _readQuery;
    private readonly string _writeQuery;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="client">The HTTP client. Tests pass one with a fake handler.</param>
    /// <param name="ownsClient">Whether this store disposes the client.</param>
    /// <param name="baseUri">The base URL of the bucket or prefix, without query or fragment.</param>
    /// <param name="readQuery">The signed query string of reads, or <see langword="null"/> for public objects.</param>
    /// <param name="writeQuery">The signed query string of writes; defaults to <paramref name="readQuery"/>.</param>
    public HttpCorpusStore(HttpClient client, bool ownsClient, Uri baseUri, string? readQuery, string? writeQuery)
    {
        if (!baseUri.IsAbsoluteUri || baseUri.Query.Length > 0 || baseUri.Fragment.Length > 0)
        {
            throw new StoreException("the store URL must be absolute and have no query or fragment; the signature belongs in POWERSHARP_CORPUS_STORE_QUERY");
        }

        bool secure = baseUri.Scheme == Uri.UriSchemeHttps;
        bool localHttp = baseUri.Scheme == Uri.UriSchemeHttp && baseUri.IsLoopback;
        if (!secure && !localHttp)
        {
            throw new StoreException("the store URL must use https (http is accepted for a loopback host only): a signed URL must not travel in clear text");
        }

        _client = client;
        _ownsClient = ownsClient;
        _baseUri = baseUri;
        _readQuery = Normalize(readQuery);
        _writeQuery = writeQuery is null ? _readQuery : Normalize(writeQuery);
    }

    /// <inheritdoc/>
    public string Description => "object store " + _baseUri.GetLeftPart(UriPartial.Path).TrimEnd('/');

    /// <inheritdoc/>
    public async Task<bool> ExistsAsync(string sha256, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, ObjectUri(sha256, _readQuery));
        request.Headers.Range = new RangeHeaderValue(0, 0);
        using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        // 416: the object exists and is empty.
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            return true;
        }

        EnsureSuccess(response);
        return true;
    }

    /// <inheritdoc/>
    public async Task<BlobRead> OpenReadAsync(string sha256, long offset, CancellationToken cancellationToken)
    {
        HttpRequestMessage request = new(HttpMethod.Get, ObjectUri(sha256, _readQuery));
        if (offset > 0)
        {
            request.Headers.Range = new RangeHeaderValue(offset, null);
        }

        HttpResponseMessage? response = null;
        try
        {
            response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new BlobNotFoundException(FormattableString.Invariant($"{sha256} is not in the {Description}"));
            }

            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && offset > 0)
            {
                // The partial file is as long as the object or longer; the hash check decides what to do with it.
                response.Dispose();
                request.Dispose();
                return new BlobRead(Stream.Null, offset);
            }

            EnsureSuccess(response);
            long start = 0;
            if (response.StatusCode == HttpStatusCode.PartialContent)
            {
                start = response.Content.Headers.ContentRange?.From ?? -1;
                if (start != offset)
                {
                    throw new StoreException(FormattableString.Invariant($"the {Description} answered a range request with a different range"));
                }
            }

            Stream content = await response.Content.ReadAsStreamAsync(cancellationToken);
            return new BlobRead(content, start, new Owner(request, response));
        }
        catch
        {
            response?.Dispose();
            request.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task PutAsync(string sha256, string sourcePath, CancellationToken cancellationToken)
    {
        if (await ExistsAsync(sha256, cancellationToken))
        {
            return;
        }

        await using FileStream source = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using StreamContent content = new(source);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using HttpRequestMessage request = new(HttpMethod.Put, ObjectUri(sha256, _writeQuery)) { Content = content };
        using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        EnsureSuccess(response);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }

    private static string Normalize(string? query)
    {
        return (query ?? string.Empty).TrimStart('?').Trim();
    }

    private Uri ObjectUri(string sha256, string query)
    {
        Sha256Hex.Require(sha256);
        UriBuilder builder = new(_baseUri)
        {
            Path = _baseUri.AbsolutePath.TrimEnd('/') + "/" + sha256[..2] + "/" + sha256,
            Query = query,
        };
        return builder.Uri;
    }

    private void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        // The message names the store without its query string: the signature must not reach logs.
        int status = (int)response.StatusCode;
        string message = FormattableString.Invariant($"the {Description} answered HTTP {status}");
        if (status is 401 or 403)
        {
            throw new StoreException(message + "; check the signed URL query (POWERSHARP_CORPUS_STORE_QUERY) for expiry and permissions");
        }

        throw new HttpRequestException(message, null, response.StatusCode);
    }

    private sealed class Owner(HttpRequestMessage request, HttpResponseMessage response) : IDisposable
    {
        public void Dispose()
        {
            response.Dispose();
            request.Dispose();
        }
    }
}

/// <summary>Creates the store backend from the configuration (D-093).</summary>
/// <remarks>
/// Environment variables: <c>POWERSHARP_CORPUS_STORE</c> is a directory (development) or an https URL (CI);
/// <c>POWERSHARP_CORPUS_STORE_QUERY</c> is the signed query string of reads;
/// <c>POWERSHARP_CORPUS_STORE_WRITE_QUERY</c> is the one of writes (default: the read query).
/// <c>--store</c> overrides the first.
/// </remarks>
internal static class StoreFactory
{
    /// <summary>The variable that names the store.</summary>
    public const string StoreVariable = "POWERSHARP_CORPUS_STORE";

    /// <summary>The variable that holds the signed query string of reads.</summary>
    public const string QueryVariable = "POWERSHARP_CORPUS_STORE_QUERY";

    /// <summary>The variable that holds the signed query string of writes.</summary>
    public const string WriteQueryVariable = "POWERSHARP_CORPUS_STORE_WRITE_QUERY";

    /// <summary>Creates the backend.</summary>
    /// <param name="location">The <c>--store</c> value, or <see langword="null"/> to use the environment.</param>
    /// <param name="environment">Looks up an environment variable.</param>
    /// <param name="client">The HTTP client to use for a URL; <see langword="null"/> creates (and later disposes) one.</param>
    /// <returns>The store.</returns>
    /// <exception cref="StoreException">The store is not configured or the configuration is not usable.</exception>
    public static ICorpusStore Create(string? location, Func<string, string?> environment, HttpClient? client = null)
    {
        string? where = string.IsNullOrWhiteSpace(location) ? environment(StoreVariable) : location;
        if (string.IsNullOrWhiteSpace(where))
        {
            throw new StoreException(FormattableString.Invariant($"no corpus store is configured: set {StoreVariable} (a directory, or an https URL) or pass --store"));
        }

        where = where.Trim();
        bool isUrl = where.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || where.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        if (!isUrl)
        {
            return new LocalDirectoryStore(where);
        }

        if (!Uri.TryCreate(where, UriKind.Absolute, out Uri? uri))
        {
            throw new StoreException("the store URL is not valid");
        }

        bool owns = client is null;
        client ??= new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        if (owns)
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("powersharp-corpus");
        }

        try
        {
            return new HttpCorpusStore(client, owns, uri, environment(QueryVariable), environment(WriteQueryVariable));
        }
        catch
        {
            if (owns)
            {
                client.Dispose();
            }

            throw;
        }
    }
}

/// <summary>Uploads files to a store by their SHA-256 (the upload half of <c>add</c>, T36.02.03).</summary>
internal static class CorpusStoreClient
{
    /// <summary>Hashes a file and stores it under its hash.</summary>
    /// <param name="store">The backend.</param>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The SHA-256 of the file: its key.</returns>
    public static async Task<string> UploadAsync(ICorpusStore store, string path, CancellationToken cancellationToken)
    {
        string sha256 = await Sha256Hex.OfFileAsync(path, cancellationToken);
        await store.PutAsync(sha256, path, cancellationToken);
        return sha256;
    }
}
