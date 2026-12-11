// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// Classifies text input, XML and HTML, by the start of the document (spec 06 section 6.12, FR-PKG-407, FR-PKG-408): flat OPC (a
/// <c>pkg:package</c> root or the <c>mso-application</c> instruction), flat OpenDocument (an <c>office:document</c> root with an
/// <c>office:mimetype</c>), SVG (an <c>svg</c> root in the SVG namespace) and HTML (a <c>html</c> document type or root element).
/// </summary>
/// <remarks>
/// <para>
/// The classifier looks at the sniffed prefix only (at most 64 KiB, FR-PKG-401) and never throws for its content. It does not run an XML
/// parser, because the prefix of a large document ends anywhere: it decodes the prefix after the byte order mark and the declared
/// encoding (UTF-8, UTF-16 and UTF-32, and the single-byte code pages that the XML declaration names) and reads the prolog, which are the
/// declaration, comments, processing instructions and the document type declaration, and the start tag of the root element with its
/// attributes. PDF and RTF are told by their signatures before the detector asks this classifier.
/// </para>
/// <para>
/// Text that does not begin with markup (after white space) gets no opinion, so a binary file, or plain text, is never mistaken for XML,
/// and an XML document of another kind, such as a <c>mc:AlternateContent</c> fragment, stays unrecognized.
/// </para>
/// </remarks>
internal sealed class XmlClassifier : IContainerClassifier
{
    private const string FlatOpcNamespace = "http://schemas.microsoft.com/office/2006/xmlPackage";
    private const string OdfOfficeNamespace = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const string XhtmlNamespace = "http://www.w3.org/1999/xhtml";
    private const string OdfPresentationMimeType = "application/vnd.oasis.opendocument.presentation";
    private const string OdfPresentationTemplateMimeType = "application/vnd.oasis.opendocument.presentation-template";
    private const string ProgIdPresentation = "PowerPoint.Show";
    private const string ProgIdWord = "Word.Document";
    private const string ProgIdExcel = "Excel.Sheet";

    // The most prolog items (declaration, comments, instructions, document type) that are skipped before the root element; a longer
    // run is not a document of a kind that this classifier knows.
    private const int MaxPrologItems = 512;

    // The most attributes of the root element that are read, and the longest name that counts as a name.
    private const int MaxRootAttributes = 512;
    private const int MaxNameLength = 256;

    // The main-part content types of flat OPC documents that tell the document kind when the instruction is missing, in the order of
    // spec 06 section 6.12 (the six presentation types first). The presentation types are one format here, because flat OPC has one
    // presentation format; the content type is reported as the main part content type.
    private static readonly (string ContentType, DetectedFormat Format)[] s_mainContentTypes =
    [
        ("application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", DetectedFormat.FlatOpcPresentation),
        ("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", DetectedFormat.FlatOpcPresentation),
        ("application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml", DetectedFormat.FlatOpcPresentation),
        ("application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml", DetectedFormat.FlatOpcPresentation),
        ("application/vnd.openxmlformats-officedocument.presentationml.template.main+xml", DetectedFormat.FlatOpcPresentation),
        ("application/vnd.ms-powerpoint.template.macroEnabled.main+xml", DetectedFormat.FlatOpcPresentation),
        ("application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", DetectedFormat.Docx),
        ("application/vnd.ms-word.document.macroEnabled.main+xml", DetectedFormat.Docx),
        ("application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml", DetectedFormat.Docx),
        ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml", DetectedFormat.Xlsx),
        ("application/vnd.ms-excel.sheet.macroEnabled.main+xml", DetectedFormat.Xlsx),
        ("application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml", DetectedFormat.Xlsx),
    ];

    /// <inheritdoc />
    public ContainerKind Container => ContainerKind.Xml;

    /// <inheritdoc />
    public DetectionResult? Classify(DetectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!TryDecode(context, out string? text))
        {
            return null;
        }

        var prolog = Prolog.Read(text);
        if (prolog.NotMarkup)
        {
            context.AddEvidence("the text does not begin with markup");
            return null;
        }

