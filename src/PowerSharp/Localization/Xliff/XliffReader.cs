// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Enhancements;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Localization;

/// <summary>
/// Reads an XLIFF 2.x document into the in-memory model of <see cref="XliffDocument"/> (spec 40 FR-ENH-141, FR-ENH-404, FR-ENH-407): the
/// files, groups and units with their <c>originalData</c>, <c>source</c> and <c>target</c> and the inline codes the standard allows
/// (<c>ph</c>, <c>pc</c>, <c>sc</c>, <c>ec</c>, <c>mrk</c>, <c>sm</c>, <c>em</c> and <c>cp</c>). It changes no presentation; applying the
/// units is the work of the import.
/// </summary>
/// <remarks>
/// <para>
/// <b>Safety.</b> The document is read with <see cref="SafeXml.CreateReader(Stream, SafeXmlReaderOptions, OperationScope)"/>: DTDs are
/// prohibited, nothing is resolved or fetched, and the size, depth and attribute limits of the operation apply. A document type
/// declaration, an entity that it would declare and a reference to an undeclared entity are errors of the XML reader, and so is anything
/// else that is not well-formed; all of them end as a <see cref="CorruptDocumentException"/> with <c>PSA4008</c>
/// (<c>MalformedXliff</c>). So do characters that XML 1.0 forbids (XLIFF writes them as <c>cp</c>) and every violation of the structure
/// below. The number of units and the nesting of paired codes are bounded by <see cref="XliffLimits"/>; going beyond either is a
/// <see cref="ResourceLimitExceededException"/> (PS0511) raised before the excess is read.
/// </para>
/// <para>
/// <b>What it accepts.</b> Any namespace prefix (elements are recognised by their namespace, <c>urn:oasis:names:tc:xliff:document:2.0</c>,
/// which XLIFF 2.0 and 2.1 share, and by their local name), attributes in any order (they are looked up by name), several <c>file</c>
/// elements, groups nested to any depth, and everything that the standard lets other tools add: <c>notes</c> and <c>skeleton</c>, elements
/// of other namespaces (metadata, matches, glossary, change tracking, validation and format-style modules) anywhere outside the content
/// of a <c>source</c>, <c>target</c> or <c>data</c>, and attributes of other namespaces anywhere. They are skipped. A <c>version</c> of
/// <c>2.x</c> is accepted. <c>srcLang</c> is required, as the standard requires it; <c>trgLang</c> is optional.
/// </para>
/// <para>
/// <b>What it refuses.</b> A root that is not <c>xliff</c> of XLIFF 2 (XLIFF 1.2 has another namespace), a missing <c>file</c>, an element
/// of the XLIFF namespace where the standard does not allow it, an element inside a <c>source</c>, <c>target</c> or <c>data</c> that is not
/// an inline element of the standard, text outside the content elements, a missing required attribute (<c>id</c> of a file, group, unit,
/// <c>data</c> and of every inline element except an <c>ec</c> that has <c>startRef</c>), a flag that is not <c>yes</c> or <c>no</c>, a
/// <c>cp</c> that does not name a Unicode scalar value, a duplicate unit ID in a file, a duplicate <c>data</c> ID in a unit and a segment
/// without <c>source</c>.
/// </para>
/// <para>
/// <b>Content.</b> Text is kept exactly as the document has it (white space inside a <c>source</c>, a <c>target</c> or a <c>data</c> is
/// content; white space between structural elements is not). Adjacent text, <c>cp</c> and CDATA form one <see cref="XliffReadText"/>.
/// The codes are not checked against each other (a <c>pc</c> may be missing from a target, an <c>ec</c> may point at nothing): that is the
/// import's judgement, with the original data of the unit at hand.
/// </para>
/// </remarks>
internal static class XliffReader
{
    /// <summary>The code of every failure of this reader: <c>PSA4008</c>, <c>MalformedXliff</c>.</summary>
    internal static readonly DiagnosticCode MalformedCode = DiagnosticCode.Parse("PSA4008", CultureInfo.InvariantCulture);

    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string UnitLimitName = nameof(EnhancementLimits.MaxXliffUnits);
    private const string NestingLimitName = nameof(EnhancementLimits.MaxXliffInlineNestingDepth);
    private const int MaxCodePoint = 0x10FFFF;

