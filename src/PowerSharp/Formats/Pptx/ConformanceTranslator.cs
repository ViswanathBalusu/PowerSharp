// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Rewrites the XML of a part in another conformance class (spec 21 section 6.9, FR-PPTX-075, FR-PPTX-183 to FR-PPTX-185): namespaces, the values whose syntax differs, the attribute
/// <c>p:presentation@conformance</c>, for Strict the constructs that only Transitional has, and for the first edition those that Office does not read (<see cref="FirstEditionConstraints"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>One pass over the finished part.</b> The mappers write Transitional, whatever class is saved, and preserved payloads hold the names they were read with. Translating the whole part
/// afterwards treats both alike, and it serves the parts that no mapper writes, such as charts, when the class of a document changes.
/// </para>
/// <para>
/// <b>Idempotent.</b> A name or value that is in the form of the target already stays as it is, so a part may mix both.
/// </para>
/// <para>
/// <b>Which parts.</b> <see cref="IsTranslated"/>: XML of the Office vocabularies. Custom XML items, inks, SVG images and the parts of the package layer have the same form in every class, and an
/// item can hold anything, so they are never touched.
/// </para>
/// </remarks>
internal sealed class ConformanceTranslator
{
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";
    private const string OfficeContentTypePrefix = "application/vnd.";
    private const string PackageContentTypePrefix = "application/vnd.openxmlformats-package.";
    private const string ConformanceAttribute = "conformance";

    private readonly OperationScope _scope;
    private readonly OoxmlConformance _target;
    private readonly Action<string, string> _reportDropped;

