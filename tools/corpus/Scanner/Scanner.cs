using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace PowerSharp.CorpusTool;

/// <summary>Defensive limits of the scanner (FR-TST-044). Corpus files may be malformed or hostile, so every loop is bounded.</summary>
internal sealed class ScanLimits
{
    /// <summary>Gets the limits used when none are given.</summary>
    public static ScanLimits Default { get; } = new();

    /// <summary>Gets the most ZIP entries that are looked at; the rest are ignored and <c>scan:limit:entries</c> is tagged.</summary>
    public int MaxEntries { get; init; } = 10_000;

    /// <summary>Gets the most decompressed bytes read from one XML part.</summary>
    public long MaxPartBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Gets the most decompressed bytes read from all parts of one file.</summary>
    public long MaxTotalBytes { get; init; } = 512L * 1024 * 1024;

    /// <summary>Gets the deepest XML element nesting that is read.</summary>
    public int MaxXmlDepth { get; init; } = 128;

    /// <summary>Gets the most tags kept for one file; further tags are dropped and <c>scan:limit:tags</c> is tagged.</summary>
    public int MaxTags { get; init; } = 20_000;

    /// <summary>Gets the largest compound file that is read.</summary>
    public long MaxCfbBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Gets the most directory entries read from a compound file.</summary>
    public int MaxCfbEntries { get; init; } = 10_000;

    /// <summary>Gets the deepest storage nesting followed in a compound file.</summary>
    public int MaxCfbDepth { get; init; } = 32;

    /// <summary>Gets the largest compound file stream that is read into memory.</summary>
    public long MaxStreamBytes { get; init; } = 128L * 1024 * 1024;

    /// <summary>Gets the most binary records visited in a PowerPoint document stream.</summary>
    public int MaxRecords { get; init; } = 200_000;
}

/// <summary>The outcome of scanning one file.</summary>
/// <param name="Format">The format tag value: <c>pptx</c>, <c>ppt</c>, <c>odp</c>, <c>unknown</c> and so on.</param>
/// <param name="Tags">The tags in ordinal order, without duplicates; they include <c>format:&lt;Format&gt;</c>.</param>
internal sealed record ScanResult(string Format, IReadOnlyList<string> Tags);

/// <summary>Raised when a defensive limit of <see cref="ScanLimits"/> is hit.</summary>
internal sealed class ScanLimitException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="kind">The limit that was hit, for example <c>part-bytes</c>.</param>
    public ScanLimitException(string kind)
        : base("scan limit exceeded: " + kind)
    {
        Kind = kind;
    }

    /// <summary>Gets the limit that was hit.</summary>
    public string Kind { get; }
}

/// <summary>
/// A set of tags. Tags are strings without whitespace and parentheses (the manifest schema pattern) of at most 300
/// characters, compared ordinally. Values are percent-encoded when they contain such characters.
/// </summary>
internal sealed class TagSet
{
    private const int MaxTagLength = 300;

    private readonly HashSet<string> _tags = new(StringComparer.Ordinal);
    private readonly int _max;
    private bool _overflow;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="max">The most tags kept.</param>
    public TagSet(int max)
    {
        _max = max;
    }

    /// <summary>Adds a tag whose text is already well formed.</summary>
    /// <param name="tag">The tag.</param>
    public void Add(string tag)
    {
        string text = Limit(tag);
        if (_tags.Contains(text))
        {
            return;
        }

        if (_tags.Count >= _max)
        {
            _overflow = true;
            return;
        }

        _tags.Add(text);
    }

    /// <summary>Adds <c>prefix + Encode(value)</c>.</summary>
    /// <param name="prefix">The tag prefix including its colon, for example <c>ns:</c>.</param>
    /// <param name="value">The raw value.</param>
    public void Add(string prefix, string value)
    {
        Add(prefix + Encode(value));
    }

    /// <summary>Tests whether a tag is present.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns><see langword="true"/> when present.</returns>
    public bool Contains(string tag)
    {
        return _tags.Contains(Limit(tag));
    }

