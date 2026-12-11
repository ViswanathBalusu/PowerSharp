using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace PowerSharp.CorpusTool;

/// <summary>One finding of the privacy scan (FR-TST-073, FR-TST-074).</summary>
/// <param name="Code">The rule code, <c>PRVnnn</c>.</param>
/// <param name="Rejects">Whether the file must not enter the corpus (Aspose software); other findings need a maintainer's review.</param>
/// <param name="Location">Where the scanner found it: a part, stream or element of the file.</param>
/// <param name="Message">What it found. Personal data is masked: the finding names the kind and the place, never the full value.</param>
internal sealed record PrivacyFinding(string Code, bool Rejects, string Location, string Message)
{
    /// <summary>Formats the finding as <c>file: error|warning CODE: location: message</c>.</summary>
    /// <param name="file">The file the finding is reported against: a path or a corpus id.</param>
    /// <returns>The formatted finding.</returns>
    public string Format(string file)
    {
        return FormattableString.Invariant($"{file}: {(Rejects ? "error" : "warning")} {Code}: {Location}: {Message}");
    }
}

/// <summary>The outcome of the privacy scan of one file.</summary>
/// <param name="Findings">The findings in deterministic order: code, location, message (ordinal).</param>
internal sealed record PrivacyScanResult(IReadOnlyList<PrivacyFinding> Findings)
{
    /// <summary>Gets a value that tells whether the file was produced by Aspose software and must be rejected.</summary>
    public bool Rejected => Findings.Any(static f => f.Rejects);

    /// <summary>Gets the findings a maintainer has to review.</summary>
    public IReadOnlyList<PrivacyFinding> ReviewFindings => [.. Findings.Where(static f => !f.Rejects)];
}

/// <summary>Collects privacy findings without duplicates, with at most <see cref="MaxPerCode"/> per rule.</summary>
internal sealed class PrivacyCollector
{
    /// <summary>The most findings kept per rule code; the others are counted in a PRV099 finding.</summary>
    public const int MaxPerCode = 25;

    private readonly HashSet<(string Code, string Location, string Message)> _seen = [];
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _omitted = new(StringComparer.Ordinal);
    private readonly List<PrivacyFinding> _findings = [];

    /// <summary>Adds a finding.</summary>
    /// <param name="code">The rule code.</param>
    /// <param name="rejects">Whether the finding rejects the file.</param>
    /// <param name="location">Where it was found.</param>
    /// <param name="message">What was found; masked.</param>
    public void Add(string code, bool rejects, string location, string message)
    {
        if (!_seen.Add((code, location, message)))
        {
            return;
        }

        int count = _counts.GetValueOrDefault(code) + 1;
        _counts[code] = count;
        if (!rejects && count > MaxPerCode)
        {
            _omitted[code] = _omitted.GetValueOrDefault(code) + 1;
            return;
        }

        _findings.Add(new PrivacyFinding(code, rejects, location, message));
    }

    /// <summary>Returns the findings in deterministic order.</summary>
    /// <returns>The findings.</returns>
    public IReadOnlyList<PrivacyFinding> Finish()
    {
        List<PrivacyFinding> all = [.. _findings];
        foreach ((string code, int omitted) in _omitted)
        {
            all.Add(new PrivacyFinding("PRV099", false, "(file)", FormattableString.Invariant($"{omitted} more {code} findings are not listed; the file has many of them")));
        }

        return [.. all
            .OrderBy(static f => f.Code, StringComparer.Ordinal)
            .ThenBy(static f => f.Location, StringComparer.Ordinal)
            .ThenBy(static f => f.Message, StringComparer.Ordinal)];
    }
}

/// <summary>
/// The text rules of the privacy scan: e-mail addresses, phone numbers, local file paths and the Aspose marker, and the
/// masking that keeps the values themselves out of findings and logs. The matching is a heuristic that prefers a false
/// alarm (a reviewer dismisses it) to a miss.
/// </summary>
internal static class PrivacyText
{
    private const int MaxTextLength = 100_000;

    private static readonly string[] s_fileExtensions = ["png", "jpg", "jpeg", "gif", "svg", "bmp", "tif", "tiff", "webp", "emf", "wmf", "xml", "rels"];