    // Characters that XML 1.0 forbids are not recovered: XLIFF has cp for them, so a document that holds one is malformed.
    private static readonly SafeXmlReaderOptions s_options = new(XmlDtdPolicy.Prohibit, RecoverInvalidCharacters: false);

    /// <summary>Reads an XLIFF document.</summary>
    /// <param name="input">The bytes of the document. It is read from its current position and is not closed.</param>
    /// <param name="limits">The bounds on the number of units and on the nesting of inline codes.</param>
    /// <param name="scope">The operation, which gives the XML limits, the diagnostics and the cancellation.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    /// <exception cref="CorruptDocumentException">The document is not a well-formed XLIFF 2 document, or it has a DTD or an entity (PSA4008).</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The document has more units than <see cref="XliffLimits.MaxUnits"/> or codes that nest deeper than
    /// <see cref="XliffLimits.MaxInlineNestingDepth"/>, or it breaks a limit of the XML reader (PS0511).
    /// </exception>
    internal static XliffDocument Read(Stream input, XliffLimits limits, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(scope);
        XmlReader? xml = null;
        try
        {
            xml = SafeXml.CreateReader(input, s_options, scope);
            return new Session(xml, limits, scope.Diagnostics).ReadDocument();
        }
        catch (XmlException exception)
        {
            // Some errors of the framework reader (a prohibited DTD among them) carry no position.
            DiagnosticLocation? location = exception.LineNumber > 0 ? new DiagnosticLocation(Line: exception.LineNumber, Column: exception.LinePosition) : null;
            Throw(
                scope.Diagnostics,
                "The XLIFF document is not well-formed XML, or it has a document type declaration (DTD) or an entity, which import refuses.",
                location,
                exception);
            throw; // Not reached: the call above always throws. It tells the compiler that the catch block does not fall through.
        }
        catch (CorruptDocumentException exception) when (exception.Code != MalformedCode)
        {
            // The XML reader refused a character that XML 1.0 forbids (PS0692, already reported); the document is a malformed XLIFF document.
            Throw(scope.Diagnostics, "The XLIFF document has a character that XML 1.0 forbids; XLIFF writes such a character as a cp element.", null, exception);
            throw; // Not reached.
        }
        finally
        {
            xml?.Dispose();
        }
    }

    /// <summary>
    /// Reports PSA4008 and throws it as a <see cref="CorruptDocumentException"/>. It is the only place that creates the exception; the import
    /// calls it for a document that is well-formed but that it cannot apply.
    /// </summary>
    /// <param name="diagnostics">The diagnostics of the operation.</param>
    /// <param name="reason">What is wrong, in words that hold no document text that is not sanitized.</param>
    /// <param name="location">The position, or <see langword="null"/>.</param>
    /// <param name="inner">The exception that caused the failure, or <see langword="null"/>.</param>
    [DoesNotReturn]
    internal static void Throw(DiagnosticsReporter diagnostics, string reason, DiagnosticLocation? location, Exception? inner)
    {
        string text = location is { Line: { } line, Column: { } column }
            ? string.Create(CultureInfo.InvariantCulture, $"{reason} (line {line}, column {column})")
            : reason;
        var exception = new CorruptDocumentException(MalformedCode, text, location ?? new DiagnosticLocation(), inner);
        var diagnostic = new Diagnostic
        {
            Code = MalformedCode,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = exception.Message,
            Location = location,
        };
        diagnostics.ReportAndThrow(diagnostic, exception);
    }

    // One read of one document. The structure above the units (files and groups) is walked with an explicit stack, so the depth of the
    // groups costs no stack; the content of a unit recurses only as deep as the nesting limit allows.
    private sealed class Session
    {
        private readonly XmlReader _xml;
        private readonly XliffLimits _limits;
        private readonly DiagnosticsReporter _diagnostics;
        private readonly List<XliffFileInfo> _files = [];
        private readonly List<XliffReadUnit> _units = [];
        private readonly List<OpenGroup> _groups = [];
        private XliffFileInfo? _file;
        private bool _fileTranslatable = true;
        private HashSet<string>? _unitIds;

        internal Session(XmlReader xml, XliffLimits limits, DiagnosticsReporter diagnostics)
        {
            _xml = xml;
            _limits = limits;
            _diagnostics = diagnostics;
        }

        private readonly record struct OpenGroup(XliffGroupInfo Info, bool Translatable);