    /// <summary>Tests whether any tag starts with a prefix.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    public bool HasPrefix(string prefix)
    {
        foreach (string tag in _tags)
        {
            if (tag.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns the tags in ordinal order.</summary>
    /// <returns>The sorted tags; <c>scan:limit:tags</c> is included when tags were dropped.</returns>
    public IReadOnlyList<string> ToSortedList()
    {
        List<string> list = [.. _tags];
        if (_overflow)
        {
            list.Add("scan:limit:tags");
        }

        list.Sort(StringComparer.Ordinal);
        return list;
    }

    /// <summary>
    /// Percent-encodes whitespace, control characters, parentheses and the percent sign (UTF-8, upper-case hexadecimal).
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <returns>The encoded value.</returns>
    public static string Encode(string value)
    {
        StringBuilder? builder = null;
        int index = 0;
        Span<byte> bytes = stackalloc byte[4];
        foreach (Rune rune in value.EnumerateRunes())
        {
            bool escape = rune.Value == '%' || rune.Value == '(' || rune.Value == ')' || Rune.IsWhiteSpace(rune) || Rune.IsControl(rune);
            if (escape && builder is null)
            {
                builder = new StringBuilder(value.Length + 8);
                builder.Append(value, 0, index);
            }

            if (builder is not null)
            {
                if (escape)
                {
                    int count = rune.EncodeToUtf8(bytes);
                    for (int i = 0; i < count; i++)
                    {
                        builder.Append('%').Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
                    }
                }
                else
                {
                    builder.Append(rune.ToString());
                }
            }

            index += rune.Utf16SequenceLength;
        }

        return builder?.ToString() ?? value;
    }

    private static string Limit(string tag)
    {
        if (tag.Length <= MaxTagLength)
        {
            return tag;
        }

        string cut = tag[..MaxTagLength];
        return char.IsHighSurrogate(cut[^1]) ? cut[..^1] : cut;
    }
}

/// <summary>Shared state of one scan: limits, tags, and the number of decompressed bytes read so far.</summary>
internal sealed class ScanContext
{
    private long _totalBytes;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="limits">The limits.</param>
    public ScanContext(ScanLimits limits)
    {
        Limits = limits;
        Tags = new TagSet(limits.MaxTags);
    }

    /// <summary>Gets the limits.</summary>
    public ScanLimits Limits { get; }

    /// <summary>Gets the tags found so far.</summary>
    public TagSet Tags { get; }

    /// <summary>Counts decompressed bytes against <see cref="ScanLimits.MaxTotalBytes"/>.</summary>
    /// <param name="count">The bytes read.</param>
    public void Charge(int count)
    {
        _totalBytes += count;
        if (_totalBytes > Limits.MaxTotalBytes)
        {
            throw new ScanLimitException("total-bytes");
        }
    }

    /// <summary>
    /// Runs one step of a scan. Limit hits and unreadable or malformed input become <c>scan:</c> tags instead of
    /// exceptions, so one bad part does not hide the tags of the others.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns><see langword="true"/> when the step completed.</returns>
    public bool Guard(Action step)
    {
        try
        {
            step();
            return true;
        }
        catch (ScanLimitException ex)
        {
            Tags.Add("scan:limit:" + ex.Kind);
        }
        catch (XmlException)
        {
            Tags.Add("scan:xml-error");
        }
        catch (CfbFormatException)
        {
            Tags.Add("scan:cfb-error");
        }
        catch (InvalidDataException)
        {
            Tags.Add("scan:zip-error");
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            Tags.Add("scan:read-error");
        }

        return false;
    }

    /// <summary>Opens a ZIP entry for reading with the part and total limits applied.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="maxBytes">The most decompressed bytes allowed for this entry.</param>
    /// <returns>The limited stream.</returns>
    public Stream OpenLimited(ZipArchiveEntry entry, long maxBytes)
    {
        return new LimitedReadStream(entry.Open(), this, Math.Min(maxBytes, Limits.MaxPartBytes), "part-bytes");
    }
}

/// <summary>A read-only stream that throws <see cref="ScanLimitException"/> after too many bytes.</summary>
internal sealed class LimitedReadStream : Stream
{
    private readonly Stream _inner;
    private readonly ScanContext _context;
    private readonly long _max;
    private readonly string _kind;
    private readonly bool _leaveOpen;
    private long _count;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The stream to read; it is disposed with this stream.</param>
    /// <param name="context">The scan the bytes are charged to.</param>
    /// <param name="max">The most bytes this stream returns.</param>
    /// <param name="kind">The limit kind named in the exception.</param>
    /// <param name="leaveOpen">Whether <paramref name="inner"/> stays open when this stream is disposed.</param>
    public LimitedReadStream(Stream inner, ScanContext context, long max, string kind, bool leaveOpen = false)
    {
        _leaveOpen = leaveOpen;
        _inner = inner;
        _context = context;
        _max = max;
        _kind = kind;
    }

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        return Count(_inner.Read(buffer, offset, count));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        return Count(_inner.Read(buffer));
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_leaveOpen)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private int Count(int read)
    {
        _count += read;
        if (_count > _max)
        {
            throw new ScanLimitException(_kind);
        }

        _context.Charge(read);
        return read;
    }
}

/// <summary>The root element of a parsed XML part.</summary>
/// <param name="Namespace">The namespace URI of the root, or empty.</param>
/// <param name="LocalName">The local name of the root.</param>
/// <param name="Attributes">The attributes of the root by expanded name (<c>{namespace}local</c>); values are cut at 256 characters.</param>
internal sealed record XmlRoot(string Namespace, string LocalName, IReadOnlyDictionary<string, string> Attributes)
{
    /// <summary>Builds the key of <see cref="Attributes"/> for an attribute.</summary>
    /// <param name="ns">The attribute namespace, or empty.</param>
    /// <param name="local">The local name.</param>
    /// <returns>The key.</returns>
    public static string Key(string ns, string local)
    {
        return ns.Length == 0 ? local : "{" + ns + "}" + local;
    }

    /// <summary>Gets an attribute of the root.</summary>
    /// <param name="ns">The attribute namespace, or empty.</param>
    /// <param name="local">The local name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string? Get(string ns, string local)
    {
        return Attributes.TryGetValue(Key(ns, local), out string? value) ? value : null;
    }
}

/// <summary>
/// Reads one XML part and adds a tag for each namespace (<c>ns:</c>) and each element (<c>el:</c>); an optional
/// handler sees every start tag.
/// </summary>
internal static class XmlFeatures
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const int MaxAttributeValueLength = 256;

    /// <summary>Reads a part.</summary>
    /// <param name="input">The part content, already limited.</param>
    /// <param name="context">The scan.</param>
    /// <param name="onElement">Called for each start tag with the reader on the element, or <see langword="null"/>.</param>
    /// <returns>The root element, or <see langword="null"/> when the part has none.</returns>
    /// <exception cref="XmlException">The part is not well-formed or has a DOCTYPE.</exception>
    /// <exception cref="ScanLimitException">The nesting or size limit was hit.</exception>
    public static XmlRoot? Collect(Stream input, ScanContext context, Action<XmlReader>? onElement)
    {
        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = context.Limits.MaxPartBytes,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
            CloseInput = false,
        };

        XmlRoot? root = null;
        using var reader = XmlReader.Create(input, settings);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.Depth >= context.Limits.MaxXmlDepth)
            {
                throw new ScanLimitException("xml-depth");
            }

