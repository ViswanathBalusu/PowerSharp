// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Html;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>
/// The resources of one web export (spec 30 FR-WEB-003, FR-WEB-013 to FR-WEB-015, FR-WEB-111): it gives each file that a page refers to a
/// sequential id and a deterministic path, shares one resource between all uses of the same content, writes a linked file once through the
/// <see cref="IExportOutput"/>, makes the data URI of an embedded one, and answers the URL that a page uses for a resource.
/// </summary>
/// <remarks>
/// <para>
/// <b>Registering.</b> <see cref="Register"/> gets the content and says what it is. Resources are numbered from 1 in the order in which they are
/// first registered (FR-WEB-111). Two registrations with the same content (SHA-256), the same media type and the same kind of place (slides, images
/// and posters, fonts, media, captions, stylesheets, scripts) are one resource, and the second returns the first, with its id, path, name and
/// source (FR-WEB-014); two identical slides therefore share the file of the first. The path follows FR-WEB-013: <c>slides/slide-&lt;n&gt;.svg</c> or
/// the raster extension of the media type, <c>images/&lt;sha256-12&gt;.&lt;ext&gt;</c> for pictures and posters, <c>fonts/&lt;family-hash&gt;.&lt;ext&gt;</c>,
/// <c>media/&lt;sha256-12&gt;.&lt;ext&gt;</c>, <c>captions/&lt;sha256-12&gt;.vtt</c> and <c>assets/powersharp-&lt;version&gt;.css</c> or <c>.js</c>; the hash
/// is the first twelve lowercase hexadecimal digits of the SHA-256 of the content, and the family hash is that of the UTF-8 family name (of the
/// content when the font has no name). When a different resource has already taken the path (two faces of one family, or a clash of the twelve
/// digits) the path gets <c>-2</c>, <c>-3</c>, and so on before its extension, so the path of a resource never depends on anything but the order of
/// first use.
/// </para>
/// <para>
/// <b>Linking and embedding.</b> The registry does not decide between them; the resource policy does. <see cref="EnsureWritten"/> writes the file of a linked
/// resource through the output on its first call and does nothing on later ones; it needs an output, and a registry without one (a single-file
/// export) refuses. <see cref="GetDataUri"/> makes the <c>data:</c> URI of an embedded resource. The registry keeps the memory it was given until it is
/// discarded at the end of the export.
/// </para>
/// <para>
/// <b>URLs.</b> <see cref="GetUrl"/> returns what a page at a given path writes in <c>href</c> or <c>src</c>: the result of <c>ResourceUrl</c> when
/// the options have one, else the relative path from the page to the file with every segment percent-encoded (FR-WEB-015). The result is not checked
/// here: a page writer passes it through the URL policy and <see cref="HtmlWriter.UrlAttribute"/> like any other URL.
/// </para>
/// <para>The registry is not thread-safe; an export uses it from one thread.</para>
/// </remarks>
internal sealed class WebResourceRegistry
{
    private const int HashDigits = 12;

    private const int WriteChunkSize = 64 * 1024;

    private readonly IExportOutput? _output;

    private readonly Func<WebResource, string, string>? _resourceUrl;

    private readonly string _version;

    private readonly List<Entry> _entries = [];

    private readonly List<WebResource> _resources = [];

    private readonly Dictionary<(BlobId Content, string MediaType, int Place), Entry> _byContent = [];

    private readonly Dictionary<(string Address, int Place), WebResource> _byAddress = [];

    private readonly HashSet<string> _paths = new(StringComparer.Ordinal);

    /// <summary>Initializes an empty registry.</summary>
    /// <param name="output">The output that linked files are written to, or <see langword="null"/> for a single-file export, where nothing is linked.</param>
    /// <param name="version">The version of PowerSharp that is part of the names of the stylesheet and the script, for example <c>0.1.0</c>.</param>
    /// <param name="resourceUrl">The <c>ResourceUrl</c> function of the options, or <see langword="null"/> for the relative paths.</param>
    /// <exception cref="ArgumentException"><paramref name="version"/> is empty or cannot be part of a file name.</exception>
    public WebResourceRegistry(IExportOutput? output, string version, Func<WebResource, string, string>? resourceUrl = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(version);
        if (version.Contains('/', StringComparison.Ordinal) || !ExportPathValidator.TryValidate("assets/powersharp-" + version + ".css", out _))
        {
            throw new ArgumentException("The version cannot be part of a file name.", nameof(version));
        }

        _output = output;
        _version = version;
        _resourceUrl = resourceUrl;
    }