        internal XliffDocument ReadDocument()
        {
            if (!MoveToRoot())
            {
                Fail("The document has no root element.");
            }

            if (!IsCore("xliff"))
            {
                Fail("The root element is not xliff of XLIFF 2 (namespace " + XliffWriter.Namespace + "); XLIFF 1.2 is not supported.");
            }

            string version = Required("version", "xliff");
            if (!IsVersion2(version))
            {
                Fail("XLIFF version " + MessageText.Sanitize(version) + " is not supported; the reader accepts version 2.x.");
            }

            string sourceLanguage = Required("srcLang", "xliff");
            string? targetLanguage = _xml.GetAttribute("trgLang");
            if (_xml.IsEmptyElement)
            {
                Fail("The document has no file element.");
            }

            ReadStructure();
            if (_files.Count == 0)
            {
                Fail("The document has no file element.");
            }

            return new XliffDocument(version, sourceLanguage, targetLanguage, [.. _files], [.. _units]);
        }

        private bool MoveToRoot()
        {
            while (_xml.Read())
            {
                if (_xml.NodeType == XmlNodeType.Element)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsVersion2(string version)
        {
            if (version.Length < 3 || version[0] != '2' || version[1] != '.')
            {
                return false;
            }

            for (int i = 2; i < version.Length; i++)
            {
                if (version[i] is < '0' or > '9')
                {
                    return false;
                }
            }

            return true;
        }

        // ------------------------------------------------------------------ files and groups

        // From the root element to its end tag. Files and groups open and close here; a unit is read whole by ReadUnit.
        private void ReadStructure()
        {
            while (_xml.Read())
            {
                switch (_xml.NodeType)
                {
                    case XmlNodeType.Element:
                        StructureElement();
                        break;
                    case XmlNodeType.EndElement:
                        if (StructureEnd())
                        {
                            return;
                        }

                        break;
                    case XmlNodeType.Text:
                    case XmlNodeType.CDATA:
                        Fail("Text is not allowed between the elements of an XLIFF document.");
                        break;
                    default:
                        break;
                }
            }
        }

        private void StructureElement()
        {
            if (!IsCoreNamespace())
            {
                SkipElement();
                return;
            }

            string name = _xml.LocalName;
            if (_file is null)
            {
                if (name != "file")
                {
                    Fail("The element " + MessageText.Sanitize(name) + " is not allowed directly in xliff; only file is.");
                }

                StartFile();
                return;
            }

            switch (name)
            {
                case "group":
                    StartGroup();
                    break;
                case "unit":
                    ReadUnit();
                    break;
                case "notes":
                case "skeleton":
                    SkipElement();
                    break;
                default:
                    Fail("The element " + MessageText.Sanitize(name) + " is not allowed in a file or a group.");
                    break;
            }
        }

        // Returns true at the end tag of the root.
        private bool StructureEnd()
        {
            if (_xml.Depth == 0)
            {
                return true;
            }

            if (IsCoreNamespace())
            {
                if (_xml.LocalName == "group" && _groups.Count > 0)
                {
                    _groups.RemoveAt(_groups.Count - 1);
                }
                else if (_xml.LocalName == "file")
                {
                    _file = null;
                    _unitIds = null;
                    _groups.Clear();
                }
            }

            return false;
        }

        private void StartFile()
        {
            string id = Required("id", "file");
            var file = new XliffFileInfo(id, _xml.GetAttribute("original"));
            _files.Add(file);
            bool translatable = YesNo("translate", true);
            if (_xml.IsEmptyElement)
            {
                return;
            }

            _file = file;
            _fileTranslatable = translatable;
            _unitIds = new HashSet<string>(StringComparer.Ordinal);
            _groups.Clear();
        }

        private void StartGroup()
        {
            string id = Required("id", "group");
            XliffGroupInfo? parent = _groups.Count > 0 ? _groups[^1].Info : null;
            var info = new XliffGroupInfo(id, _xml.GetAttribute("name"), _xml.GetAttribute("type"), parent);
            bool translatable = YesNo("translate", CurrentTranslatable());
            if (!_xml.IsEmptyElement)
            {
                _groups.Add(new OpenGroup(info, translatable));
            }
        }

        private bool CurrentTranslatable()
        {
            return _groups.Count > 0 ? _groups[^1].Translatable : _fileTranslatable;
        }

        // ------------------------------------------------------------------ units

        private void ReadUnit()
        {
            string id = Required("id", "unit");
            string? name = _xml.GetAttribute("name");
            string? type = _xml.GetAttribute("type");
            bool translatable = YesNo("translate", CurrentTranslatable());
            CountUnit();
            if (!_unitIds!.Add(id))
            {
                Fail("The unit id " + MessageText.Sanitize(id) + " occurs twice in the file.");
            }

            var data = new List<XliffReadData>();
            var segments = new List<XliffReadSegment>();
            if (!_xml.IsEmptyElement)
            {
                int depth = _xml.Depth;
                while (NextChildElement(depth))
                {
                    if (!IsCoreNamespace())
                    {
                        SkipElement();
                        continue;
                    }

                    switch (_xml.LocalName)
                    {
                        case "originalData":
                            ReadOriginalData(data);
                            break;
                        case "segment":
                            segments.Add(ReadSegment(isIgnorable: false));
                            break;
                        case "ignorable":
                            segments.Add(ReadSegment(isIgnorable: true));
                            break;
                        case "notes":
                            SkipElement();
                            break;
                        default:
                            Fail("The element " + MessageText.Sanitize(_xml.LocalName) + " is not allowed in a unit.");
                            break;
                    }
                }
            }

            _units.Add(new XliffReadUnit(id, name, type, translatable, _file!, _groups.Count > 0 ? _groups[^1].Info : null, [.. data], [.. segments]));
        }

        private void CountUnit()
        {
            if (_units.Count >= _limits.MaxUnits)
            {
                _diagnostics.ThrowLimitExceeded(new LimitId(UnitLimitName), _limits.MaxUnits, (long)_units.Count + 1, Here());
            }
        }

        private void ReadOriginalData(List<XliffReadData> data)
        {
            if (_xml.IsEmptyElement)
            {
                return;
            }

            int depth = _xml.Depth;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (XliffReadData known in data)
            {
                _ = ids.Add(known.Id);
            }

            while (NextChildElement(depth))
            {
                if (!IsCoreNamespace())
                {
                    SkipElement();
                    continue;
                }

                if (_xml.LocalName != "data")
                {
                    Fail("The element " + MessageText.Sanitize(_xml.LocalName) + " is not allowed in originalData.");
                }

                string id = Required("id", "data");
                if (!ids.Add(id))
                {
                    Fail("The data id " + MessageText.Sanitize(id) + " occurs twice in a unit.");
                }

                data.Add(new XliffReadData(id, ReadDataText()));
            }
        }

        // The text of a data element: text and cp elements, nothing else.
        private string ReadDataText()
        {
            if (_xml.IsEmptyElement)
            {
                return string.Empty;
            }

            int depth = _xml.Depth;
            var text = new StringBuilder();
            while (_xml.Read())
            {
                switch (_xml.NodeType)
                {
                    case XmlNodeType.Text:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                    case XmlNodeType.CDATA:
                        _ = text.Append(_xml.Value);
                        break;
                    case XmlNodeType.Element:
                        if (IsCoreNamespace() && _xml.LocalName == "cp")
                        {
                            AppendCodePoint(text);
                            SkipElement();
                        }
                        else
                        {
                            Fail("The element " + MessageText.Sanitize(_xml.LocalName) + " is not allowed in data; only text and cp are.");
                        }

                        break;
                    case XmlNodeType.EndElement:
                        if (_xml.Depth == depth)
                        {
                            return text.ToString();
                        }

                        break;
                    default:
                        break;
                }
            }

            return text.ToString();
        }

        private XliffReadSegment ReadSegment(bool isIgnorable)
        {
            string element = isIgnorable ? "ignorable" : "segment";
            string? id = _xml.GetAttribute("id");
            string? state = isIgnorable ? null : _xml.GetAttribute("state");
            string? subState = isIgnorable ? null : _xml.GetAttribute("subState");
            XliffReadContent? source = null;
            XliffReadContent? target = null;
            if (!_xml.IsEmptyElement)
            {
                int depth = _xml.Depth;
                while (NextChildElement(depth))
                {
                    if (!IsCoreNamespace())
                    {
                        SkipElement();
                        continue;
                    }

                    switch (_xml.LocalName)
                    {
                        case "source":
                            if (source is not null)
                            {
                                Fail("A " + element + " has two source elements.");
                            }

                            source = ReadContent();
                            break;
                        case "target":
                            if (target is not null)
                            {
                                Fail("A " + element + " has two target elements.");
                            }

                            target = ReadContent();
                            break;
                        default:
                            Fail("The element " + MessageText.Sanitize(_xml.LocalName) + " is not allowed in a " + element + ".");
                            break;
                    }
                }
            }

            if (source is null)
            {
                Fail("A " + element + " has no source element.");
            }

            return new XliffReadSegment(id, isIgnorable, state, subState, source, target);
        }

        private XliffReadContent ReadContent()
        {
            string? language = _xml.GetAttribute("lang", XmlNamespace);
            int? order = _xml.LocalName == "target" ? ReadOrder() : null;
            return new XliffReadContent(language, ReadNodes(0)) { Order = order };
        }

        // The order attribute of a target: a whole number from 1.
        private int? ReadOrder()
        {
            string? value = _xml.GetAttribute("order");
            if (value is null)
            {
                return null;
            }

            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int order) || order < 1)
            {
                Fail("The attribute order of a target is " + MessageText.Sanitize(value) + ", not a whole number from 1.");
            }

            return order;
        }