            string ns = reader.NamespaceURI;
            if (ns.Length > 0)
            {
                context.Tags.Add("ns:", ns);
            }

            context.Tags.Add(ElementTag(ns, reader.LocalName));

            bool isRoot = root is null;
            Dictionary<string, string>? rootAttributes = isRoot ? new Dictionary<string, string>(StringComparer.Ordinal) : null;
            if (reader.HasAttributes)
            {
                while (reader.MoveToNextAttribute())
                {
                    string attributeNamespace = reader.NamespaceURI;
                    if (attributeNamespace == XmlnsNamespace)
                    {
                        continue;
                    }

                    if (attributeNamespace.Length > 0 && attributeNamespace != XmlNamespace)
                    {
                        context.Tags.Add("ns:", attributeNamespace);
                    }

                    if (rootAttributes is not null)
                    {
                        string value = reader.Value;
                        rootAttributes[XmlRoot.Key(attributeNamespace, reader.LocalName)] = value.Length > MaxAttributeValueLength ? value[..MaxAttributeValueLength] : value;
                    }
                }

                reader.MoveToElement();
            }

            if (rootAttributes is not null)
            {
                root = new XmlRoot(ns, reader.LocalName, rootAttributes);
            }

            onElement?.Invoke(reader);
        }

        return root;
    }

    private static string ElementTag(string ns, string local)
    {
        string prefix = ns.Length == 0 ? "-" : NamespaceNames.Prefix(ns);
        return "el:" + TagSet.Encode(prefix) + ":" + TagSet.Encode(local);
    }
}