    private static readonly Regex s_email = new(
        @"[A-Za-z0-9._%+'\-]{1,64}@[A-Za-z0-9\-]{1,63}(?:\.[A-Za-z0-9\-]{1,63})*\.[A-Za-z]{2,24}",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex s_phoneCandidate = new(
        @"\+?\(?[0-9][0-9 ().\-]{5,22}[0-9]",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex[] s_phoneShapes =
    [
        new(@"^\+\d{1,3}[ .\-]?\(?\d{1,4}\)?(?:[ .\-]?\d{2,5}){2,4}$", RegexOptions.CultureInvariant),
        new(@"^\(\d{2,5}\)[ .\-]?\d{3,5}(?:[ .\-]?\d{2,5}){0,2}$", RegexOptions.CultureInvariant),
        new(@"^\d{3}[ .\-]\d{3}[ .\-]\d{4}$", RegexOptions.CultureInvariant),
        new(@"^0\d{1,4}[ .\-]\d{3,}(?:[ .\-]\d+)*$", RegexOptions.CultureInvariant),
        new(@"^0\d{9,11}$", RegexOptions.CultureInvariant),
        new(@"^\d{2}(?:[ .\-]\d{2}){4}$", RegexOptions.CultureInvariant),
    ];

    private static readonly Regex s_path = new(
        @"[A-Za-z]:[\\/][^\s""'<>|]{1,200}|\\\\[^\s\\""'<>|]{1,100}\\[^\s""'<>|]{0,200}|file:///?[^\s""'<>]{1,200}|/(?:Users|home)/[^\s/""'<>|]{1,100}[^\s""'<>|]{0,200}",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex s_scheme = new(@"^[A-Za-z][A-Za-z0-9+.\-]+:", RegexOptions.CultureInvariant);

    /// <summary>Tells whether a text mentions Aspose software.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool MentionsAspose(string? text)
    {
        return text is not null && text.Contains("Aspose", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Scans a text for e-mail addresses, phone numbers, local paths and the Aspose marker (PRV001, PRV002, PRV008, PRV021).</summary>
    /// <param name="collector">Receives the findings.</param>
    /// <param name="location">Where the text is.</param>
    /// <param name="text">The text; only the first 100,000 characters are scanned.</param>
    /// <param name="phones">Whether to look for phone numbers.</param>
    public static void ScanText(PrivacyCollector collector, string location, string text, bool phones = true)
    {
        string scanned = text.Length > MaxTextLength ? text[..MaxTextLength] : text;
        if (scanned.Length < 4)
        {
            return;
        }

        if (MentionsAspose(scanned))
        {
            collector.Add("PRV021", true, location, "the text mentions Aspose; files produced by Aspose software or taken from Aspose samples never enter the corpus (ADR-0006, FR-TST-074)");
        }

        FindEmails(collector, location, scanned);
        if (phones)
        {
            FindPhones(collector, location, scanned);
        }

        foreach (Match match in s_path.Matches(scanned))
        {
            if (match.Value.Length > 3 && (match.Index == 0 || !char.IsLetterOrDigit(scanned[match.Index - 1])))
            {
                collector.Add("PRV008", false, location, "local file path " + MaskPath(match.Value));
            }
        }
    }

    /// <summary>Checks a link target (PRV001 for <c>mailto:</c>, PRV002 for <c>tel:</c>, PRV008 for local files).</summary>
    /// <param name="collector">Receives the findings.</param>
    /// <param name="location">Where the link is.</param>
    /// <param name="target">The link target.</param>
    /// <param name="relativeIsLocal">Whether a target without a scheme refers to a file next to the document (true for OPC external relationships).</param>
    public static void ScanLink(PrivacyCollector collector, string location, string target, bool relativeIsLocal)
    {
        string text = target.Trim();
        if (text.Length == 0 || text[0] == '#')
        {
            return;
        }

        if (MentionsAspose(text))
        {
            collector.Add("PRV021", true, location, "the link mentions Aspose; files produced by Aspose software never enter the corpus (ADR-0006, FR-TST-074)");
        }

        if (text.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("sms:", StringComparison.OrdinalIgnoreCase))
        {
            collector.Add("PRV002", false, location, "phone number in a link " + MaskPhone(text[(text.IndexOf(':', StringComparison.Ordinal) + 1)..]));
            return;
        }

        FindEmails(collector, location, text);
        bool isDrivePath = text.Length >= 3 && char.IsAsciiLetter(text[0]) && text[1] == ':' && text[2] is '\\' or '/';
        bool isScheme = !isDrivePath && s_scheme.IsMatch(text);
        bool isPath = isDrivePath
            || text.StartsWith("\\\\", StringComparison.Ordinal)
            || text.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("/Users/", StringComparison.Ordinal)
            || text.StartsWith("/home/", StringComparison.Ordinal)
            || (relativeIsLocal && !isScheme);
        if (isPath)
        {
            collector.Add("PRV008", false, location, "link to a local file " + MaskPath(text));
        }
    }

    /// <summary>Masks an e-mail address: first character of the local part and the top-level domain remain.</summary>
    /// <param name="value">The address.</param>
    /// <returns>For example <c>j***@***.com</c>.</returns>
    public static string MaskEmail(string value)
    {
        int at = value.LastIndexOf('@');
        if (at <= 0)
        {
            return MaskName(value);
        }

        int dot = value.LastIndexOf('.');
        string top = dot > at ? value[(dot + 1)..] : string.Empty;
        return FirstRune(value) + "***@***" + (top.Length > 0 ? "." + top : string.Empty);
    }

    /// <summary>Masks a phone number: every digit but the last two becomes <c>*</c>.</summary>
    /// <param name="value">The number.</param>
    /// <returns>For example <c>+** ** *****67</c>.</returns>
    public static string MaskPhone(string value)
    {
        string trimmed = value.Trim();
        if (trimmed.Length > 40)
        {
            trimmed = trimmed[..40];
        }

        int digits = trimmed.Count(char.IsAsciiDigit);
        int seen = 0;
        StringBuilder text = new(trimmed.Length);
        foreach (char c in trimmed)
        {
            if (char.IsAsciiDigit(c))
            {
                text.Append(++seen > digits - 2 ? c : '*');
            }
            else
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }

    /// <summary>Masks a name or any free text: each word keeps its first character and at most three <c>*</c>.</summary>
    /// <param name="value">The text.</param>
    /// <returns>For example <c>J*** D**</c>.</returns>
    public static string MaskName(string value)
    {
        StringBuilder text = new();
        int words = 0;
        foreach (string word in value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (++words > 6)
            {
                text.Append(" ...");
                break;
            }

            if (text.Length > 0)
            {
                text.Append(' ');
            }

            Rune first = word.EnumerateRunes().First();
            int rest = word.EnumerateRunes().Count() - 1;
            text.Append(first.ToString()).Append('*', Math.Min(rest, 3));
        }

        return text.Length == 0 ? "(empty)" : text.ToString();
    }

    /// <summary>Masks a path: the drive or scheme stays, every other segment keeps only its first character.</summary>
    /// <param name="value">The path.</param>
    /// <returns>For example <c>C:\U***\j***\d***</c>.</returns>
    public static string MaskPath(string value)
    {
        string text = value.Length > 120 ? value[..120] : value;
        StringBuilder result = new();
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] is not ('\\' or '/'))
            {
                continue;
            }

            string segment = text[start..i];
            bool keep = start == 0 && (segment.EndsWith(':') || segment.Length == 0);
            result.Append(keep || segment.Length == 0 ? segment : MaskName(segment));
            if (i < text.Length)
            {
                result.Append(text[i]);
            }

            start = i + 1;
        }

        return result.ToString();
    }

    private static string FirstRune(string value)
    {
        return value.EnumerateRunes().First().ToString();
    }

    private static void FindEmails(PrivacyCollector collector, string location, string text)
    {
        foreach (Match match in s_email.Matches(text))
        {
            int dot = match.Value.LastIndexOf('.');
            string top = match.Value[(dot + 1)..];
            if (Array.Exists(s_fileExtensions, extension => string.Equals(extension, top, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            collector.Add("PRV001", false, location, "e-mail address " + MaskEmail(match.Value));
        }
    }

    private static void FindPhones(PrivacyCollector collector, string location, string text)
    {
        foreach (Match match in s_phoneCandidate.Matches(text))
        {
            int before = match.Index - 1;
            if (before >= 0 && (char.IsLetterOrDigit(text[before]) || text[before] == '_'))
            {
                continue;
            }

            int after = match.Index + match.Length;
            if (after < text.Length && (char.IsLetterOrDigit(text[after]) || text[after] == '_'))
            {
                continue;
            }

            MatchPhone(collector, location, match.Value.Trim(), 0);
        }
    }

    private static void MatchPhone(PrivacyCollector collector, string location, string candidate, int depth)
    {
        if (candidate.Length < 7 || depth > 4)
        {
            return;
        }

        // The longest prefix that ends at a digit before a space or at the end and has the shape of a phone number.
        for (int end = candidate.Length; end >= 7; end--)
        {
            if (!char.IsAsciiDigit(candidate[end - 1]) || (end < candidate.Length && candidate[end] != ' '))
            {
                continue;
            }

            string prefix = candidate[..end];
            int digits = prefix.Count(char.IsAsciiDigit);
            if (digits is >= 7 and <= 15 && Array.Exists(s_phoneShapes, shape => shape.IsMatch(prefix)))
            {
                collector.Add("PRV002", false, location, "phone number " + MaskPhone(prefix));
                MatchPhone(collector, location, candidate[end..].Trim(), depth + 1);
                return;
            }
        }
    }
}

/// <summary>A start or end tag of an XML part, for <see cref="PrivacyXmlVisitor"/>.</summary>
/// <param name="Namespace">The namespace URI.</param>
/// <param name="Local">The local name.</param>
internal readonly record struct XmlName(string Namespace, string Local);

/// <summary>Reads the nodes of one XML part for the privacy scan. The reader prohibits DTDs, never resolves anything and stops at the nesting limit.</summary>
internal abstract class PrivacyXmlVisitor
{
    private static readonly string[] s_textAttributes = ["descr", "title", "name", "tooltip", "userId", "author", "displayName", "email", "href"];

    /// <summary>Initializes a new instance.</summary>
    /// <param name="collector">Receives the findings.</param>
    /// <param name="location">The part the XML is in.</param>
    protected PrivacyXmlVisitor(PrivacyCollector collector, string location)
    {
        Collector = collector;
        Location = location;
    }

    /// <summary>Gets the collector.</summary>
    protected PrivacyCollector Collector { get; }

    /// <summary>Gets the part name.</summary>
    protected string Location { get; }

    /// <summary>Reads a part.</summary>
    /// <param name="input">The limited part content.</param>
    /// <param name="context">The scan.</param>
    /// <param name="visitor">The visitor.</param>
    public static void Run(Stream input, ScanContext context, PrivacyXmlVisitor visitor)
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

        List<XmlName> path = [];
        using var reader = XmlReader.Create(input, settings);
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    if (reader.Depth >= context.Limits.MaxXmlDepth)
                    {
                        throw new ScanLimitException("xml-depth");
                    }

                    path.Add(new XmlName(reader.NamespaceURI, reader.LocalName));
                    bool empty = reader.IsEmptyElement;
                    visitor.Element(reader, path);
                    if (empty)
                    {
                        visitor.EndElement(reader, path);
                        path.RemoveAt(path.Count - 1);
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                    visitor.Text(reader.Value, path);
                    break;
                case XmlNodeType.EndElement:
                    visitor.EndElement(reader, path);
                    path.RemoveAt(path.Count - 1);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Handles a start tag; the reader is on the element, and a visitor that moves to an attribute moves back.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="path">The open elements, the current one last.</param>
    public virtual void Element(XmlReader reader, IReadOnlyList<XmlName> path)
    {
        if (!reader.HasAttributes)
        {
            return;
        }

        while (reader.MoveToNextAttribute())
        {
            if (Array.IndexOf(s_textAttributes, reader.LocalName) >= 0 && reader.Value.Length > 0)
            {
                if (reader.LocalName == "href")
                {
                    PrivacyText.ScanLink(Collector, Location, reader.Value, relativeIsLocal: false);
                }
                else
                {
                    PrivacyText.ScanText(Collector, Location, reader.Value);
                }
            }
        }

        reader.MoveToElement();
    }

    /// <summary>Handles a text node.</summary>
    /// <param name="text">The text.</param>
    /// <param name="path">The open elements, the current one last.</param>
    public virtual void Text(string text, IReadOnlyList<XmlName> path)
    {
        PrivacyText.ScanText(Collector, Location, text);
    }

    /// <summary>Handles an end tag; <paramref name="path"/> still holds the closed element.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="path">The open elements, the closed one last.</param>
    public virtual void EndElement(XmlReader reader, IReadOnlyList<XmlName> path)
    {
    }

    /// <summary>Reports a producer string: PRV020 when it names Aspose software.</summary>
    /// <param name="value">The producer string.</param>
    /// <param name="source">The element or property it came from.</param>
    protected void CheckProducer(string value, string source)
    {
        if (PrivacyText.MentionsAspose(value))
        {
            Collector.Add("PRV020", true, Location, FormattableString.Invariant($"the producer string in {source} names Aspose software ('{Clip(value)}'); files produced by Aspose software never enter the corpus (ADR-0006, FR-TST-074)"));
        }
    }

    /// <summary>Clips a string for a message.</summary>
    /// <param name="value">The string.</param>
    /// <returns>The first 80 characters.</returns>
    protected static string Clip(string value)
    {
        string text = value.Trim();
        return text.Length <= 80 ? text : text[..80] + "...";
    }
}

/// <summary>
/// The privacy scan of the corpus (FR-TST-073, FR-TST-074, spec 36 section 6.6): finds what a maintainer must look at
/// before a file may enter a subset, and the producer strings that mean the file must be rejected. It reads with
/// <c>System.IO.Compression</c>, <c>System.Xml</c> and the minimal compound file reader of the scanner only, under the
/// limits of <see cref="ScanLimits"/>, and never writes. The values are masked in the findings.
/// </summary>
/// <remarks>
/// <para>Findings that need a review (warnings):</para>
/// <list type="bullet">
/// <item>PRV001 e-mail address in text, metadata, comments or a <c>mailto:</c> link; PRV002 phone number in text or a <c>tel:</c> link.</item>
/// <item>PRV003 author name (<c>dc:creator</c> of OPC, <c>meta:initial-creator</c> of ODF, the Author property of a binary file); PRV004 last-modified-by name (<c>cp:lastModifiedBy</c>, ODF <c>dc:creator</c> of the meta part, LastAuthor, the user name of the <c>Current User</c> stream).</item>
/// <item>PRV005 comment author or person list (<c>commentAuthors.xml</c>, <c>authors.xml</c>, <c>people.xml</c>, ODF annotations, the author of a binary comment); PRV006 company or manager.</item>
/// <item>PRV007 custom (user-defined) properties, which include sensitivity labels; PRV008 local file path in a link or text; PRV009 thumbnail image.</item>
/// <item>PRV010 content the scanner does not read: embedded objects, macros, custom XML data, digital signatures; PRV050 the file is encrypted; PRV090 part of the file could not be read; PRV099 findings omitted from the list.</item>
/// </list>
/// <para>Findings that reject the file (errors): PRV020 a producer string (application, generator) that names Aspose software; PRV021 text, metadata or a link that mentions Aspose, such as the evaluation watermark of its slides.</para>
/// </remarks>
internal static class PrivacyScanner
{
    private const string PartCore = "docProps/core.xml";
    private const string PartApp = "docProps/app.xml";
    private const string PartCustom = "docProps/custom.xml";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string OfficeNamespace = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string MetaNamespace = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    private const string DcNamespace = "http://purl.org/dc/elements/1.1/";
    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";
    private const int MaxSmallStream = 1024 * 1024;

    private static readonly byte[] s_cfbSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Scans a file on disk.</summary>
    /// <param name="path">The file.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
    /// <returns>The result.</returns>
    public static PrivacyScanResult ScanFile(string path, ScanLimits? limits = null)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        return Scan(stream, limits);
    }

    /// <summary>Scans a seekable stream from its start.</summary>
    /// <param name="stream">The stream; it is not closed.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
    /// <returns>The result.</returns>
    public static PrivacyScanResult Scan(Stream stream, ScanLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ScanLimits effective = limits ?? ScanLimits.Default;
        ScanResult tags = Scanner.Scan(stream, effective);
        PrivacyCollector collector = new();
        ScanContext context = new(effective);
        stream.Position = 0;
        byte[] head = new byte[1024];
        int headLength = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        if (headLength >= 4 && head[0] == 'P' && head[1] == 'K' && ((head[2] == 3 && head[3] == 4) || (head[2] == 5 && head[3] == 6)))
        {
            ScanZip(stream, context, collector);
        }
        else if (headLength >= s_cfbSignature.Length && head.AsSpan(0, s_cfbSignature.Length).SequenceEqual(s_cfbSignature))
        {
            ScanCfb(stream, context, collector);
        }
        else if (LooksLikeXml(head.AsSpan(0, headLength)))
        {
            context.Guard(() => RunXml(stream, context, new OdfVisitor(collector, "(flat XML)"), leaveOpen: true));
        }

        AddCategories(tags, collector);
        foreach (string tag in context.Tags.ToSortedList().Where(static t => t.StartsWith("scan:", StringComparison.Ordinal)))
        {
            collector.Add("PRV090", false, "(file)", FormattableString.Invariant($"the scanner could not read all of the file ({tag}); review the unread parts by hand"));
        }

        return new PrivacyScanResult(collector.Finish());
    }

    /// <summary>Tells whether a producer string (a <c>--producer</c> value or a manifest producer) names Aspose software.</summary>
    /// <param name="producer">The producer string.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsAsposeProducer(string? producer)
    {
        return PrivacyText.MentionsAspose(producer);
    }

    private static void AddCategories(ScanResult tags, PrivacyCollector collector)
    {
        if (tags.Tags.Contains("encrypted", StringComparer.Ordinal))
        {
            collector.Add("PRV050", false, "(file)", "the file is encrypted: its content cannot be scanned, so a maintainer reviews it with the password");
        }

        if (tags.Tags.Contains("macros", StringComparer.Ordinal))
        {
            collector.Add("PRV010", false, "(file)", "the file contains macros: code and comments can name their authors; the scanner does not read them");
        }

        if (tags.Tags.Contains("embedded", StringComparer.Ordinal))
        {
            collector.Add("PRV010", false, "(file)", "the file contains embedded objects: the scanner does not open them; review their content");
        }
    }

    private static bool LooksLikeXml(ReadOnlySpan<byte> head)
    {
        int i = head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF ? 3 : 0;
        while (i < head.Length && head[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            i++;
        }

        return i < head.Length && head[i] == (byte)'<';
    }

    private static void RunXml(Stream stream, ScanContext context, PrivacyXmlVisitor visitor, bool leaveOpen)
    {
        using LimitedReadStream limited = new(stream, context, context.Limits.MaxPartBytes, "part-bytes", leaveOpen);
        PrivacyXmlVisitor.Run(limited, context, visitor);
    }

    private static void RunEntry(ZipArchiveEntry entry, ScanContext context, PrivacyXmlVisitor visitor)
    {
        using Stream stream = context.OpenLimited(entry, context.Limits.MaxPartBytes);
        PrivacyXmlVisitor.Run(stream, context, visitor);
    }

    private static void ScanZip(Stream stream, ScanContext context, PrivacyCollector collector)
    {
        ZipArchive? archive = null;
        ZipPackage? opened = null;
        try
        {
            if (!context.Guard(() => archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
                || !context.Guard(() => opened = ZipPackage.Create(archive!, context)))
            {
                return;
            }

            ZipPackage package = opened!;
            bool odf = package.Has("mimetype") || (package.Has("META-INF/manifest.xml") && !package.Has("[Content_Types].xml"));
            foreach (ZipArchiveEntry entry in package.Entries)
            {
                ZipArchiveEntry current = entry;
                context.Guard(() => ScanEntry(current, odf, context, collector));
            }
        }
        finally
        {
            archive?.Dispose();
        }
    }

    private static void ScanEntry(ZipArchiveEntry entry, bool odf, ScanContext context, PrivacyCollector collector)
    {
        string name = entry.FullName;
        bool xml = name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
        if (odf)
        {
            if (name.StartsWith("Thumbnails/", StringComparison.OrdinalIgnoreCase))
            {
                AddThumbnail(collector, name);
            }
            else if (xml && !string.Equals(name, "META-INF/manifest.xml", StringComparison.Ordinal))
            {
                RunEntry(entry, context, new OdfVisitor(collector, name));
            }

            return;
        }

        if (name.StartsWith("docProps/thumbnail", StringComparison.OrdinalIgnoreCase))
        {
            AddThumbnail(collector, name);
        }
        else if (name.StartsWith("ppt/embeddings/", StringComparison.OrdinalIgnoreCase) || name.StartsWith("_xmlsignatures/", StringComparison.OrdinalIgnoreCase))
        {
            string kind = name.StartsWith("ppt/embeddings/", StringComparison.OrdinalIgnoreCase) ? "embedded object" : "digital signature (names the signer)";
            collector.Add("PRV010", false, name, kind + ": the scanner does not open it; review its content");
            if (xml)
            {
                RunEntry(entry, context, new GenericVisitor(collector, name));
            }
        }
        else if (name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
        {
            RunEntry(entry, context, new RelationshipsVisitor(collector, name));
        }
        else if (xml)
        {
            if (name.StartsWith("customXml/", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(name).StartsWith("itemProps", StringComparison.OrdinalIgnoreCase))
            {
                collector.Add("PRV010", false, name, "custom XML data (document management systems store user names and addresses here); review it");
            }

            RunEntry(entry, context, VisitorFor(name, collector));
        }
    }

    private static PrivacyXmlVisitor VisitorFor(string name, PrivacyCollector collector)
    {
        if (string.Equals(name, PartCore, StringComparison.OrdinalIgnoreCase))
        {
            return new CorePropertiesVisitor(collector, name);
        }

        if (string.Equals(name, PartApp, StringComparison.OrdinalIgnoreCase))
        {
            return new AppPropertiesVisitor(collector, name);
        }

        if (string.Equals(name, PartCustom, StringComparison.OrdinalIgnoreCase))
        {
            return new CustomPropertiesVisitor(collector, name);
        }

        string file = Path.GetFileName(name);
        if (name.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase)
            && (string.Equals(file, "commentAuthors.xml", StringComparison.OrdinalIgnoreCase)
                || string.Equals(file, "authors.xml", StringComparison.OrdinalIgnoreCase)
                || string.Equals(file, "people.xml", StringComparison.OrdinalIgnoreCase)))
        {
            return new AuthorsVisitor(collector, name);
        }

        return new GenericVisitor(collector, name);
    }

    private static void AddThumbnail(PrivacyCollector collector, string name)
    {
        collector.Add("PRV009", false, name, "thumbnail image: it shows the first slide and can show personal data that the text scan cannot see; look at it");
    }

    private static void ScanCfb(Stream stream, ScanContext context, PrivacyCollector collector)
    {
        CfbFile? opened = null;
        if (!context.Guard(() => opened = CfbFile.Open(stream, context.Limits)))
        {
            return;
        }

        CfbFile file = opened!;
        context.Guard(() => ScanPropertySet(file, collector, "\u0005SummaryInformation", summary: true));
        context.Guard(() => ScanPropertySet(file, collector, "\u0005DocumentSummaryInformation", summary: false));
        context.Guard(() => ScanCurrentUser(file, collector));
        context.Guard(() =>
        {
            CfbEntry? document = file.FindInRoot("PowerPoint Document");
            if (document is { Type: CfbEntryType.Stream })
            {
                byte[] data = file.ReadStream(document, context.Limits.MaxStreamBytes);
                new PptTextWalker(data, context, collector).Run();
            }
        });
    }

    private static void ScanCurrentUser(CfbFile file, PrivacyCollector collector)
    {
        CfbEntry? entry = file.FindInRoot("Current User");
        if (entry is not { Type: CfbEntryType.Stream })
        {
            return;
        }

        byte[] data = file.ReadStream(entry, MaxSmallStream);
        if (data.Length < 28)
        {
            return;
        }

        int length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(20));
        if (length > 0 && 28 + length <= data.Length)
        {
            string name = Encoding.Latin1.GetString(data, 28, length).Trim('\0', ' ');
            if (name.Length > 0)
            {
                collector.Add("PRV004", false, "Current User", "last-modified-by user name " + PrivacyText.MaskName(name));
            }
        }
    }

    private static void ScanPropertySet(CfbFile file, PrivacyCollector collector, string streamName, bool summary)
    {
        CfbEntry? entry = file.FindInRoot(streamName);
        if (entry is not { Type: CfbEntryType.Stream })
        {
            return;
        }

        string location = streamName[1..];
        byte[] data = file.ReadStream(entry, MaxSmallStream);
        IReadOnlyList<OleProperty> properties = OlePropertySets.Read(data);
        int userDefined = properties.Count(static p => p.Set == 1 && p.Id > 1);
        if (userDefined > 0)
        {
            collector.Add("PRV007", false, location, FormattableString.Invariant($"{userDefined} custom (user-defined) properties; they can hold names, addresses and labels"));
        }

        foreach (OleProperty property in properties.Where(static p => p.Set == 0))
        {
            string text = property.Text ?? string.Empty;
            if (summary)
            {
                ReportSummaryProperty(property, text, location, collector);
            }
            else
            {
                switch (property.Id)
                {
                    case 14 when text.Length > 0:
                        collector.Add("PRV006", false, location, "manager name " + PrivacyText.MaskName(text));
                        break;
                    case 15 when text.Length > 0:
                        collector.Add("PRV006", false, location, "company name " + PrivacyText.MaskName(text));
                        break;
                    default:
                        PrivacyText.ScanText(collector, location, text);
                        break;
                }
            }
        }
    }

    private static void ReportSummaryProperty(OleProperty property, string text, string location, PrivacyCollector collector)
    {
        switch (property.Id)
        {
            case 4 when text.Length > 0:
                collector.Add("PRV003", false, location, "author name " + PrivacyText.MaskName(text));
                break;
            case 8 when text.Length > 0:
                collector.Add("PRV004", false, location, "last-modified-by name " + PrivacyText.MaskName(text));
                break;
            case 17:
                AddThumbnail(collector, location);
                break;
            case 18:
                if (PrivacyText.MentionsAspose(text))
                {
                    collector.Add("PRV020", true, location, FormattableString.Invariant($"the Application property names Aspose software ('{text.Trim()}'); files produced by Aspose software never enter the corpus (ADR-0006, FR-TST-074)"));
                }

                break;
            default:
                PrivacyText.ScanText(collector, location, text);
                break;
        }
    }

    private sealed class GenericVisitor(PrivacyCollector collector, string location) : PrivacyXmlVisitor(collector, location);

    private sealed class RelationshipsVisitor(PrivacyCollector collector, string location) : PrivacyXmlVisitor(collector, location)
    {
        public override void Element(XmlReader reader, IReadOnlyList<XmlName> path)
        {
            if (reader.NamespaceURI != RelationshipsNamespace || reader.LocalName != "Relationship")
            {
                return;
            }

            string? target = reader.GetAttribute("Target");
            if (target is null || !string.Equals(reader.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            PrivacyText.ScanLink(Collector, Location + "#" + (reader.GetAttribute("Id") ?? "?"), target, relativeIsLocal: true);
        }

        public override void Text(string text, IReadOnlyList<XmlName> path)
        {
        }
    }

    private sealed class CorePropertiesVisitor(PrivacyCollector collector, string location) : PrivacyXmlVisitor(collector, location)
    {
        public override void Element(XmlReader reader, IReadOnlyList<XmlName> path)
        {
        }

        public override void Text(string text, IReadOnlyList<XmlName> path)
        {
            string value = text.Trim();
            string element = path.Count > 0 ? path[^1].Local : string.Empty;
            if (value.Length == 0)
            {
                return;
            }

            switch (element)
            {
                case "creator":
                    Collector.Add("PRV003", false, Location, "author name (dc:creator) " + PrivacyText.MaskName(value));
                    break;
                case "lastModifiedBy":
                    Collector.Add("PRV004", false, Location, "last-modified-by name (cp:lastModifiedBy) " + PrivacyText.MaskName(value));
                    break;
                default:
                    break;
            }

            PrivacyText.ScanText(Collector, Location, value);
        }
    }

    private sealed class AppPropertiesVisitor(PrivacyCollector collector, string location) : PrivacyXmlVisitor(collector, location)
    {
        public override void Element(XmlReader reader, IReadOnlyList<XmlName> path)
        {
        }

        public override void Text(string text, IReadOnlyList<XmlName> path)
        {
            string value = text.Trim();
            string element = path.Count > 0 ? path[^1].Local : string.Empty;
            switch (element)
            {
                case "Application":
                    CheckProducer(value, "the Application property");
                    break;
                case "Company" when value.Length > 0:
                    Collector.Add("PRV006", false, Location, "company name " + PrivacyText.MaskName(value));
                    break;
                case "Manager" when value.Length > 0:
                    Collector.Add("PRV006", false, Location, "manager name " + PrivacyText.MaskName(value));
                    break;
                case "HyperlinkBase" when value.Length > 0:
                    PrivacyText.ScanLink(Collector, Location, value, relativeIsLocal: true);
                    break;
                default:
                    PrivacyText.ScanText(Collector, Location, value);
                    break;
            }
        }
    }

    private sealed class CustomPropertiesVisitor(PrivacyCollector collector, string location) : PrivacyXmlVisitor(collector, location)
    {
        public override void Element(XmlReader reader, IReadOnlyList<XmlName> path)
        {
            if (reader.LocalName != "property")
            {
                return;
            }

            string name = Clip(reader.GetAttribute("name") ?? "(unnamed)");
            string label = name.StartsWith("MSIP_Label", StringComparison.Ordinal)
                ? " (sensitivity label metadata: it carries the tenant id)"
                : string.Empty;
            Collector.Add("PRV007", false, Location, FormattableString.Invariant($"custom property '{name}'{label}"));
        }
    }

    private sealed class AuthorsVisitor(PrivacyCollector collector, string location) : PrivacyXmlVisitor(collector, location)
    {
        public override void Element(XmlReader reader, IReadOnlyList<XmlName> path)
        {
            if (!reader.HasAttributes)
            {
                return;
            }

            while (reader.MoveToNextAttribute())
            {
                string value = reader.Value.Trim();
                if (value.Length == 0)
                {
                    continue;
                }

                switch (reader.LocalName)
                {
                    case "name" or "displayName":
                        Collector.Add("PRV005", false, Location, "comment author name " + PrivacyText.MaskName(value));
                        break;
                    case "userId":
                        Collector.Add("PRV005", false, Location, "comment author user id " + PrivacyText.MaskName(value));
                        PrivacyText.ScanText(Collector, Location, value);
                        break;
                    default:
                        break;
                }
            }

            reader.MoveToElement();
        }
    }

    private sealed class OdfVisitor(PrivacyCollector collector, string location) : PrivacyXmlVisitor(collector, location)
    {
        private readonly StringBuilder _capture = new();
        private bool _inMeta;
        private int _metaDepth;
        private string? _captureKind;
        private string? _captureName;
        private int _captureDepth;

        public override void Element(XmlReader reader, IReadOnlyList<XmlName> path)
        {
            XmlName current = path[^1];
            int depth = path.Count;
            bool empty = reader.IsEmptyElement;
            if (reader.HasAttributes)
            {
                while (reader.MoveToNextAttribute())
                {
                    if (reader.LocalName == "href" && reader.NamespaceURI == XlinkNamespace && reader.Value.Length > 0)
                    {
                        PrivacyText.ScanLink(Collector, Location, reader.Value, relativeIsLocal: false);
                    }
                }

                reader.MoveToElement();
            }

            if (current == new XmlName(OfficeNamespace, "meta") && !empty)
            {
                _inMeta = true;
                _metaDepth = depth;
                return;
            }

            string? kind = KindOf(current);
            if (kind is null)
            {
                return;
            }

            string? name = kind == "custom" ? reader.GetAttribute("name", MetaNamespace) : null;
            if (empty)
            {
                Finish(kind, name, string.Empty);
                return;
            }

            _captureKind = kind;
            _captureName = name;
            _captureDepth = depth;
            _capture.Clear();
        }

        public override void Text(string text, IReadOnlyList<XmlName> path)
        {
            if (_captureKind is null)
            {
                PrivacyText.ScanText(Collector, Location, text);
            }
            else if (_capture.Length < 4096)
            {
                _capture.Append(text);
            }
        }

        public override void EndElement(XmlReader reader, IReadOnlyList<XmlName> path)
        {
            int depth = path.Count;
            if (_captureKind is not null && depth == _captureDepth)
            {
                string kind = _captureKind;
                _captureKind = null;
                Finish(kind, _captureName, _capture.ToString().Trim());
            }

            if (_inMeta && depth == _metaDepth)
            {
                _inMeta = false;
            }
        }

        private string? KindOf(XmlName element)
        {
            if (_inMeta)
            {
                return (element.Namespace, element.Local) switch
                {
                    (MetaNamespace, "initial-creator" or "printed-by") => "author",
                    (DcNamespace, "creator") => "lastmodified",
                    (MetaNamespace, "generator") => "producer",
                    (MetaNamespace, "user-defined") => "custom",
                    _ => null,
                };
            }

            return element is { Namespace: DcNamespace, Local: "creator" } ? "commentauthor" : null;
        }

        private void Finish(string kind, string? name, string value)
        {
            switch (kind)
            {
                case "producer":
                    CheckProducer(value, "meta:generator");
                    return;
                case "custom":
                    Collector.Add("PRV007", false, Location, FormattableString.Invariant($"user-defined property '{Clip(name ?? "(unnamed)")}'"));
                    break;
                case "author" when value.Length > 0:
                    Collector.Add("PRV003", false, Location, "author name (meta:initial-creator) " + PrivacyText.MaskName(value));
                    break;
                case "lastmodified" when value.Length > 0:
                    Collector.Add("PRV004", false, Location, "last-modified-by name (dc:creator) " + PrivacyText.MaskName(value));
                    break;
                case "commentauthor" when value.Length > 0:
                    Collector.Add("PRV005", false, Location, "comment author name (dc:creator of an annotation) " + PrivacyText.MaskName(value));
                    break;
                default:
                    break;
            }

            if (value.Length > 0)
            {
                PrivacyText.ScanText(Collector, Location, value);
            }
        }
    }

    /// <summary>
    /// Walks the records of a PowerPoint document stream ([MS-PPT] 2.3.1) and scans their text: <c>TextCharsAtom</c>,
    /// <c>TextBytesAtom</c> and the <c>CString</c> records (hyperlinks, names, comments); the author of a
    /// <c>Comment10</c> container is PRV005.
    /// </summary>
    private sealed class PptTextWalker(byte[] data, ScanContext context, PrivacyCollector collector)
    {
        private const ushort RecordTextChars = 0x0FA0;
        private const ushort RecordTextBytes = 0x0FA8;
        private const ushort RecordCString = 0x0FBA;
        private const ushort RecordComment10 = 0x2EE0;
        private const int MaxContainerDepth = 12;
        private const string Location = "PowerPoint Document";

        private int _budget = context.Limits.MaxRecords;

        public void Run()
        {
            Walk(0, data.Length, 0, 0);
        }

        private void Walk(int start, int end, int depth, ushort parentType)
        {
            int position = start;
            while (position + 8 <= end)
            {
                if (--_budget < 0)
                {
                    throw new ScanLimitException("records");
                }

                ushort versionInstance = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position));
                ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position + 2));
                uint length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 4));
                int body = position + 8;
                if (length > (uint)(end - body))
                {
                    context.Tags.Add("scan:ppt-truncated");
                    return;
                }

                int next = body + (int)length;
                if ((versionInstance & 0xF) == 0xF)
                {
                    if (depth < MaxContainerDepth)
                    {
                        Walk(body, next, depth + 1, type);
                    }
                }
                else
                {
                    Visit(type, versionInstance >> 4, parentType, body, (int)length);
                }

                position = next;
            }
        }

        private void Visit(ushort type, int instance, ushort parentType, int body, int length)
        {
            switch (type)
            {
                case RecordTextChars or RecordCString:
                    string text = Encoding.Unicode.GetString(data, body, length & ~1).Trim('\0', ' ', '\r', '\n');
                    if (type == RecordCString && parentType == RecordComment10 && instance == 0 && text.Length > 0)
                    {
                        collector.Add("PRV005", false, Location, "comment author name " + PrivacyText.MaskName(text));
                    }
                    else
                    {
                        PrivacyText.ScanText(collector, Location, text);
                    }

                    break;
                case RecordTextBytes:
                    PrivacyText.ScanText(collector, Location, Encoding.Latin1.GetString(data, body, length).Trim('\0', ' ', '\r', '\n'));
                    break;
                default:
                    break;
            }
        }
    }
}

/// <summary>One property of an OLE property set stream ([MS-OLEPS]).</summary>
/// <param name="Set">0 for the first property set (the standard properties), 1 for the second (user-defined properties).</param>
/// <param name="Id">The property identifier.</param>
/// <param name="Type">The variant type.</param>
/// <param name="Text">The text of a string property; otherwise <see langword="null"/>.</param>
internal sealed record OleProperty(int Set, uint Id, ushort Type, string? Text);

/// <summary>A reader of the OLE property set streams <c>SummaryInformation</c> and <c>DocumentSummaryInformation</c> ([MS-OLEPS] 2.2 to 2.21). Every offset and count is checked against the stream.</summary>
internal static class OlePropertySets
{
    private const ushort TypeInt16 = 0x02;
    private const ushort TypeAnsiString = 0x1E;
    private const ushort TypeUnicodeString = 0x1F;
    private const int MaxProperties = 2000;
    private const int MaxStringBytes = 64 * 1024;

    /// <summary>Reads the properties of a property set stream.</summary>
    /// <param name="data">The stream content.</param>
    /// <returns>The properties of up to two property sets, in file order.</returns>
    /// <exception cref="CfbFormatException">The stream is not a valid property set stream.</exception>
    public static IReadOnlyList<OleProperty> Read(byte[] data)
    {
        if (data.Length < 48 || ReadUInt16(data, 0) != 0xFFFE)
        {
            throw new CfbFormatException("not a property set stream");
        }

        uint sets = ReadUInt32(data, 24);
        if (sets is 0 or > 2)
        {
            throw new CfbFormatException("unexpected number of property sets");
        }

        List<OleProperty> properties = [];
        for (int set = 0; set < sets; set++)
        {
            long offset = ReadUInt32(data, 28 + (set * 20) + 16);
            ReadSet(data, offset, set, properties);
        }

        return properties;
    }

    private static void ReadSet(byte[] data, long offset, int set, List<OleProperty> properties)
    {
        uint count = ReadUInt32(data, offset + 4);
        if (count > MaxProperties)
        {
            throw new CfbFormatException("too many properties");
        }

        List<(uint Id, long Offset)> entries = [];
        for (int i = 0; i < count; i++)
        {
            long entry = offset + 8 + (i * 8L);
            entries.Add((ReadUInt32(data, entry), offset + ReadUInt32(data, entry + 4)));
        }

        int codePage = 1252;
        foreach ((uint id, long valueOffset) in entries)
        {
            if (id == 1 && ReadUInt16(data, valueOffset) == TypeInt16)
            {
                codePage = ReadUInt16(data, valueOffset + 4);
            }
        }

        foreach ((uint id, long valueOffset) in entries)
        {
            ushort type = ReadUInt16(data, valueOffset);
            properties.Add(new OleProperty(set, id, type, ReadText(data, valueOffset, type, codePage)));
        }
    }

    private static string? ReadText(byte[] data, long valueOffset, ushort type, int codePage)
    {
        if (type is not (TypeAnsiString or TypeUnicodeString))
        {
            return null;
        }

        uint length = ReadUInt32(data, valueOffset + 4);
        long bytes = type == TypeUnicodeString ? length * 2L : length;
        long start = valueOffset + 8;
        if (bytes == 0 || bytes > MaxStringBytes || start + bytes > data.Length)
        {
            return null;
        }

        string text = type == TypeUnicodeString
            ? Encoding.Unicode.GetString(data, (int)start, (int)bytes)
            : (codePage == 65001 ? Encoding.UTF8 : Encoding.Latin1).GetString(data, (int)start, (int)bytes);
        return text.Trim('\0', ' ');
    }

    private static ushort ReadUInt16(byte[] data, long offset)
    {
        if (offset < 0 || offset + 2 > data.Length)
        {
            throw new CfbFormatException("a property set offset is outside the stream");
        }

        return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan((int)offset));
    }

    private static uint ReadUInt32(byte[] data, long offset)
    {
        if (offset < 0 || offset + 4 > data.Length)
        {
            throw new CfbFormatException("a property set offset is outside the stream");
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)offset));
    }
}