        // ------------------------------------------------------------------ inline content

        // The content of the element the reader stands on (source, target, pc, mrk): text, cp and inline elements. nesting is the number of
        // paired elements around it.
        private XliffReadNode[] ReadNodes(int nesting)
        {
            if (_xml.IsEmptyElement)
            {
                return [];
            }

            int depth = _xml.Depth;
            var nodes = new List<XliffReadNode>();
            StringBuilder? text = null;
            while (_xml.Read())
            {
                switch (_xml.NodeType)
                {
                    case XmlNodeType.Text:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                    case XmlNodeType.CDATA:
                        _ = (text ??= new StringBuilder()).Append(_xml.Value);
                        break;
                    case XmlNodeType.Element:
                        if (!IsCoreNamespace())
                        {
                            Fail("The element " + MessageText.Sanitize(_xml.LocalName) + " is not allowed in the content of a source or target.");
                        }

                        if (_xml.LocalName == "cp")
                        {
                            AppendCodePoint(text ??= new StringBuilder());
                            SkipElement();
                            break;
                        }

                        FlushText(nodes, ref text);
                        nodes.Add(ReadInlineElement(nesting));
                        break;
                    case XmlNodeType.EndElement:
                        if (_xml.Depth == depth)
                        {
                            FlushText(nodes, ref text);
                            return [.. nodes];
                        }

                        break;
                    default:
                        break;
                }
            }

            FlushText(nodes, ref text);
            return [.. nodes];
        }