/// <summary>
/// Stable short names for well-known namespaces, so that <c>el:p:sp</c> means the same in every file whatever prefix
/// the producer chose, and in both OOXML conformance classes. Namespaces that are not listed are named by their URI.
/// </summary>
internal static class NamespaceNames
{
    private const string Ooxml = "http://schemas.openxmlformats.org/";
    private const string Strict = "http://purl.oclc.org/ooxml/";
    private const string Odf = "urn:oasis:names:tc:opendocument:xmlns:";

    private static readonly Dictionary<string, string> s_prefixes = Build();

    /// <summary>Returns the stable name of a namespace.</summary>
    /// <param name="uri">The namespace URI.</param>
    /// <returns>The short name, or the URI itself.</returns>
    public static string Prefix(string uri)
    {
        return s_prefixes.TryGetValue(uri, out string? prefix) ? prefix : uri;
    }

    private static Dictionary<string, string> Build()
    {
        Dictionary<string, string> map = new(StringComparer.Ordinal);

        void Add(string prefix, params string[] uris)
        {
            foreach (string uri in uris)
            {
                map[uri] = prefix;
            }
        }

        void Pair(string prefix, string transitional, string strict)
        {
            Add(prefix, Ooxml + transitional, Strict + strict);
        }

        Pair("p", "presentationml/2006/main", "presentationml/main");
        Pair("a", "drawingml/2006/main", "drawingml/main");
        Pair("r", "officeDocument/2006/relationships", "officeDocument/relationships");
        Pair("c", "drawingml/2006/chart", "drawingml/chart");
        Pair("cdr", "drawingml/2006/chartDrawing", "drawingml/chartDrawing");
        Pair("dgm", "drawingml/2006/diagram", "drawingml/diagram");
        Pair("pic", "drawingml/2006/picture", "drawingml/picture");
        Pair("lc", "drawingml/2006/lockedCanvas", "drawingml/lockedCanvas");
        Pair("xdr", "drawingml/2006/spreadsheetDrawing", "drawingml/spreadsheetDrawing");
        Pair("wp", "drawingml/2006/wordprocessingDrawing", "drawingml/wordprocessingDrawing");
        Pair("m", "officeDocument/2006/math", "officeDocument/math");
        Pair("s", "officeDocument/2006/sharedTypes", "officeDocument/sharedTypes");
        Pair("ep", "officeDocument/2006/extended-properties", "officeDocument/extendedProperties");
        Pair("vt", "officeDocument/2006/docPropsVTypes", "officeDocument/docPropsVTypes");
        Pair("custprops", "officeDocument/2006/custom-properties", "officeDocument/customProperties");
        Pair("x", "spreadsheetml/2006/main", "spreadsheetml/main");
        Pair("w", "wordprocessingml/2006/main", "wordprocessingml/main");
        Add("cp", Ooxml + "package/2006/metadata/core-properties");
        Add("pr", Ooxml + "package/2006/relationships");
        Add("ctypes", Ooxml + "package/2006/content-types");
        Add("mc", Ooxml + "markup-compatibility/2006");
        Add("dc", "http://purl.org/dc/elements/1.1/");
        Add("dcterms", "http://purl.org/dc/terms/");
        Add("dcmitype", "http://purl.org/dc/dcmitype/");
        Add("xsi", "http://www.w3.org/2001/XMLSchema-instance");
        Add("p14", "http://schemas.microsoft.com/office/powerpoint/2010/main");
        Add("p15", "http://schemas.microsoft.com/office/powerpoint/2012/main");
        Add("a14", "http://schemas.microsoft.com/office/drawing/2010/main");
        Add("a15", "http://schemas.microsoft.com/office/drawing/2012/main");
        Add("a16", "http://schemas.microsoft.com/office/drawing/2014/main");
        Add("v", "urn:schemas-microsoft-com:vml");
        Add("o", "urn:schemas-microsoft-com:office:office");
        Add("pvml", "urn:schemas-microsoft-com:office:powerpoint");

        foreach (string name in new[] { "office", "style", "text", "table", "presentation", "dr3d", "chart", "form", "script", "config", "meta", "manifest" })
        {
            Add(name, Odf + name + ":1.0");
        }

        Add("draw", Odf + "drawing:1.0");
        Add("number", Odf + "datastyle:1.0");
        Add("anim", Odf + "animation:1.0");
        Add("fo", Odf + "xsl-fo-compatible:1.0");
        Add("svg", Odf + "svg-compatible:1.0");
        Add("smil", Odf + "smil-compatible:1.0");
        Add("loext", "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0");
        Add("xlink", "http://www.w3.org/1999/xlink");
        Add("mathml", "http://www.w3.org/1998/Math/MathML");
        Add("xforms", "http://www.w3.org/2002/xforms");
        Add("ooo", "http://openoffice.org/2004/office");
        Add("ooow", "http://openoffice.org/2004/writer");
        Add("oooc", "http://openoffice.org/2004/calc");
        return map;
    }
}