    /// <summary>Initializes a translator.</summary>
    /// <param name="scope">The scope of the save.</param>
    /// <param name="target">The class that is written, not <see cref="OoxmlConformance.AsLoaded"/>.</param>
    /// <param name="reportDropped">Called with the part name and the construct for everything that Strict cannot hold, and for an object that lacks what Strict requires; it may throw to refuse the save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not a class that can be written.</exception>
    public ConformanceTranslator(OperationScope scope, OoxmlConformance target, Action<string, string> reportDropped)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(reportDropped);
        if (target is not (OoxmlConformance.Transitional or OoxmlConformance.Strict or OoxmlConformance.Ecma376First))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "The conformance class of a write is Transitional, Strict or Ecma376First.");
        }

        _scope = scope;
        _target = target;
        _reportDropped = reportDropped;
    }

    private enum FrameKind
    {
        // The element was written.
        Written,

        // An mc:AlternateContent that is written with its first choice that stays.
        Pending,

        // The mc:Fallback of a block without choices: its children are written in its place.
        Unwrapped,
    }

    private bool IsStrict => _target == OoxmlConformance.Strict;

    /// <summary>Tells whether the form of a part depends on the conformance class.</summary>
    /// <param name="contentType">The content type of the part.</param>
    /// <returns><see langword="true"/> for the XML parts of the Office vocabularies.</returns>
    public static bool IsTranslated(string contentType)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        return contentType.StartsWith(OfficeContentTypePrefix, StringComparison.OrdinalIgnoreCase)
            && !contentType.StartsWith(PackageContentTypePrefix, StringComparison.OrdinalIgnoreCase)
            && DirtyPartPlanner.IsXmlContentType(contentType);
    }

    /// <summary>Rewrites a part.</summary>
    /// <param name="input">The XML of the part.</param>
    /// <param name="output">The stream that receives the part. It is not closed.</param>
    /// <param name="partName">The part name, for diagnostics.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Translate(Stream input, Stream output, string partName)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(partName);
        using XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, _scope, partName);
        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        var frames = new Stack<Frame>();

        // The open elements of first-edition output, one for each frame.
        var ancestors = new List<FirstEditionElement>();
        bool more = reader.Read();
        while (more)
        {
            bool skipped = false;
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    skipped = !StartElement(reader, writer, frames, ancestors, partName);
                    break;

                case XmlNodeType.EndElement:
                    Frame ended = frames.Pop();
                    if (ancestors.Count > 0)
                    {
                        ancestors.RemoveAt(ancestors.Count - 1);
                    }

                    ReportMissingPicture(ended.LacksPicture, partName);
                    if (ended.Kind == FrameKind.Written)
                    {
                        writer.WriteEndElement();
                    }

                    break;

                case XmlNodeType.Whitespace when frames.Count == 0:
                    // The writer has its own line break behind the XML declaration.
                    break;

                default:
                    // Between the branches of a block that is not written yet there is only white space.
                    if (frames.Count == 0 || frames.Peek().Kind != FrameKind.Pending)
                    {
                        WriteContent(reader, writer);
                    }

                    break;
            }

            // Skip has moved to the node behind the element.
            more = skipped ? !reader.EOF : reader.Read();
        }

        writer.Flush();
    }

    // Returns whether the element was entered; false when it was skipped with its content.
    private bool StartElement(XmlReader reader, XmlWriter writer, Stack<Frame> frames, List<FirstEditionElement> ancestors, string partName)
    {
        string namespaceUri = OoxmlNamespaces.ToTransitional(reader.NamespaceURI);
        string localName = reader.LocalName;
        if (IsStrict && FindDropped(reader, namespaceUri, localName) is { } dropped)
        {
            _reportDropped(partName, dropped);
            reader.Skip();
            return false;
        }

        if (_target == OoxmlConformance.Ecma376First && FirstEditionConstraints.IsOmitted(namespaceUri, localName, reader.GetAttribute("val"), ancestors))
        {
            reader.Skip();
            return false;
        }

        bool isEmpty = reader.IsEmptyElement;
        bool isMce = string.Equals(namespaceUri, PptxNames.MarkupCompatibility, StringComparison.Ordinal);
        if (IsStrict && isMce && string.Equals(localName, PptxNames.AlternateContent, StringComparison.Ordinal))
        {
            if (!isEmpty)
            {
                frames.Push(new Frame(FrameKind.Pending, ReadStart(reader, namespaceUri, ancestors, partName)));
            }

            return true;
        }

        if (frames.TryPeek(out Frame? parent) && parent.Kind == FrameKind.Pending)
        {
            if (isMce && string.Equals(localName, "Fallback", StringComparison.Ordinal))
            {
                if (!isEmpty)
                {
                    frames.Push(new Frame(FrameKind.Unwrapped, null));
                }

                return true;
            }

            Write(writer, parent.Start!);
            parent.Kind = FrameKind.Written;
        }

        bool isPresentationMl = IsStrict && string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal);
        bool isObject = isPresentationMl && string.Equals(localName, "oleObj", StringComparison.Ordinal);
        if (isPresentationMl && string.Equals(localName, "pic", StringComparison.Ordinal))
        {
            // The fallback that takes the place of its block is not an element of the output.
            foreach (Frame frame in frames)
            {
                if (frame.Kind != FrameKind.Unwrapped)
                {
                    frame.LacksPicture = false;
                    break;
                }
            }
        }

        Write(writer, ReadStart(reader, namespaceUri, ancestors, partName));
        if (isEmpty)
        {
            ReportMissingPicture(isObject, partName);
            writer.WriteEndElement();
        }
        else
        {
            frames.Push(new Frame(FrameKind.Written, null) { LacksPicture = isObject });
            if (_target == OoxmlConformance.Ecma376First)
            {
                ancestors.Add(new FirstEditionElement(namespaceUri, localName, reader.GetAttribute("evt") is { } raised && raised != "none"));
            }
        }

        return true;
    }

    // Strict requires the picture of an object. Nothing can be dropped or made up for it, so the object is written and reported.
    private void ReportMissingPicture(bool isMissing, string partName)
    {
        if (isMissing)
        {
            _reportDropped(partName, "p:oleObj without p:pic");
        }
    }

    // The construct that goes with everything in it, or null.
    private static string? FindDropped(XmlReader reader, string namespaceUri, string localName)
    {
        if (StrictConstraints.FindElement(namespaceUri, localName) is not null)
        {
            return reader.Name;
        }

        if (string.Equals(localName, "Choice", StringComparison.Ordinal)
            && string.Equals(namespaceUri, PptxNames.MarkupCompatibility, StringComparison.Ordinal)
            && reader.GetAttribute("Requires") is { } requires)
        {
            foreach (string prefix in requires.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (reader.LookupNamespace(prefix) is { } required && StrictConstraints.FindNamespace(required) is not null)
                {
                    return "mc:Choice Requires=" + prefix;
                }
            }
        }

        return StrictConstraints.IsModifyVerifier(namespaceUri, localName) && reader.GetAttribute("hashValue") is null ? reader.Name : null;
    }

    // The start tag in the form of the target. The reader ends on the element.
    private StartTag ReadStart(XmlReader reader, string namespaceUri, List<FirstEditionElement> ancestors, string partName)
    {
        string localName = reader.LocalName;
        bool isFirstEdition = _target == OoxmlConformance.Ecma376First;
        var tag = new StartTag(reader.Prefix, isFirstEdition ? FirstEditionConstraints.NameOf(namespaceUri, localName, ancestors) : localName, Map(namespaceUri), []);
        bool isRoot = reader.Depth == 0 && string.Equals(localName, "presentation", StringComparison.Ordinal) && string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal);
        while (reader.MoveToNextAttribute())
        {
            string value = reader.Value;
            string attributeUri = reader.NamespaceURI;
            if (string.Equals(attributeUri, XmlnsUri, StringComparison.Ordinal))
            {
                value = Map(value);
            }
            else if (attributeUri.Length != 0)
            {
                // Office Math puts its attributes into its own namespace (m:val).
                attributeUri = OoxmlNamespaces.ToTransitional(attributeUri);
                if (string.Equals(attributeUri, namespaceUri, StringComparison.Ordinal))
                {
                    value = ConformanceValues.Translate(namespaceUri, localName, reader.LocalName, value, _target);
                }

                attributeUri = Map(attributeUri);
            }
            else if (IsStrict && StrictConstraints.IsTransitionalAttribute(namespaceUri, localName, reader.LocalName))
            {
                _reportDropped(partName, tag.Prefix + ":" + localName + "/@" + reader.LocalName);
                continue;
            }
            else if (isRoot && string.Equals(reader.LocalName, ConformanceAttribute, StringComparison.Ordinal))
            {
                continue;
            }
            else
            {
                value = ConformanceValues.Translate(namespaceUri, localName, reader.LocalName, value, _target);
            }

            tag.Attributes.Add((reader.Prefix, reader.LocalName, attributeUri, value));
        }

        _ = reader.MoveToElement();
        if (isFirstEdition)
        {
            FirstEditionConstraints.Apply(namespaceUri, localName, tag.Attributes, ancestors);
        }

        if (isRoot && IsStrict)
        {
            tag.Attributes.Add((string.Empty, ConformanceAttribute, string.Empty, "strict"));
        }

        return tag;
    }

    private static void Write(XmlWriter writer, StartTag tag)
    {
        writer.WriteStartElement(tag.Prefix, tag.LocalName, tag.NamespaceUri);
        foreach ((string prefix, string localName, string namespaceUri, string value) in tag.Attributes)
        {
            writer.WriteAttributeString(prefix, localName, namespaceUri, value);
        }
    }

    private static void WriteContent(XmlReader reader, XmlWriter writer)
    {
        switch (reader.NodeType)
        {
            case XmlNodeType.Text:
                writer.WriteString(reader.Value);
                break;
            case XmlNodeType.CDATA:
                writer.WriteCData(reader.Value);
                break;
            case XmlNodeType.Whitespace:
            case XmlNodeType.SignificantWhitespace:
                writer.WriteWhitespace(reader.Value);
                break;
            case XmlNodeType.Comment:
                writer.WriteComment(reader.Value);
                break;
            case XmlNodeType.ProcessingInstruction:
                writer.WriteProcessingInstruction(reader.Name, reader.Value);
                break;
            default:
                // The writer states the XML declaration itself, and the reader lets no document type through.
                break;
        }
    }

    private string Map(string namespaceUri)
    {
        return IsStrict ? OoxmlNamespaces.ToStrict(namespaceUri) : OoxmlNamespaces.ToTransitional(namespaceUri);
    }

    private sealed class Frame(FrameKind kind, StartTag? start)
    {
        public FrameKind Kind { get; set; } = kind;

        public StartTag? Start { get; } = start;

        // A p:oleObj of Strict output in which no p:pic was written so far.
        public bool LacksPicture { get; set; }
    }

    private sealed record StartTag(string Prefix, string LocalName, string NamespaceUri, List<(string Prefix, string LocalName, string NamespaceUri, string Value)> Attributes);
}