        private static void FlushText(List<XliffReadNode> nodes, ref StringBuilder? text)
        {
            if (text is { Length: > 0 })
            {
                nodes.Add(new XliffReadText(text.ToString()));
            }

            text = null;
        }

        // The inline element the reader stands on. Attributes are read before the content, which moves the reader.
        private XliffReadCode ReadInlineElement(int nesting)
        {
            string name = _xml.LocalName;
            switch (name)
            {
                case "ph":
                    return ReadPlaceholder();
                case "pc":
                    return ReadPaired(nesting);
                case "sc":
                    return ReadStartCode();
                case "ec":
                    return ReadEndCode();
                case "mrk":
                    return ReadMarker(nesting);
                case "sm":
                    return ReadMarkerStart();
                case "em":
                    return ReadMarkerEnd();
                default:
                    Fail("The element " + MessageText.Sanitize(name) + " is not an inline element of XLIFF 2.");
                    throw new UnreachableException();
            }
        }

        private XliffReadCode ReadPlaceholder()
        {
            string id = Required("id", "ph");
            var code = new XliffReadCode(XliffReadCodeKind.Placeholder, id, null)
            {
                Type = _xml.GetAttribute("type"),
                SubType = _xml.GetAttribute("subType"),
                CanCopy = YesNo("canCopy", true),
                CanDelete = YesNo("canDelete", true),
                CanReorder = Reorder(),
                CopyOf = _xml.GetAttribute("copyOf"),
                DataRef = _xml.GetAttribute("dataRef"),
                EquivalentText = _xml.GetAttribute("equiv"),
                Display = _xml.GetAttribute("disp"),
            };
            SkipElement();
            return code;
        }