/// <summary>
/// The corpus feature scanner (T36.02.05, FR-TST-044). It computes tags from file content only (no file name, no
/// clock, no randomness), using <c>System.IO.Compression</c>, <c>System.Xml</c> and a minimal compound file reader, and
/// no PowerSharp assembly. The same bytes give the same tags.
/// </summary>
/// <remarks>
/// <para>Tag scheme (every tag is <c>kind:value</c> or a bare word; values are percent-encoded where needed, see <see cref="TagSet.Encode"/>):</para>
/// <list type="bullet">
/// <item><c>format:&lt;f&gt;</c>: <c>pptx potx ppsx pptm potm ppsm ppam</c> (by the content type of the main part), <c>ppt</c>, <c>odp otp fodp fotp</c>, <c>ooxml</c> (encrypted package whose kind is hidden), <c>unknown</c>.</item>
/// <item><c>container:&lt;c&gt;</c>: <c>zip</c>, <c>cfb</c>, <c>xml</c>, <c>empty</c>, <c>unrecognized</c>.</item>
/// <item><c>conformance:ooxml-strict|ooxml-transitional|ooxml-unknown</c> (by the namespace of the main part) and <c>conformance:odf-&lt;version&gt;</c> or <c>odf-unknown</c>.</item>
/// <item><c>ct:&lt;content-type&gt;</c> of every OPC part (or ODF manifest media type); <c>part:&lt;name&gt;</c> of every part, digits of the last path segment replaced by <c>#</c>; <c>mimetype:&lt;m&gt;</c> of an ODF package.</item>
/// <item><c>rel:&lt;type&gt;</c> and <c>rel-external:&lt;type&gt;</c> for each relationship type (internal or <c>TargetMode="External"</c>).</item>
/// <item><c>ns:&lt;uri&gt;</c> for each namespace used by an element or attribute; <c>el:&lt;name&gt;:&lt;local&gt;</c> for each element, where name is the short name of <see cref="NamespaceNames"/> (or the URI, or <c>-</c> for no namespace).</item>
/// <item><c>cfb:&lt;path&gt;</c> for each storage and stream of a compound file.</item>
/// <item><c>encrypted</c> with <c>encrypted:ooxml|odf|ppt|zip</c> (and <c>encryption:ooxml-agile|standard|extensible|unknown</c>); <c>macros</c> with <c>macro:vba|vba-signature|basic|script</c>; <c>embedded</c> with <c>embedded:ole|ole-link|package|activex|odf-object</c>.</item>
/// <item><c>scan:&lt;problem&gt;</c>: the scanner could not read part of the file (<c>scan:xml-error</c>, <c>scan:zip-error</c>, <c>scan:cfb-error</c>, <c>scan:read-error</c>, <c>scan:no-content-type</c>, <c>scan:duplicate-part</c>) or hit a limit (<c>scan:limit:&lt;kind&gt;</c>). These say nothing about the file being malformed on purpose; <c>malformed</c> and <c>hostile</c> are manual tags.</item>
/// </list>
/// </remarks>
internal static class Scanner
{
    private static readonly byte[] s_cfbSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Scans a file on disk.</summary>
    /// <param name="path">The file.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
    /// <returns>The result.</returns>
    public static ScanResult ScanFile(string path, ScanLimits? limits = null)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        return Scan(stream, limits);
    }

    /// <summary>Scans a seekable stream from its start.</summary>
    /// <param name="stream">The stream; it is not closed.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
    /// <returns>The result.</returns>
    public static ScanResult Scan(Stream stream, ScanLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("The scanner needs a readable, seekable stream.", nameof(stream));
        }

        ScanContext context = new(limits ?? ScanLimits.Default);
        stream.Position = 0;
        string format;
        byte[] head = new byte[1024];
        int headLength = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        if (headLength == 0)
        {
            context.Tags.Add("container:empty");
            format = "unknown";
        }
        else if (headLength >= 4 && head[0] == 'P' && head[1] == 'K' && ((head[2] == 3 && head[3] == 4) || (head[2] == 5 && head[3] == 6)))
        {
            format = ScanZip(stream, context);
        }
        else if (headLength >= s_cfbSignature.Length && head.AsSpan(0, s_cfbSignature.Length).SequenceEqual(s_cfbSignature))
        {
            format = CfbScanner.Scan(stream, context);
        }
        else if (LooksLikeXml(head.AsSpan(0, headLength)))
        {
            format = OdfScanner.ScanFlat(stream, context);
        }
        else
        {
            context.Tags.Add("container:unrecognized");
            format = "unknown";
        }

        context.Tags.Add("format:" + format);
        AddCategories(context.Tags);
        return new ScanResult(format, context.Tags.ToSortedList());
    }

    /// <summary>Returns the normalized form of a part name for <c>part:</c> tags: leading slash, digits of the last segment replaced by <c>#</c>.</summary>
    /// <param name="name">The part name or ZIP entry name.</param>
    /// <returns>The normalized name.</returns>
    public static string NormalizePartName(string name)
    {
        string full = name.StartsWith('/') ? name : "/" + name;
        int slash = full.LastIndexOf('/');
        StringBuilder builder = new(full.Length);
        builder.Append(full, 0, slash + 1);
        bool inDigits = false;
        for (int i = slash + 1; i < full.Length; i++)
        {
            char c = full[i];
            if (c is >= '0' and <= '9')
            {
                if (!inDigits)
                {
                    builder.Append('#');
                }

                inDigits = true;
            }
            else
            {
                inDigits = false;
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static string ScanZip(Stream stream, ScanContext context)
    {
        context.Tags.Add("container:zip");
        ZipArchive? archive = null;
        ZipPackage? opened = null;
        try
        {
            if (!context.Guard(() => archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
                || !context.Guard(() => opened = ZipPackage.Create(archive!, context)))
            {
                return "unknown";
            }

            ZipPackage package = opened!;
            if (package.Has("mimetype") || (package.Has("META-INF/manifest.xml") && !package.Has("[Content_Types].xml")))
            {
                return OdfScanner.ScanPackage(package, context);
            }

            if (package.Has("[Content_Types].xml"))
            {
                return OoxmlScanner.Scan(package, context);
            }

            return "unknown";
        }
        finally
        {
            archive?.Dispose();
        }
    }

    private static bool LooksLikeXml(ReadOnlySpan<byte> head)
    {
        int i = 0;
        if (head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF)
        {
            i = 3;
        }

        while (i < head.Length && head[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            i++;
        }

        return i < head.Length && head[i] == (byte)'<';
    }

    private static void AddCategories(TagSet tags)
    {
        foreach ((string prefix, string bare) in new[] { ("encrypted:", "encrypted"), ("macro:", "macros"), ("embedded:", "embedded") })
        {
            if (tags.HasPrefix(prefix))
            {
                tags.Add(bare);
            }
        }
    }
}

/// <summary>The entries of a ZIP archive by name, with the entry limit applied.</summary>
internal sealed class ZipPackage
{
    private readonly Dictionary<string, ZipArchiveEntry> _byName;

    private ZipPackage(List<ZipArchiveEntry> entries, Dictionary<string, ZipArchiveEntry> byName)
    {
        Entries = entries;
        _byName = byName;
    }

    /// <summary>Gets the file entries (not directories) in ordinal name order, without repeated names.</summary>
    public IReadOnlyList<ZipArchiveEntry> Entries { get; }

    /// <summary>Gets the names of directory entries (ending with a slash) in ordinal order.</summary>
    public IReadOnlyList<string> Directories { get; private init; } = [];

    /// <summary>Reads the entries of an archive.</summary>
    /// <param name="archive">The archive.</param>
    /// <param name="context">The scan.</param>
    /// <returns>The package.</returns>
    public static ZipPackage Create(ZipArchive archive, ScanContext context)
    {
        List<ZipArchiveEntry> files = [];
        List<string> directories = [];
        Dictionary<string, ZipArchiveEntry> byName = new(StringComparer.Ordinal);
        int seen = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (++seen > context.Limits.MaxEntries)
            {
                context.Tags.Add("scan:limit:entries");
                break;
            }

            string name = entry.FullName;
            if (name.EndsWith('/'))
            {
                directories.Add(name);
            }
            else if (byName.TryAdd(name, entry))
            {
                files.Add(entry);
            }
            else
            {
                context.Tags.Add("scan:duplicate-part");
            }
        }

        files.Sort(static (a, b) => string.CompareOrdinal(a.FullName, b.FullName));
        directories.Sort(StringComparer.Ordinal);
        return new ZipPackage(files, byName) { Directories = directories };
    }

    /// <summary>Tests whether an entry exists (exact, case-sensitive name).</summary>
    /// <param name="name">The entry name.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool Has(string name)
    {
        return _byName.ContainsKey(name);
    }

    /// <summary>Finds an entry by exact name.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public ZipArchiveEntry? Find(string name)
    {
        return _byName.GetValueOrDefault(name);
    }
}

/// <summary>The <c>scan</c> command of <c>powersharp-corpus</c>.</summary>
internal static class ScanCommand
{
    private static readonly string[] s_skippedDirectories = [".git", "Aspose.Slides"];

    /// <summary>Scans a file or every file below a directory and prints the tags.</summary>
    /// <param name="target">The file or directory, absolute or relative to <paramref name="currentDirectory"/>.</param>
    /// <param name="currentDirectory">The directory relative paths are resolved against.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(string target, string currentDirectory, TextWriter output, TextWriter error)
    {
        string full = Path.GetFullPath(target, currentDirectory);
        List<(string Display, string Path)> files = [];
        if (File.Exists(full))
        {
            files.Add((target.Replace('\\', '/'), full));
        }
        else if (Directory.Exists(full))
        {
            Collect(full, string.Empty, files);
            files.Sort(static (a, b) => string.CompareOrdinal(a.Display, b.Display));
        }
        else
        {
            error.WriteLine(FormattableString.Invariant($"scan target not found: '{target}'"));
            error.WriteLine("Run 'powersharp-corpus help' for usage.");
            return Cli.UsageError;
        }

        int errors = 0;
        foreach ((string display, string path) in files)
        {
            ScanResult result;
            try
            {
                result = Scanner.ScanFile(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                output.WriteLine(new Finding("SCN001", display, 0, "the file cannot be read: " + ex.Message).ToString());
                errors++;
                continue;
            }

            output.WriteLine(display);
            foreach (string tag in result.Tags)
            {
                output.WriteLine("  " + tag);
            }
        }

        output.WriteLine(FormattableString.Invariant($"corpus scan: {files.Count} files, {errors} errors."));
        return errors == 0 ? Cli.Success : Cli.ValidationFailed;
    }

    private static void Collect(string directory, string relative, List<(string Display, string Path)> files)
    {
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            files.Add((relative + Path.GetFileName(file), file));
        }

        foreach (string sub in Directory.EnumerateDirectories(directory))
        {
            string name = Path.GetFileName(sub);
            if (Array.Exists(s_skippedDirectories, skipped => string.Equals(skipped, name, StringComparison.OrdinalIgnoreCase))
                || (File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            Collect(sub, relative + name + "/", files);
        }
    }
}