    /// <summary>Gets a value that tells whether linked files can be written: the registry has an output.</summary>
    public bool CanLink => _output is not null;

    /// <summary>Gets the number of resources.</summary>
    public int Count => _entries.Count;

    /// <summary>Gets the resources in the order of their ids.</summary>
    public IReadOnlyList<WebResource> Resources => _resources;

    /// <summary>
    /// Registers the content of a resource, or finds the resource that already has it.
    /// </summary>
    /// <param name="kind">What the resource is.</param>
    /// <param name="mediaType">The lowercase media type without parameters, for example <c>image/svg+xml</c>.</param>
    /// <param name="content">The bytes of the file. The registry keeps the memory, so it must not be changed afterwards.</param>
    /// <param name="semanticName">The picture or shape name, font family or media name, or <see langword="null"/>.</param>
    /// <param name="source">The element of the deck that the resource came from, or <see langword="null"/>.</param>
    /// <param name="slideNumber">The 1-based number of the slide, required for <see cref="WebResourceKind.SlideSvg"/> and <see cref="WebResourceKind.SlideImage"/> and ignored otherwise.</param>
    /// <returns>The new resource, or the earlier one with the same content.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined, or a slide kind has a <paramref name="slideNumber"/> below 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="mediaType"/> is not a lowercase <c>type/subtype</c> without parameters.</exception>
    public WebResource Register(WebResourceKind kind, string mediaType, ReadOnlyMemory<byte> content, string? semanticName = null, ElementRef? source = null, int slideNumber = 0)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (!IsValidMediaType(mediaType))
        {
            throw new ArgumentException("The media type is not a lowercase type/subtype without parameters.", nameof(mediaType));
        }