        if (prolog.RootName is { } rootName)
        {
            SplitName(rootName, out string prefix, out string local);
            string? ns = prolog.ResolveNamespace(prefix);
            context.AddEvidence("the root element is <" + rootName + ">" + (ns is null ? string.Empty : " in the namespace " + ns));
            DetectionResult? byRoot = ClassifyRoot(context, text, prolog, prefix, local, ns);
            if (byRoot is not null)
            {
                return byRoot;
            }
        }

        return ClassifyWithoutRoot(context, text, prolog);
    }

    private static DetectionResult? ClassifyRoot(DetectionContext context, string text, Prolog prolog, string prefix, string local, string? ns)
    {
        if (local == "package" && (ns == FlatOpcNamespace || (ns is null && prefix == "pkg")))
        {
            return FlatOpc(context, text, prolog, hasRoot: true);
        }

        if (local == "document" && ns == OdfOfficeNamespace)
        {
            return FlatOpenDocument(context, text, prolog, prefix);
        }

        if (local == "svg" && ns == SvgNamespace)
        {
            context.AddEvidence("an svg root element in the SVG namespace");
            return context.Result(
                DetectedFormat.Image,
                ContainerKind.Image,
                MediaSignatures.GetImageConfidence(ImageFormat.Svg),
                mediaType: ImageSniffer.GetContentType(ImageFormat.Svg));
        }

        if (prefix.Length == 0 && local.Equals("html", StringComparison.OrdinalIgnoreCase))
        {
            return Html(context, prolog, "an html root element");
        }

        if (local == "html" && ns == XhtmlNamespace)
        {
            return Html(context, prolog, "an html root element in the XHTML namespace");
        }

        return null;
    }

    // The prefix ended before a root element that this classifier knows, or the root is another one. The instruction and the document
    // type are still evidence when they were read: the instruction of Office applications decides without the root (spec 06 section 6.12).
    private static DetectionResult? ClassifyWithoutRoot(DetectionContext context, string text, Prolog prolog)
    {
        if (prolog.ProgId is ProgIdPresentation or ProgIdWord or ProgIdExcel)
        {
            return FlatOpc(context, text, prolog, hasRoot: false);
        }

        if (prolog.DocTypeName is { } docType && docType.Equals("html", StringComparison.OrdinalIgnoreCase))
        {
            return Html(context, prolog, "the document type declaration names html");
        }

        context.AddEvidence("no root element or document type that names a known format");
        return null;
    }

    private static DetectionResult FlatOpc(DetectionContext context, string text, Prolog prolog, bool hasRoot)
    {
        string? progId = prolog.ProgId;
        string? mainType = FindMainContentType(text, prolog.RootEnd, out DetectedFormat byContentType);
        DetectedFormat format;
        DetectionConfidence confidence;
        if (progId is not null)
        {
            context.AddEvidence("the mso-application instruction has progid " + progId);
            format = progId switch
            {
                ProgIdPresentation => DetectedFormat.FlatOpcPresentation,
                ProgIdWord => DetectedFormat.Docx,
                ProgIdExcel => DetectedFormat.Xlsx,
                _ => DetectedFormat.OtherOoxml,
            };
            confidence = hasRoot ? DetectionConfidence.Certain : DetectionConfidence.High;
        }
        else if (mainType is not null)
        {
            context.AddEvidence("a part with the main content type " + mainType);
            format = byContentType;
            confidence = DetectionConfidence.Certain;
        }
        else
        {
            context.AddEvidence("a pkg:package root without an mso-application instruction or a recognized main part in the first bytes");
            format = DetectedFormat.FlatOpcPresentation;
            confidence = DetectionConfidence.High;
        }

        if (mainType is not null && byContentType != format)
        {
            // The instruction and the main part disagree; the format follows the instruction and the part is not its main part.
            mainType = null;
        }

        return context.Result(format, ContainerKind.Xml, confidence, mainPartContentType: mainType);
    }

    private static DetectionResult FlatOpenDocument(DetectionContext context, string text, Prolog prolog, string prefix)
    {
        string? mimeType = prolog.GetAttribute(OdfOfficeNamespace, "mimetype");
        if (mimeType is not null)
        {
            context.AddEvidence("office:mimetype is " + mimeType);
            bool presentation = mimeType.Equals(OdfPresentationMimeType, StringComparison.OrdinalIgnoreCase)
                || mimeType.Equals(OdfPresentationTemplateMimeType, StringComparison.OrdinalIgnoreCase);
            return context.Result(presentation ? DetectedFormat.Fodp : DetectedFormat.OtherOdf, ContainerKind.Xml, DetectionConfidence.Certain);
        }

        string presentationElement = (prefix.Length == 0 ? string.Empty : prefix + ":") + "presentation";
        if (ContainsElement(text, prolog.RootEnd, presentationElement))
        {
            context.AddEvidence("no office:mimetype, but the body holds an <" + presentationElement + "> element");
            return context.Result(DetectedFormat.Fodp, ContainerKind.Xml, DetectionConfidence.High);
        }

        context.AddEvidence("an office:document root without an office:mimetype that names a presentation");
        return context.Result(DetectedFormat.OtherOdf, ContainerKind.Xml, DetectionConfidence.Low);
    }

    private static DetectionResult Html(DetectionContext context, Prolog prolog, string fact)
    {
        context.AddEvidence(fact);
        bool both = prolog.DocTypeName is { } name && name.Equals("html", StringComparison.OrdinalIgnoreCase) && prolog.RootName is not null;
        if (both)
        {
            context.AddEvidence("and a document type declaration that names html");
        }

        return context.Result(DetectedFormat.Html, ContainerKind.Xml, both ? DetectionConfidence.Certain : DetectionConfidence.High);
    }

    // The earliest main-part content type of a known kind in the text after the root start tag (a flat OPC document lists the content type
    // of every part as a pkg:contentType attribute).
    private static string? FindMainContentType(string text, int from, out DetectedFormat format)
    {
        format = DetectedFormat.FlatOpcPresentation;
        int bestIndex = int.MaxValue;
        string? best = null;
        ReadOnlySpan<char> rest = text.AsSpan(Math.Min(Math.Max(from, 0), text.Length));
        foreach ((string contentType, DetectedFormat candidate) in s_mainContentTypes)
        {
            int index = rest.IndexOf(contentType, StringComparison.Ordinal);
            if (index >= 0 && index < bestIndex)
            {
                bestIndex = index;
                best = contentType;
                format = candidate;
            }
        }

        return best;
    }

    // Whether the text has the start tag of an element, from an index on.
    private static bool ContainsElement(string text, int from, string qualifiedName)
    {
        ReadOnlySpan<char> rest = text.AsSpan(Math.Min(Math.Max(from, 0), text.Length));
        string tag = "<" + qualifiedName;
        int offset = 0;
        while (offset < rest.Length)
        {
            int index = rest.Slice(offset).IndexOf(tag, StringComparison.Ordinal);
            if (index < 0)
            {
                return false;
            }

            int after = offset + index + tag.Length;
            if (after >= rest.Length || rest[after] is '>' or '/' or ' ' or '\t' or '\r' or '\n')
            {
                return true;
            }

            offset = after;
        }

        return false;
    }

    private static void SplitName(string name, out string prefix, out string local)
    {
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            prefix = string.Empty;
            local = name;
        }
        else
        {
            prefix = name.Substring(0, colon);
            local = name.Substring(colon + 1);
        }
    }

    // Decodes the prefix after its byte order mark and the encoding it declares. False when the bytes are not text that can hold markup
    // (a binary file, or an encoding that the classifier does not decode).
    private static bool TryDecode(DetectionContext context, [NotNullWhen(true)] out string? text)
    {
        text = null;
        ReadOnlySpan<byte> prefix = context.Prefix;
        XmlEncodingPolicy.XmlPrefix info = XmlEncodingPolicy.Inspect(prefix);
        Encoding encoding;
        int skip = info.BomLength;
        switch (info.Family)
        {
            case XmlByteFamily.Utf8Bom:
                context.AddEvidence("UTF-8 text with a byte order mark");
                encoding = Encoding.UTF8;
                break;
            case XmlByteFamily.Utf16LittleEndian:
                context.AddEvidence(info.BomLength > 0 ? "UTF-16 little-endian text with a byte order mark" : "UTF-16 little-endian text");
                encoding = Encoding.Unicode;
                break;
            case XmlByteFamily.Utf16BigEndian:
                context.AddEvidence(info.BomLength > 0 ? "UTF-16 big-endian text with a byte order mark" : "UTF-16 big-endian text");
                encoding = Encoding.BigEndianUnicode;
                break;
            case XmlByteFamily.Other:
                if (!TryGetUtf32(prefix, out encoding, out skip))
                {
                    context.AddEvidence("text in an encoding that the XML classifier does not decode");
                    return false;
                }

                context.AddEvidence("UTF-32 text");
                break;
            default:
                if (!StartsWithMarkup(prefix))
                {
                    context.AddEvidence("the text does not begin with markup");
                    return false;
                }

                encoding = Encoding.UTF8;
                if (info.DeclaredEncoding is { } declared && XmlEncodingPolicy.Resolve(declared) is { } resolved && IsAsciiCompatible(resolved))
                {
                    context.AddEvidence("text in the encoding " + declared + " that the XML declaration names");
                    encoding = resolved;
                }

                break;
        }

        try
        {
            text = encoding.GetString(prefix.Slice(Math.Min(skip, prefix.Length)));
        }
        catch (Exception exception) when (exception is ArgumentException or DecoderFallbackException)
        {
            context.AddEvidence("the text could not be decoded (" + exception.GetType().Name + ")");
            return false;
        }

        return true;
    }

    // UTF-32 with or without a byte order mark; the byte order is told by the bytes of "<" or of the mark.
    private static bool TryGetUtf32(ReadOnlySpan<byte> prefix, out Encoding encoding, out int skip)
    {
        encoding = Encoding.UTF8;
        skip = 0;
        if (prefix.Length < 4)
        {
            return false;
        }

        if (prefix.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE, 0x00, 0x00]))
        {
            encoding = new UTF32Encoding(bigEndian: false, byteOrderMark: true);
            skip = 4;
            return true;
        }

        if (prefix.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0xFE, 0xFF]))
        {
            encoding = new UTF32Encoding(bigEndian: true, byteOrderMark: true);
            skip = 4;
            return true;
        }

        if (prefix.StartsWith((ReadOnlySpan<byte>)[0x3C, 0x00, 0x00, 0x00]))
        {
            encoding = new UTF32Encoding(bigEndian: false, byteOrderMark: false);
            return true;
        }

        if (prefix.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0x00, 0x3C]))
        {
            encoding = new UTF32Encoding(bigEndian: true, byteOrderMark: false);
            return true;
        }

        return false;
    }

    private static bool IsAsciiCompatible(Encoding encoding)
    {
        // UTF-16 and UTF-32 were told apart by their bytes; the families that remain read "<" as the byte 0x3C.
        return encoding.CodePage is not (1200 or 1201 or 12000 or 12001);
    }

    // The first byte after white space is "<": cheap rejection of binary data before the prefix is decoded.
    private static bool StartsWithMarkup(ReadOnlySpan<byte> prefix)
    {
        foreach (byte value in prefix)
        {
            if (value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                continue;
            }

            return value == (byte)'<';
        }

        return false;
    }

    /// <summary>What the start of the document says: the instruction, the document type and the root start tag.</summary>
    private sealed class Prolog
    {
        private readonly List<KeyValuePair<string, string>> _attributes = [];

        /// <summary>Gets a value indicating whether the text does not begin with markup.</summary>
        public bool NotMarkup { get; private set; }

        /// <summary>Gets the <c>progid</c> of the <c>mso-application</c> instruction, or <see langword="null"/>.</summary>
        public string? ProgId { get; private set; }

        /// <summary>Gets the name that the document type declaration gives, or <see langword="null"/>.</summary>
        public string? DocTypeName { get; private set; }

        /// <summary>Gets the qualified name of the root element, or <see langword="null"/> when the prefix ends before it.</summary>
        public string? RootName { get; private set; }

        /// <summary>Gets the index after the root start tag (or after what was read of it).</summary>
        public int RootEnd { get; private set; }

        public static Prolog Read(string text)
        {
            var prolog = new Prolog();
            int index = 0;
            for (int item = 0; item < MaxPrologItems; item++)
            {
                index = SkipWhiteSpace(text, index);
                if (index >= text.Length)
                {
                    break;
                }

                if (text[index] != '<')
                {
                    prolog.NotMarkup = item == 0;
                    break;
                }

                ReadOnlySpan<char> rest = text.AsSpan(index);
                if (rest.StartsWith("<?", StringComparison.Ordinal))
                {
                    int end = rest.IndexOf("?>", StringComparison.Ordinal);
                    if (end < 0)
                    {
                        break;
                    }

                    prolog.ReadInstruction(rest.Slice(2, end - 2));
                    index += end + 2;
                    continue;
                }

                if (rest.StartsWith("<!--", StringComparison.Ordinal))
                {
                    int end = rest.Slice(4).IndexOf("-->", StringComparison.Ordinal);
                    if (end < 0)
                    {
                        break;
                    }

                    index += 4 + end + 3;
                    continue;
                }

                if (rest.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase))
                {
                    prolog.DocTypeName = ReadDocTypeName(rest.Slice("<!DOCTYPE".Length));
                    int end = FindDocTypeEnd(rest);
                    if (end < 0)
                    {
                        break;
                    }

                    index += end + 1;
                    continue;
                }

                if (rest.Length > 1 && (rest[1] == '!' || rest[1] == '/'))
                {
                    break;
                }

                prolog.ReadStartTag(text, index);
                break;
            }

            return prolog;
        }

        /// <summary>Resolves a prefix with the namespace declarations of the root element.</summary>
        /// <param name="prefix">The prefix, empty for the default namespace.</param>
        /// <returns>The namespace, or <see langword="null"/> when it is not declared (in what was read).</returns>
        public string? ResolveNamespace(string prefix)
        {
            string declaration = prefix.Length == 0 ? "xmlns" : "xmlns:" + prefix;
            foreach (KeyValuePair<string, string> attribute in _attributes)
            {
                if (attribute.Key == declaration)
                {
                    return attribute.Value;
                }
            }

            return null;
        }

        /// <summary>Gets the value of an attribute of the root element by its namespace and local name.</summary>
        /// <param name="ns">The namespace of the attribute.</param>
        /// <param name="local">The local name.</param>
        /// <returns>The value, or <see langword="null"/> when there is no such attribute in what was read.</returns>
        public string? GetAttribute(string ns, string local)
        {
            foreach (KeyValuePair<string, string> attribute in _attributes)
            {
                int colon = attribute.Key.IndexOf(':', StringComparison.Ordinal);
                if (colon <= 0 || attribute.Key.AsSpan(0, colon).SequenceEqual("xmlns"))
                {
                    continue;
                }

                if (attribute.Key.AsSpan(colon + 1).SequenceEqual(local) && ResolveNamespace(attribute.Key.Substring(0, colon)) == ns)
                {
                    return attribute.Value;
                }
            }

            return null;
        }

        private static int SkipWhiteSpace(string text, int index)
        {
            while (index < text.Length && text[index] is ' ' or '\t' or '\r' or '\n' or '﻿')
            {
                index++;
            }

            return index;
        }

        private static bool IsNameEnd(char c)
        {
            return c is ' ' or '\t' or '\r' or '\n' or '/' or '>' or '=' or '<' or '"' or '\'';
        }

        private static string ReadDocTypeName(ReadOnlySpan<char> afterKeyword)
        {
            int start = 0;
            while (start < afterKeyword.Length && afterKeyword[start] is ' ' or '\t' or '\r' or '\n')
            {
                start++;
            }

            int end = start;
            while (end < afterKeyword.Length && end - start < MaxNameLength && afterKeyword[end] is not (' ' or '\t' or '\r' or '\n' or '>' or '['))
            {
                end++;
            }

            return afterKeyword.Slice(start, end - start).ToString();
        }

        // The index of the ">" that ends the declaration, past quoted literals and the internal subset; -1 when the prefix ends first.
        private static int FindDocTypeEnd(ReadOnlySpan<char> declaration)
        {
            int depth = 0;
            char quote = '\0';
            for (int i = "<!DOCTYPE".Length; i < declaration.Length; i++)
            {
                char c = declaration[i];
                if (quote != '\0')
                {
                    if (c == quote)
                    {
                        quote = '\0';
                    }
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                else if (c == '[')
                {
                    depth++;
                }
                else if (c == ']')
                {
                    depth = Math.Max(depth - 1, 0);
                }
                else if (c == '>' && depth == 0)
                {
                    return i;
                }
            }

            return -1;
        }

        private void ReadInstruction(ReadOnlySpan<char> content)
        {
            int targetEnd = 0;
            while (targetEnd < content.Length && content[targetEnd] is not (' ' or '\t' or '\r' or '\n'))
            {
                targetEnd++;
            }

            if (content.Slice(0, targetEnd).SequenceEqual("mso-application") && TryReadPseudoAttribute(content.Slice(targetEnd), "progid", out string? progId))
            {
                ProgId = progId;
            }
        }

        private static bool TryReadPseudoAttribute(ReadOnlySpan<char> body, string name, [NotNullWhen(true)] out string? value)
        {
            value = null;
            int index = body.IndexOf(name, StringComparison.Ordinal);
            if (index < 0)
            {
                return false;
            }

            index += name.Length;
            while (index < body.Length && body[index] is ' ' or '\t' or '\r' or '\n')
            {
                index++;
            }

            if (index >= body.Length || body[index] != '=')
            {
                return false;
            }

            index++;
            while (index < body.Length && body[index] is ' ' or '\t' or '\r' or '\n')
            {
                index++;
            }

            if (index >= body.Length || body[index] is not ('"' or '\''))
            {
                return false;
            }

            char quote = body[index];
            int end = body.Slice(index + 1).IndexOf(quote);
            if (end < 0)
            {
                return false;
            }

            value = body.Slice(index + 1, end).ToString();
            return true;
        }

        // Reads the name and the attributes of the root start tag from the "<" at the index; what the prefix cuts off is left out.
        private void ReadStartTag(string text, int start)
        {
            int index = start + 1;
            int nameStart = index;
            while (index < text.Length && index - nameStart < MaxNameLength && !IsNameEnd(text[index]))
            {
                index++;
            }

            if (index == nameStart)
            {
                return;
            }

            RootName = text.Substring(nameStart, index - nameStart);
            RootEnd = index;
            while (_attributes.Count < MaxRootAttributes)
            {
                index = SkipWhiteSpace(text, index);
                if (index >= text.Length || text[index] == '>' || text[index] == '/' || text[index] == '<')
                {
                    break;
                }

                int attributeStart = index;
                while (index < text.Length && index - attributeStart < MaxNameLength && !IsNameEnd(text[index]))
                {
                    index++;
                }

                if (index == attributeStart)
                {
                    break;
                }

                string attributeName = text.Substring(attributeStart, index - attributeStart);
                index = SkipWhiteSpace(text, index);
                if (index >= text.Length || text[index] != '=')
                {
                    // HTML allows an attribute without a value.
                    _attributes.Add(new KeyValuePair<string, string>(attributeName, string.Empty));
                    continue;
                }

                index = SkipWhiteSpace(text, index + 1);
                if (index >= text.Length)
                {
                    break;
                }

                string value;
                if (text[index] is '"' or '\'')
                {
                    int close = text.IndexOf(text[index], index + 1);
                    if (close < 0)
                    {
                        break;
                    }

                    value = text.Substring(index + 1, close - index - 1);
                    index = close + 1;
                }
                else
                {
                    int valueStart = index;
                    while (index < text.Length && text[index] is not (' ' or '\t' or '\r' or '\n' or '>'))
                    {
                        index++;
                    }

                    value = text.Substring(valueStart, index - valueStart);
                }

                _attributes.Add(new KeyValuePair<string, string>(attributeName, value));
                RootEnd = index;
            }

            RootEnd = index;
        }
    }
}