        private XliffReadCode ReadPaired(int nesting)
        {
            CheckNesting(nesting + 1);
            string id = Required("id", "pc");
            string? type = _xml.GetAttribute("type");
            string? subType = _xml.GetAttribute("subType");
            bool canCopy = YesNo("canCopy", true);
            bool canDelete = YesNo("canDelete", true);
            XliffReorder reorder = Reorder();
            string? copyOf = _xml.GetAttribute("copyOf");
            string? dataRef = _xml.GetAttribute("dataRefStart");
            string? dataRefEnd = _xml.GetAttribute("dataRefEnd");
            string? equivalent = _xml.GetAttribute("equivStart");
            string? equivalentEnd = _xml.GetAttribute("equivEnd");
            string? display = _xml.GetAttribute("dispStart");
            string? displayEnd = _xml.GetAttribute("dispEnd");
            XliffReadNode[] children = ReadNodes(nesting + 1);
            return new XliffReadCode(XliffReadCodeKind.Paired, id, children)
            {
                Type = type,
                SubType = subType,
                CanCopy = canCopy,
                CanDelete = canDelete,
                CanReorder = reorder,
                CopyOf = copyOf,
                DataRef = dataRef,
                DataRefEnd = dataRefEnd,
                EquivalentText = equivalent,
                EquivalentTextEnd = equivalentEnd,
                Display = display,
                DisplayEnd = displayEnd,
            };
        }

        private XliffReadCode ReadStartCode()
        {
            string id = Required("id", "sc");
            var code = new XliffReadCode(XliffReadCodeKind.Start, id, null)
            {
                Type = _xml.GetAttribute("type"),
                SubType = _xml.GetAttribute("subType"),
                CanCopy = YesNo("canCopy", true),
                CanDelete = YesNo("canDelete", true),
                CanReorder = Reorder(),
                CopyOf = _xml.GetAttribute("copyOf"),
                DataRef = _xml.GetAttribute("dataRef"),
                EquivalentText = _xml.GetAttribute("equiv"),
                Display = _xml.GetAttribute("disp"),
                IsIsolated = YesNo("isolated", false),
            };
            SkipElement();
            return code;
        }

        private XliffReadCode ReadEndCode()
        {
            string? id = _xml.GetAttribute("id");
            string? startRef = _xml.GetAttribute("startRef");
            if (string.IsNullOrEmpty(id) && string.IsNullOrEmpty(startRef))
            {
                Fail("An ec element has neither an id nor a startRef.");
            }

            var code = new XliffReadCode(XliffReadCodeKind.End, string.IsNullOrEmpty(id) ? null : id, null)
            {
                Type = _xml.GetAttribute("type"),
                SubType = _xml.GetAttribute("subType"),
                CanCopy = YesNo("canCopy", true),
                CanDelete = YesNo("canDelete", true),
                CanReorder = Reorder(),
                CopyOf = _xml.GetAttribute("copyOf"),
                DataRef = _xml.GetAttribute("dataRef"),
                EquivalentText = _xml.GetAttribute("equiv"),
                Display = _xml.GetAttribute("disp"),
                IsIsolated = YesNo("isolated", false),
                StartRef = string.IsNullOrEmpty(startRef) ? null : startRef,
            };
            SkipElement();
            return code;
        }

        private XliffReadCode ReadMarker(int nesting)
        {
            CheckNesting(nesting + 1);
            string id = Required("id", "mrk");
            string? type = _xml.GetAttribute("type");
            string? reference = _xml.GetAttribute("ref");
            string? value = _xml.GetAttribute("value");
            bool? translate = OptionalYesNo("translate");
            XliffReadNode[] children = ReadNodes(nesting + 1);
            return new XliffReadCode(XliffReadCodeKind.Marker, id, children)
            {
                Type = type,
                Reference = reference,
                Value = value,
                Translate = translate,
            };
        }

        private XliffReadCode ReadMarkerStart()
        {
            string id = Required("id", "sm");
            var code = new XliffReadCode(XliffReadCodeKind.MarkerStart, id, null)
            {
                Type = _xml.GetAttribute("type"),
                Reference = _xml.GetAttribute("ref"),
                Value = _xml.GetAttribute("value"),
                Translate = OptionalYesNo("translate"),
            };
            SkipElement();
            return code;
        }