        bool slide = kind is WebResourceKind.SlideSvg or WebResourceKind.SlideImage;
        if (slide && slideNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(slideNumber), "A slide resource needs the number of its slide, 1 or more.");
        }

        return RegisterContent(kind, mediaType, BlobId.Compute(content.Span), content.Length, null, content, semanticName, source, slideNumber);
    }

    /// <summary>Registers a file that is read only when it is written, because it may be large.</summary>
    /// <param name="kind">What the resource is; not a slide.</param>
    /// <param name="mediaType">The lowercase media type without parameters.</param>
    /// <param name="id">The hash of the content.</param>
    /// <param name="length">Its length in bytes.</param>
    /// <param name="open">Opens the content.</param>
    /// <param name="semanticName">The name, or <see langword="null"/>.</param>
    /// <param name="source">The element of the deck, or <see langword="null"/>.</param>
    /// <returns>The new resource, or the earlier one with the same content.</returns>
    public WebResource RegisterFile(WebResourceKind kind, string mediaType, BlobId id, long length, Func<Stream> open, string? semanticName, ElementRef? source)
    {
        ArgumentNullException.ThrowIfNull(open);
        return RegisterContent(kind, mediaType, id, length, open, null, semanticName, source, 0);
    }

    /// <summary>Registers something that is elsewhere, for the resource policy: its path is its address, and it has no content.</summary>
    /// <param name="kind">What the resource is.</param>
    /// <param name="address">The address in the deck.</param>
    /// <param name="semanticName">The name, or <see langword="null"/>.</param>
    /// <param name="source">The element of the deck, or <see langword="null"/>.</param>
    /// <returns>The resource, one for each address.</returns>
    public WebResource RegisterExternal(WebResourceKind kind, string address, string? semanticName, ElementRef? source)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!_byAddress.TryGetValue((address, PlaceOf(kind)), out WebResource? resource))
        {
            resource = Add(new WebResource(_entries.Count + 1, kind, "application/octet-stream", address, semanticName, null, source), null, 0).Resource;
            _byAddress.Add((address, PlaceOf(kind)), resource);
        }

        return resource;
    }

    /// <summary>
    /// Gives a resource its id and path before its content is known: the subset of a font grows until the last page is written, and a slide is written in the way that
    /// the resource policy says. Its <see cref="WebResource.Content"/> stays <see langword="null"/>.
    /// </summary>
    /// <param name="kind"><see cref="WebResourceKind.Font"/> or a slide kind.</param>
    /// <param name="mediaType">The lowercase media type without parameters.</param>
    /// <param name="semanticName">The full name of a face, which its path is made from; <see langword="null"/> for a slide.</param>
    /// <param name="source">The element of the deck, or <see langword="null"/>.</param>
    /// <param name="slideNumber">The number of the slide.</param>
    /// <returns>The resource, whose content <see cref="Complete"/> gives.</returns>
    /// <exception cref="ArgumentException"><paramref name="mediaType"/> is not a lowercase <c>type/subtype</c> without parameters, or a font has no name.</exception>
    public WebResource Reserve(WebResourceKind kind, string mediaType, string? semanticName, ElementRef? source = null, int slideNumber = 0)
    {
        if (kind == WebResourceKind.Font)
        {
            ArgumentException.ThrowIfNullOrEmpty(semanticName);
        }

        if (!IsValidMediaType(mediaType))
        {
            throw new ArgumentException("The media type is not a lowercase type/subtype without parameters.", nameof(mediaType));
        }

        string path = MakeUnique(BuildPath(kind, mediaType, default, semanticName, slideNumber));
        _ = _paths.Add(path);
        return Add(new WebResource(_entries.Count + 1, kind, mediaType, path, semanticName, null, source), null, 0).Resource;
    }

    /// <summary>Gets the size of a resource in bytes; 0 while it has no content.</summary>
    /// <param name="resource">A resource of this registry.</param>
    /// <returns>The size.</returns>
    public long GetLength(WebResource resource)
    {
        return Find(resource).Length;
    }

    /// <summary>Gives the content of a reserved resource.</summary>
    /// <param name="resource">A resource of <see cref="Reserve"/>.</param>
    /// <param name="content">The bytes of the file.</param>
    /// <exception cref="ArgumentException">The resource is not from this registry.</exception>
    /// <exception cref="InvalidOperationException">The resource has its content.</exception>
    public void Complete(WebResource resource, ReadOnlyMemory<byte> content)
    {
        Entry entry = Find(resource);
        entry.Content = entry.Content is null ? content : throw new InvalidOperationException("The resource has its content.");
        entry.Length = content.Length;
    }

    /// <summary>Tells whether the file of a resource was written.</summary>
    /// <param name="resource">A resource of this registry.</param>
    /// <returns><see langword="true"/> after <see cref="EnsureWritten"/> wrote it.</returns>
    /// <exception cref="ArgumentException">The resource is not from this registry.</exception>
    public bool IsWritten(WebResource resource)
    {
        return Find(resource).Written;
    }

    /// <summary>Writes the file of a resource through the output, unless it was written before.</summary>
    /// <param name="resource">A resource of this registry.</param>
    /// <param name="cancellationToken">Checked before the file is created and between the chunks of its content.</param>
    /// <returns><see langword="true"/> when this call wrote the file, <see langword="false"/> when it had been written.</returns>
    /// <exception cref="ArgumentException">The resource is not from this registry.</exception>
    /// <exception cref="InvalidOperationException">The registry has no output.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled; a file that was begun is left incomplete and the resource stays unwritten.</exception>
    /// <exception cref="IOException">The output refused the path or could not write it.</exception>
    public bool EnsureWritten(WebResource resource, CancellationToken cancellationToken = default)
    {
        Entry entry = Find(resource);
        if (_output is null)
        {
            throw new InvalidOperationException("A single-file export has no output; its resources are embedded.");
        }

        if (entry.Written)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (entry.Open is { } open)
        {
            using Stream source = open();
            using Stream file = _output.CreateFile(resource.SuggestedPath, resource.MediaType);
            byte[] buffer = new byte[WriteChunkSize];
            for (int read = source.Read(buffer); read > 0; read = source.Read(buffer))
            {
                cancellationToken.ThrowIfCancellationRequested();
                file.Write(buffer.AsSpan(0, read));
            }

            entry.Written = true;
            return true;
        }

        ReadOnlyMemory<byte> content = ContentOf(entry);
        using (Stream stream = _output.CreateFile(resource.SuggestedPath, resource.MediaType))
        {
            ReadOnlyMemory<byte> remaining = content;
            while (!remaining.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int length = Math.Min(remaining.Length, WriteChunkSize);
                stream.Write(remaining.Span[..length]);
                remaining = remaining[length..];
            }
        }

        entry.Written = true;
        return true;
    }

    /// <summary>Makes the <c>data:</c> URI of a resource (RFC 2397): the media type, <c>;base64,</c> and the content.</summary>
    /// <param name="resource">A resource of this registry.</param>
    /// <returns>The URI.</returns>
    /// <exception cref="ArgumentException">The resource is not from this registry.</exception>
    public string GetDataUri(WebResource resource)
    {
        Entry entry = Find(resource);
        return "data:" + resource.MediaType + ";base64," + Convert.ToBase64String(ContentOf(entry).Span);
    }

    /// <summary>Gets the URL that a page uses to refer to a resource (FR-WEB-015).</summary>
    /// <param name="resource">A resource of this registry.</param>
    /// <param name="referringPagePath">The relative export path of the page, for example <c>index.html</c> or <c>slides/slide-3.html</c>.</param>
    /// <returns>The result of <c>ResourceUrl</c>, or else the relative path from the page to the file, every segment percent-encoded. Not checked against the URL policy.</returns>
    /// <exception cref="ArgumentException">The resource is not from this registry, or the page path is not a relative export path.</exception>
    /// <exception cref="InvalidOperationException"><c>ResourceUrl</c> returned <see langword="null"/> or an empty text.</exception>
    public string GetUrl(WebResource resource, string referringPagePath)
    {
        Entry entry = Find(resource);
        ExportPathValidator.Validate(referringPagePath, nameof(referringPagePath));
        if (_resourceUrl is null)
        {
            return RelativeUrl(referringPagePath, resource.SuggestedPath);
        }

        string? url = _resourceUrl(entry.Resource, referringPagePath);
        return string.IsNullOrEmpty(url) ? throw new InvalidOperationException("ResourceUrl returned no URL for a resource.") : url;
    }

    /// <summary>
    /// Makes the relative reference from the page at one export path to the file at another: <c>../</c> for each folder of the page that the file is
    /// not below, then the rest of the path, each segment percent-encoded.
    /// </summary>
    /// <param name="fromPath">The relative export path of the page.</param>
    /// <param name="toPath">The relative export path of the file.</param>
    /// <returns>The relative reference.</returns>
    public static string RelativeUrl(string fromPath, string toPath)
    {
        ArgumentNullException.ThrowIfNull(fromPath);
        ArgumentNullException.ThrowIfNull(toPath);
        string[] from = fromPath.Split('/');
        string[] to = toPath.Split('/');
        int common = 0;
        while (common < from.Length - 1 && common < to.Length - 1 && string.Equals(from[common], to[common], StringComparison.Ordinal))
        {
            common++;
        }

        var sb = new StringBuilder();
        for (int i = common; i < from.Length - 1; i++)
        {
            _ = sb.Append("../");
        }

        for (int i = common; i < to.Length; i++)
        {
            if (i > common)
            {
                _ = sb.Append('/');
            }

            _ = sb.Append(HtmlEscaper.EncodePathSegment(to[i]));
        }

        return sb.ToString();
    }

    private WebResource RegisterContent(WebResourceKind kind, string mediaType, BlobId id, long length, Func<Stream>? open, ReadOnlyMemory<byte>? content, string? semanticName, ElementRef? source, int slideNumber)
    {
        int place = PlaceOf(kind);
        if (_byContent.TryGetValue((id, mediaType, place), out Entry? existing))
        {
            return existing.Resource;
        }

        string path = MakeUnique(BuildPath(kind, mediaType, id, semanticName, slideNumber));
        _ = _paths.Add(path);
        Entry entry = Add(new WebResource(_entries.Count + 1, kind, mediaType, path, semanticName, id, source), content, length, open);
        _byContent.Add((id, mediaType, place), entry);
        return entry.Resource;
    }

    private Entry Add(WebResource resource, ReadOnlyMemory<byte>? content, long length, Func<Stream>? open = null)
    {
        var entry = new Entry(resource, content) { Length = length, Open = open };
        _entries.Add(entry);
        _resources.Add(resource);
        return entry;
    }

    private static ReadOnlyMemory<byte> ContentOf(Entry entry)
    {
        if (entry.Open is { } open)
        {
            using Stream source = open();
            using var copy = new MemoryStream(checked((int)entry.Length));
            source.CopyTo(copy);
            return copy.ToArray();
        }

        return entry.Content ?? throw new InvalidOperationException("The resource is reserved and has no content yet.");
    }

    private static bool IsValidMediaType(string? mediaType)
    {
        if (string.IsNullOrEmpty(mediaType))
        {
            return false;
        }

        int slash = mediaType.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && slash < mediaType.Length - 1 && IsToken(mediaType.AsSpan(0, slash)) && IsToken(mediaType.AsSpan(slash + 1));
    }

    // A lowercase RFC 6838 restricted name: letters, digits and !#$&^_.+- ; no parameters, no spaces, no semicolon.
    private static bool IsToken(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || !(char.IsAsciiLetterLower(text[0]) || char.IsAsciiDigit(text[0])))
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '!' or '#' or '$' or '&' or '^' or '_' or '.' or '+' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    // The kinds that are written to the same place and so share a file when their content is the same.
    private static int PlaceOf(WebResourceKind kind)
    {
        return kind switch
        {
            WebResourceKind.Poster => (int)WebResourceKind.Picture,
            WebResourceKind.Audio => (int)WebResourceKind.Video,
            _ => (int)kind,
        };
    }

    private static string ExtensionOf(string mediaType)
    {
        return mediaType switch
        {
            "image/png" => "png",
            "image/jpeg" => "jpg",
            "image/gif" => "gif",
            "image/webp" => "webp",
            "image/avif" => "avif",
            "image/bmp" => "bmp",
            "image/tiff" => "tif",
            "image/svg+xml" => "svg",
            "image/x-emf" or "image/emf" => "emf",
            "image/x-wmf" or "image/wmf" => "wmf",
            "font/woff2" => "woff2",
            "font/woff" => "woff",
            "font/ttf" or "font/sfnt" => "ttf",
            "font/otf" => "otf",
            "application/vnd.ms-fontobject" => "eot",
            "video/mp4" => "mp4",
            "video/webm" => "webm",
            "video/ogg" => "ogv",
            "video/quicktime" => "mov",
            "audio/mpeg" => "mp3",
            "audio/mp4" => "m4a",
            "audio/ogg" => "ogg",
            "audio/wav" or "audio/x-wav" => "wav",
            "audio/webm" => "weba",
            "audio/aac" => "aac",
            "audio/flac" => "flac",
            "audio/aiff" => "aiff",
            "audio/midi" => "mid",
            "audio/x-ms-wma" => "wma",
            "video/x-ms-wmv" => "wmv",
            "video/x-msvideo" => "avi",
            "video/mpeg" => "mpeg",
            _ => "bin",
        };
    }

    private static string Hash12(BlobId id)
    {
        return id.ToHexPrefix(HashDigits);
    }

    private string BuildPath(WebResourceKind kind, string mediaType, BlobId id, string? semanticName, int slideNumber)
    {
        string extension = ExtensionOf(mediaType);
        switch (kind)
        {
            case WebResourceKind.SlideSvg:
                return "slides/slide-" + slideNumber.ToString(CultureInfo.InvariantCulture) + ".svg";
            case WebResourceKind.SlideImage:
                return "slides/slide-" + slideNumber.ToString(CultureInfo.InvariantCulture) + "." + extension;
            case WebResourceKind.Picture:
            case WebResourceKind.Poster:
                return "images/" + Hash12(id) + "." + extension;
            case WebResourceKind.Font:
                string family = string.IsNullOrEmpty(semanticName) ? Hash12(id) : Hash12(BlobId.Compute(Encoding.UTF8.GetBytes(semanticName)));
                return "fonts/" + family + "." + extension;
            case WebResourceKind.Video:
            case WebResourceKind.Audio:
                return "media/" + Hash12(id) + "." + extension;
            case WebResourceKind.CaptionTrack:
                return "captions/" + Hash12(id) + ".vtt";
            case WebResourceKind.Stylesheet:
                return "assets/powersharp-" + _version + ".css";
            default:
                return "assets/powersharp-" + _version + ".js";
        }
    }

    // A path that another resource has taken gets -2, -3, ... before its extension.
    private string MakeUnique(string path)
    {
        if (!_paths.Contains(path))
        {
            return path;
        }

        int dot = path.LastIndexOf('.');
        string stem = path[..dot];
        string extension = path[dot..];
        for (int n = 2; ; n++)
        {
            string candidate = stem + "-" + n.ToString(CultureInfo.InvariantCulture) + extension;
            if (!_paths.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private Entry Find(WebResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (resource.Id < 1 || resource.Id > _entries.Count || !_entries[resource.Id - 1].Resource.Equals(resource))
        {
            throw new ArgumentException("The resource does not belong to this registry.", nameof(resource));
        }

        return _entries[resource.Id - 1];
    }

    private sealed class Entry
    {
        public Entry(WebResource resource, ReadOnlyMemory<byte>? content)
        {
            Resource = resource;
            Content = content;
        }

        public WebResource Resource { get; }

        public ReadOnlyMemory<byte>? Content { get; set; }

        public Func<Stream>? Open { get; init; }

        public long Length { get; set; }

        public bool Written { get; set; }
    }
}