        private XliffReadCode ReadMarkerEnd()
        {
            string startRef = Required("startRef", "em");
            var code = new XliffReadCode(XliffReadCodeKind.MarkerEnd, null, null) { StartRef = startRef };
            SkipElement();
            return code;
        }

        private void CheckNesting(int level)
        {
            if (level > _limits.MaxInlineNestingDepth)
            {
                _diagnostics.ThrowLimitExceeded(new LimitId(NestingLimitName), _limits.MaxInlineNestingDepth, level, Here());
            }
        }

        // ------------------------------------------------------------------ helpers

        // Moves to the next child element of the element at parentDepth, passing white space, comments and processing instructions; false at the
        // end tag of the parent. Every handler leaves the reader on the last node of its element, so no end tag of a child is seen here.
        private bool NextChildElement(int parentDepth)
        {
            while (_xml.Read())
            {
                switch (_xml.NodeType)
                {
                    case XmlNodeType.Element:
                        return true;
                    case XmlNodeType.EndElement:
                        if (_xml.Depth == parentDepth)
                        {
                            return false;
                        }

                        break;
                    case XmlNodeType.Text:
                    case XmlNodeType.CDATA:
                        Fail("Text is not allowed between the elements of a unit.");
                        break;
                    default:
                        break;
                }
            }

            return false;
        }

        // Leaves the reader on the element, or on its end tag, so the next Read moves past it.
        private void SkipElement()
        {
            if (_xml.IsEmptyElement)
            {
                return;
            }

            int depth = _xml.Depth;
            while (_xml.Read())
            {
                if (_xml.NodeType == XmlNodeType.EndElement && _xml.Depth == depth)
                {
                    return;
                }
            }
        }

        private bool IsCoreNamespace()
        {
            return string.Equals(_xml.NamespaceURI, XliffWriter.Namespace, StringComparison.Ordinal);
        }

        private bool IsCore(string localName)
        {
            return IsCoreNamespace() && string.Equals(_xml.LocalName, localName, StringComparison.Ordinal);
        }

        private string Required(string attribute, string element)
        {
            string? value = _xml.GetAttribute(attribute);
            if (string.IsNullOrEmpty(value))
            {
                Fail("The " + element + " element has no " + attribute + " attribute.");
            }

            return value;
        }

        private bool YesNo(string attribute, bool fallback)
        {
            return OptionalYesNo(attribute) ?? fallback;
        }

        private bool? OptionalYesNo(string attribute)
        {
            string? value = _xml.GetAttribute(attribute);
            switch (value)
            {
                case null:
                    return null;
                case "yes":
                    return true;
                case "no":
                    return false;
                default:
                    Fail("The attribute " + attribute + " is " + MessageText.Sanitize(value) + ", not yes or no.");
                    return null;
            }
        }

        private XliffReorder Reorder()
        {
            string? value = _xml.GetAttribute("canReorder");
            switch (value)
            {
                case null:
                case "yes":
                    return XliffReorder.Yes;
                case "firstNo":
                    return XliffReorder.FirstNo;
                case "no":
                    return XliffReorder.No;
                default:
                    Fail("The attribute canReorder is " + MessageText.Sanitize(value) + ", not yes, firstNo or no.");
                    return XliffReorder.Yes;
            }
        }

        // The cp element the reader stands on: its hex attribute names a Unicode scalar value.
        private void AppendCodePoint(StringBuilder text)
        {
            string? hex = _xml.GetAttribute("hex");
            int value = -1;
            if (!string.IsNullOrEmpty(hex) && hex.Length <= 6)
            {
                if (!int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value))
                {
                    value = -1;
                }
            }

            if (value is < 0 or > MaxCodePoint or (>= 0xD800 and <= 0xDFFF))
            {
                Fail("A cp element does not name a Unicode scalar value in its hex attribute.");
            }

            _ = text.Append(char.ConvertFromUtf32(value));
        }

        private DiagnosticLocation? Here()
        {
            return _xml is IXmlLineInfo { } info && info.HasLineInfo() ? new DiagnosticLocation(Line: info.LineNumber, Column: info.LinePosition) : null;
        }

        [DoesNotReturn]
        private void Fail(string reason)
        {
            Throw(_diagnostics, reason, Here(), null);
        }
    }
}
