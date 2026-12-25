// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// <c>mc:AlternateContent</c> in the processed view (ECMA-376-3:2015 section 10.2, spec 06 section 6.7 step 3, FR-PKG-235, FR-PKG-236,
/// FR-PKG-237, FR-PKG-238).
/// </summary>
/// <remarks>
/// <para>
/// <b>Selection.</b> The reader reads the whole <c>mc:AlternateContent</c> element before it shows anything of it, and selects the first
/// <c>mc:Choice</c> whose <c>Requires</c> prefixes all resolve, in the scope of that <c>mc:Choice</c>, to namespaces it understands;
/// otherwise the <c>mc:Fallback</c>; otherwise nothing. The processed view leaves out the <c>mc:AlternateContent</c> element and the
/// selected branch element and shows the branch's children as children of the parent of <c>mc:AlternateContent</c>, at its depth, like the
/// children of an <c>mc:ProcessContent</c> wrapper. The other branches are not processed: what they hold is neither checked nor reported.
/// </para>
/// <para>
/// <b>Preservation.</b> Once the branch is selected, and after the diagnostics of the block, the sink receives the whole block as an
/// <see cref="AlternateContentRecord"/> with the child index of the block (<see cref="IMcePreservationSink.OnAlternateContent"/>), also
/// when nothing is selected (FR-PKG-236). A block inside the selected branch reaches the sink when the branch reader comes to it.
/// </para>
/// <para>
/// <b>Malformed blocks.</b> PS0652 reports, in this order, an <c>mc:AlternateContent</c> without child elements, one without
/// <c>mc:Choice</c>, one with text of its own, and then, in document order, an <c>mc:Choice</c> without a <c>Requires</c> value, every
/// <c>mc:Fallback</c> after the first, a first <c>mc:Fallback</c> that an <c>mc:Choice</c> follows, and a child element that is neither.
/// None of them is selected; the valid branches around them still are, so an <c>mc:Fallback</c> without any <c>mc:Choice</c> is selected
/// after the report. A <c>Requires</c> prefix that is not declared, or a token that is not a prefix, is reported with PS0650 and keeps its
/// <c>mc:Choice</c> from being selected.
/// </para>
/// <para>
/// <b>Scope.</b> The selected branch is read again from the captured XML in the scope of the original: the markup-compatibility attributes of
/// <c>mc:AlternateContent</c> and of the branch element apply to the branch's content, prefixes declared outside the block still resolve,
/// <c>xml:lang</c> and <c>xml:space</c> stay in scope, and <c>mc:AlternateContent</c> inside the branch is processed in the same way, at
/// any depth (FR-PKG-238, FR-PKG-242). Line numbers of elements in the branch are those of the input; other nodes of the branch report the
/// position of the element before them. The names come from the name table of the wrapped reader.
/// </para>
/// <para>
/// <b>Limits.</b> Every element of the block, in every branch, counts against <see cref="ResourceLimits.MaxXmlDepth"/>, and nested
/// <c>mc:AlternateContent</c> elements count against <see cref="ResourceLimits.MaxAlternateContentDepth"/> (FR-PKG-244); a deeper element
/// reports PS0511 and fails with <see cref="ResourceLimitExceededException"/> before anything of the block is shown.
/// </para>
/// </remarks>
public sealed partial class MceXmlReader
{
    private const string MalformedAlternateContent = "Malformed mc:AlternateContent: ";
    private const string XmlnsPrefix = "xmlns";

    private readonly int _maxAlternateContentDepth;

    // The number of mc:AlternateContent blocks read so far, which tells their diagnostics apart.
    private int _alternateContentBlocks;

    // The settings of the readers of branches, which are all in the name table of the part.
    private XmlReaderSettings? _branchSettings;

    private enum BranchKind
    {
        Choice,
        Fallback,
        Other,
    }

    // Takes the element the wrapped reader has just read when it is mc:AlternateContent or the element of the selected branch, which the
    // processed view leaves out; returns false for every other element. The element's context is open.
    private bool TakeAlternateContent()
    {
        if (!MceNamespace.IsMce(_inner.NamespaceURI))
        {
            return false;
        }

        if (_inner is AlternateContentBranch branch && branch.IsOnBranchElement)
        {
            // Unwrapped like an mc:ProcessContent wrapper: its end tag is left out when it comes, and its children are shown at its depth.
            if (!_inner.IsEmptyElement)
            {
                _wrapperDepths.Add(_contexts.Depth);
            }

            return true;
        }

        if (!string.Equals(_inner.LocalName, MceNamespace.AlternateContent, StringComparison.Ordinal))
        {
            return false;
        }

        ReadAlternateContent();
        return true;
    }

    // Goes back to the reader the selected branch was read from once the branch reader is done; returns false when there is no branch.
    private bool EndAlternateContentBranch()
    {
        if (_inner is not AlternateContentBranch branch)
        {
            return false;
        }

        _inner = branch.Detach();
        _active = _inner is AlternateContentBranch around ? around.Plain : _plain;
        _quiet = _inner is AlternateContentBranch ? _active : _outer as PlainXmlReader;
        return true;
    }

    // Captures the mc:AlternateContent element the wrapped reader is on, selects a branch, and, when there is one, makes a reader of the
    // branch the wrapped reader. The wrapped reader ends on the block's end tag, or on the block when it is empty.
    private void ReadAlternateContent()
    {
        int level = _inner is AlternateContentBranch outer ? outer.Level + 1 : 1;
        if (level > _maxAlternateContentDepth)
        {
            Fail(LimitIds.MaxAlternateContentDepth, _maxAlternateContentDepth, level);
        }

        int block = ++_alternateContentBlocks;
        var capture = new AlternateContentCapture(HasLineInfo());
        string xml = Capture(capture, level, out List<KeyValuePair<string, string>> declarations);
        int selected = SelectBranch(capture, block);
        DeliverAlternateContent(xml, capture.Children, selected, declarations);
        if (selected < 0)
        {
            // The block's context closes on the next read, as for an element that is left out.
            _popPending = true;
            return;
        }

        // The block is unwrapped too; its end tag comes from the branch reader, which closes its context.
        _wrapperDepths.Add(_contexts.Depth);
        AlternateContentBranch opened = OpenBranch(xml, capture, selected, level);
        _inner = opened;
        _active = opened.Plain;
        _quiet = _active;
    }

    // Copies the block to XML with the default namespace in scope, records the position of each of its elements and the head of each of
    // its child elements, and counts the depths against the limits.
    private string Capture(AlternateContentCapture capture, int level, out List<KeyValuePair<string, string>> declarations)
    {
        if (_active is { Document.HasStrictNamespaces: false } plain && _contexts.XmlSpace != System.Xml.XmlSpace.Preserve && NamespacesToDeclare() is { Count: 0 } none)
        {
            // The text comes from the part as it is, and the walk only takes notes.
            declarations = none;
            int block = plain.NodeIndex;
            bool isWalked = ReferenceEquals(_inner, plain) && TryWalk(plain, capture, level);
            if (isWalked && _sink is null)
            {
                return string.Empty;
            }

            // Only the sink gets the text; the branch is read from the bytes.
            using var copy = new PlainXmlCopier(plain.Document);
            copy.Copy(block);
            string copied = _sink is null ? string.Empty : Encoding.UTF8.GetString(copy.Written);
            if (isWalked)
            {
                return copied;
            }

            capture.Text = copy.Detach(out int length);
            capture.TextLength = length;
            int blockDepth = _inner.Depth;
            capture.AddElement(this);
            if (!_inner.IsEmptyElement)
            {
                CaptureContent(null, capture, _contexts.Depth, blockDepth, level);
            }

            return copied;
        }

        var builder = new StringBuilder();
        using (var text = new StringWriter(builder, CultureInfo.InvariantCulture))
        using (var writer = XmlWriter.Create(text, CreateRawSettings()))
        {
            int baseDepth = _contexts.Depth;
            int innerDepth = _inner.Depth;
            capture.AddElement(this);
            declarations = NamespacesToDeclare();
            CopyElementStart(writer);
            foreach (KeyValuePair<string, string> declaration in declarations)
            {
                if (declaration.Key.Length == 0)
                {
                    writer.WriteAttributeString(XmlnsPrefix, XmlnsUri, declaration.Value);
                }
                else
                {
                    writer.WriteAttributeString(XmlnsPrefix, declaration.Key, XmlnsUri, declaration.Value);
                }
            }

            if (_contexts.XmlSpace == System.Xml.XmlSpace.Preserve && _inner.GetAttribute(MceNamespace.XmlSpace, MceNamespace.XmlUri) is null)
            {
                // White space in the branch stays significant, as it was in the input.
                writer.WriteAttributeString("xml", MceNamespace.XmlSpace, MceNamespace.XmlUri, "preserve");
            }

            if (_inner.IsEmptyElement)
            {
                writer.WriteEndElement();
            }
            else
            {
                CaptureContent(writer, capture, baseDepth, innerDepth, level);
            }
        }

        return builder.ToString();
    }

    // The declarations in scope at the block that the block does not make itself, by prefix in ordinal order: with them on the captured
    // block, the elements of the branch need no declaration that the input does not have, and the prefixes in values resolve as in the
    // input. A wrapped reader that cannot list its declarations gives the default namespace only; the other prefixes then resolve through
    // it (AlternateContentBranch.LookupNamespace). So does the reader that was given when the scanned part below it is read directly.
    private List<KeyValuePair<string, string>> NamespacesToDeclare()
    {
        List<KeyValuePair<string, string>> declarations = [];
        if (_inner is IXmlNamespaceResolver resolver && !(_isBypassed && ReferenceEquals(_inner, _outer)))
        {
            foreach (KeyValuePair<string, string> pair in resolver.GetNamespacesInScope(XmlNamespaceScope.ExcludeXml))
            {
                if (pair.Value.Length != 0 && !string.Equals(pair.Key, XmlnsPrefix, StringComparison.Ordinal))
                {
                    declarations.Add(pair);
                }
            }

            declarations.Sort(static (left, right) => string.CompareOrdinal(left.Key, right.Key));
        }
        else if (_inner.LookupNamespace(string.Empty) is { Length: > 0 } defaultNamespace)
        {
            declarations.Add(new KeyValuePair<string, string>(string.Empty, defaultNamespace));
        }

        if (declarations.Count > 0)
        {
            _ = declarations.RemoveAll(pair => _inner.GetAttribute(pair.Key.Length == 0 ? XmlnsPrefix : XmlnsPrefix + ":" + pair.Key) is not null);
        }

        return declarations;
    }

    private void CaptureContent(XmlWriter? writer, AlternateContentCapture capture, int baseDepth, int innerDepth, int level)
    {
        // The input depths of the open mc:AlternateContent elements inside the block.
        List<int> openBlocks = [];
        while (_inner.Read())
        {
            switch (_inner.NodeType)
            {
                case XmlNodeType.Element:
                    int relative = _inner.Depth - innerDepth;
                    int depth = baseDepth + relative;
                    if (depth > _maxDepth)
                    {
                        Fail(LimitIds.MaxXmlDepth, _maxDepth, depth);
                    }

                    bool isMce = MceNamespace.IsMce(_inner.NamespaceURI);
                    if (isMce && string.Equals(_inner.LocalName, MceNamespace.AlternateContent, StringComparison.Ordinal))
                    {
                        int nestedLevel = level + openBlocks.Count + 1;
                        if (nestedLevel > _maxAlternateContentDepth)
                        {
                            Fail(LimitIds.MaxAlternateContentDepth, _maxAlternateContentDepth, nestedLevel);
                        }

                        if (!_inner.IsEmptyElement)
                        {
                            openBlocks.Add(_inner.Depth);
                        }
                    }

                    if (relative == 1)
                    {
                        capture.Children.Add(ReadBranchHead(capture.ElementCount, isMce));
                    }

                    capture.AddElement(this);
                    CopyElementStart(writer);
                    if (_inner.IsEmptyElement)
                    {
                        writer?.WriteEndElement();
                    }

                    break;
                case XmlNodeType.EndElement:
                    writer?.WriteFullEndElement();
                    if (_inner.Depth == innerDepth)
                    {
                        return;
                    }

                    if (openBlocks.Count > 0 && openBlocks[^1] == _inner.Depth)
                    {
                        openBlocks.RemoveAt(openBlocks.Count - 1);
                    }

                    break;
                case XmlNodeType.Text:
                    capture.HasText |= _inner.Depth == innerDepth + 1;
                    writer?.WriteString(_inner.Value);
                    break;
                case XmlNodeType.CDATA:
                    capture.HasText |= _inner.Depth == innerDepth + 1;
                    writer?.WriteCData(_inner.Value);
                    break;
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    writer?.WriteWhitespace(_inner.Value);
                    break;
                case XmlNodeType.Comment:
                    writer?.WriteComment(_inner.Value);
                    break;
                case XmlNodeType.ProcessingInstruction:
                    writer?.WriteProcessingInstruction(_inner.Name, _inner.Value);
                    break;
                default:
                    break;
            }
        }
    }

    // Takes the notes of CaptureContent from the nodes of the scanned part and moves the reader to the end tag of the block. It returns false, and the reader is where it was, when a limit is
    // exceeded, which CaptureContent reports.
    private bool TryWalk(PlainXmlReader plain, AlternateContentCapture capture, int level)
    {
        PlainXmlDocument document = plain.Document;
        ReadOnlySpan<PlainXmlNode> nodes = document.Nodes;
        int block = plain.NodeIndex;
        int end = nodes[block].Partner;
        int depth = _contexts.Depth;
        int elements = 1;
        bool hasText = false;
        List<int> ordinals = [];

        // The end tags of the open mc:AlternateContent elements inside the block, which are rare.
        List<int>? openBlocks = null;
        int relative = 0;
        for (int i = block + 1; i < end; i++)
        {
            ref readonly PlainXmlNode node = ref nodes[i];
            switch (node.Kind)
            {
                case PlainXmlKind.Element:
                    if (depth + relative + 1 > _maxDepth)
                    {
                        return false;
                    }

                    PlainXmlName name = document.Names[node.Name];
                    if (string.Equals(name.LocalName, MceNamespace.AlternateContent, StringComparison.Ordinal) && MceNamespace.IsMce(name.NamespaceUri))
                    {
                        if (level + (openBlocks?.Count ?? 0) + 1 > _maxAlternateContentDepth)
                        {
                            return false;
                        }

                        if (node.Partner != i)
                        {
                            (openBlocks ??= []).Add(node.Partner);
                        }
                    }

                    if (relative == 0)
                    {
                        ordinals.Add(elements);
                    }

                    elements++;
                    relative += node.Partner == i ? 0 : 1;
                    break;
                case PlainXmlKind.EndElement:
                    relative--;
                    if (openBlocks is { Count: > 0 } && openBlocks[^1] == i)
                    {
                        openBlocks.RemoveAt(openBlocks.Count - 1);
                    }

                    break;
                case PlainXmlKind.Text:
                    hasText |= relative == 0;
                    break;
                default:
                    break;
            }
        }

        capture.Source = plain;
        capture.Block = block;
        capture.ElementCount = elements;
        capture.HasText = hasText;
        while (plain.NodeIndex != end)
        {
            _ = plain.Read();
            if (plain.NodeType == XmlNodeType.Element)
            {
                capture.ChildNodes.Add(plain.NodeIndex);
                capture.Children.Add(ReadBranchHead(ordinals[capture.Children.Count], MceNamespace.IsMce(plain.NamespaceURI)));
                plain.MoveToEnd();
            }
        }

        return true;
    }

    // Classifies the child element of the block the wrapped reader is on and, for an mc:Choice, tells whether every namespace its Requires
    // names is understood, resolving the prefixes in the scope of the mc:Choice (FR-PKG-235).
    private BranchHead ReadBranchHead(int ordinal, bool isMce)
    {
        BranchKind kind = !isMce
            ? BranchKind.Other
            : _inner.LocalName switch
            {
                MceNamespace.Choice => BranchKind.Choice,
                MceNamespace.Fallback => BranchKind.Fallback,
                _ => BranchKind.Other,
            };
        if (kind != BranchKind.Choice)
        {
            return new BranchHead(kind, ordinal, HasRequires: false, IsUnderstood: false);
        }

        string? requires = _inner.GetAttribute(MceNamespace.Requires, string.Empty);
        bool hasRequires = false;
        bool understood = true;
        int position = 0;
        while (requires is not null && position < requires.Length)
        {
            while (position < requires.Length && MceNamespace.IsXmlWhiteSpace(requires[position]))
            {
                position++;
            }

            int start = position;
            while (position < requires.Length && !MceNamespace.IsXmlWhiteSpace(requires[position]))
            {
                position++;
            }

            if (position == start)
            {
                break;
            }

            hasRequires = true;
            string prefix = requires[start..position];
            string? namespaceUri = IsNcName(prefix) ? _inner.LookupNamespace(prefix) : null;
            if (namespaceUri is null)
            {
                ReportUnresolvedRequires(prefix);
                understood = false;
            }
            else if (!IsRequirementUnderstood(namespaceUri))
            {
                understood = false;
            }
        }

        return new BranchHead(kind, ordinal, hasRequires, hasRequires && understood);
    }

    private bool IsRequirementUnderstood(string namespaceUri)
    {
        return MceNamespace.IsMce(namespaceUri)
            || string.Equals(namespaceUri, MceNamespace.XmlUri, StringComparison.Ordinal)
            || _isUnderstood is null
            || _isUnderstood(namespaceUri);
    }

    private void ReportUnresolvedRequires(string token)
    {
        DiagnosticLocation location = CurrentLocation();
        string key = string.Create(CultureInfo.InvariantCulture, $"{location.Line}:{location.Column}:{MceNamespace.Requires}:{token}");
        _diagnostics.Report(DiagnosticDescriptors.UndeclaredMcePrefix, location, deduplicationKey: key);
    }

    // Selects the child of the block to show: the first valid mc:Choice whose namespaces are understood, else the valid mc:Fallback, else
    // none (-1). Reports what is malformed with PS0652 (FR-PKG-237).
    private int SelectBranch(AlternateContentCapture capture, int block)
    {
        List<BranchHead> children = capture.Children;
        int lastChoice = -1;
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].Kind == BranchKind.Choice)
            {
                lastChoice = i;
            }
        }

        if (children.Count == 0)
        {
            ReportMalformed(capture, 0, block, -1, "it has no mc:Choice and no mc:Fallback, so nothing is selected");
        }
        else if (lastChoice < 0)
        {
            ReportMalformed(capture, 0, block, -1, "it has no mc:Choice");
        }

        if (capture.HasText)
        {
            ReportMalformed(capture, 0, block, -2, "it has text of its own, which is not read");
        }

        int selected = -1;
        int fallback = -1;
        bool fallbackSeen = false;
        for (int i = 0; i < children.Count; i++)
        {
            BranchHead child = children[i];
            switch (child.Kind)
            {
                case BranchKind.Choice when !child.HasRequires:
                    ReportMalformed(capture, child.Ordinal, block, i, "an mc:Choice has no Requires value; it is not selected");
                    break;
                case BranchKind.Choice:
                    if (selected < 0 && child.IsUnderstood)
                    {
                        selected = i;
                    }

                    break;
                case BranchKind.Fallback when fallbackSeen:
                    ReportMalformed(capture, child.Ordinal, block, i, "it has more than one mc:Fallback; only the first counts");
                    break;
                case BranchKind.Fallback:
                    fallbackSeen = true;
                    if (i < lastChoice)
                    {
                        ReportMalformed(capture, child.Ordinal, block, i, "an mc:Fallback comes before an mc:Choice; it is not selected");
                    }
                    else
                    {
                        fallback = i;
                    }

                    break;
                default:
                    ReportMalformed(capture, child.Ordinal, block, i, "a child element is neither mc:Choice nor mc:Fallback; it is not selected");
                    break;
            }
        }

        return selected >= 0 ? selected : fallback;
    }

    private void ReportMalformed(AlternateContentCapture capture, int ordinal, int block, int child, string reason)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.InvalidAlternateContent;
        if (!_diagnostics.IsEnabled(descriptor))
        {
            return;
        }

        InputPosition position = capture.PositionOf(ordinal);
        var location = new DiagnosticLocation(
            PartName: _partName,
            Line: capture.HasLineInfo ? position.Line : null,
            Column: capture.HasLineInfo ? position.Column : null);
        _diagnostics.Report(
            new Diagnostic
            {
                Code = descriptor.Code,
                Severity = descriptor.DefaultSeverity,
                Category = descriptor.Category,
                Message = MalformedAlternateContent + reason + ".",
                Location = location,
            },
            string.Create(CultureInfo.InvariantCulture, $"{block}:{child}"));
    }

    // A reader of the captured block, positioned on the selected child, in the name table of the wrapped reader.
    private AlternateContentBranch OpenBranch(string xml, AlternateContentCapture capture, int selected, int level)
    {
        XmlReader outer = _inner;
        XmlReaderSettings settings = _branchSettings ??= new XmlReaderSettings
        {
            NameTable = outer.NameTable,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            CheckCharacters = false,
            IgnoreWhitespace = false,
            IgnoreComments = false,
            IgnoreProcessingInstructions = false,
            ConformanceLevel = ConformanceLevel.Document,
            ValidationType = ValidationType.None,
            CloseInput = true,
        };
        if (capture.Source is { } source)
        {
            // Of a block that is in a scanned part only the selected branch is copied and scanned again.
            using var copy = new PlainXmlCopier(source.Document);
            copy.Copy(capture.Block, capture.ChildNodes[selected]);
            capture.Text = copy.Detach(out int length);
            capture.TextLength = length;
        }

        int first = capture.Source is null ? selected : 0;
        XmlReader nested = Scan(ref xml, capture) is { } document ? new PlainXmlReader(document, settings, outer.NameTable) : XmlReader.Create(new StringReader(xml), settings);
        try
        {
            // The block, then its children; the ones before the selected one are skipped with their content.
            _ = nested.Read();
            _ = nested.Read();
            int index = 0;
            while ((nested.NodeType != XmlNodeType.Element || index != first) && !nested.EOF)
            {
                if (nested.NodeType == XmlNodeType.Element)
                {
                    index++;
                    nested.Skip();
                }
                else
                {
                    _ = nested.Read();
                }
            }
        }
        catch
        {
            nested.Dispose();
            throw;
        }

        return new AlternateContentBranch(outer, nested, capture, capture.Children[selected].Ordinal, level);
    }

    // Scans the captured block, or makes sure that there is its text when it is not plain.
    private PlainXmlDocument? Scan(ref string xml, AlternateContentCapture capture)
    {
        if (_plain is not { } plain)
        {
            return null;
        }

        if (capture.Text is not { } text)
        {
            return PlainXmlDocument.TryScan(xml, plain.Document.Names);
        }

        capture.Text = null;
        if (capture.TextLength <= PlainXmlDocument.MaxLength / 3
            && PlainXmlDocument.TryScan(text, capture.TextLength, isPooled: true, plain.Document.Names, ResourceLimits.TrustedDesktop) is { } document)
        {
            return document;
        }

        xml = Encoding.UTF8.GetString(text, 0, capture.TextLength);
        ArrayPool<byte>.Shared.Return(text);
        return null;
    }

    // The position of an element of a captured block in the input.
    private readonly record struct InputPosition(int Line, int Column);

    // A child element of a captured block: what it is, its ordinal among the block's elements, and for an mc:Choice whether it has a
    // Requires value and whether every namespace it names is understood.
    private readonly record struct BranchHead(BranchKind Kind, int Ordinal, bool HasRequires, bool IsUnderstood);

    // What the capture of a block records: the input position of each of its elements in document order, the block's own first, the heads of
    // its child elements, and whether it has text of its own.
    private sealed class AlternateContentCapture(bool hasLineInfo)
    {
        public bool HasLineInfo { get; } = hasLineInfo;

        private readonly List<InputPosition> _positions = [];
        private int _knownOrdinal;
        private int _knownNode;
        private int _elementCount;

        // The UTF-8 text of a block that was copied from a scanned part, in a rented buffer, until it is scanned.
        public byte[]? Text { get; set; }

        public int TextLength { get; set; }

        // The scanned part and the node of the block in it, which give the positions when somebody asks. Nearly nobody does, and finding one costs counting lines.
        public PlainXmlReader? Source { get; set; }

        public int Block { get; set; }

        public List<BranchHead> Children { get; } = [];

        // The nodes of the children in the scanned part.
        public List<int> ChildNodes { get; } = [];

        public bool HasText { get; set; }

        public int ElementCount
        {
            get => Source is null ? _positions.Count : _elementCount;
            set => _elementCount = value;
        }

        public void AddElement(MceXmlReader reader)
        {
            _positions.Add(HasLineInfo ? new InputPosition(reader.LineNumber, reader.LinePosition) : default);
        }

        // The position of an element by its number in document order; the block has the number 0.
        public InputPosition PositionOf(int ordinal)
        {
            if (Source is null)
            {
                return _positions[ordinal];
            }

            if (_knownNode == 0 || ordinal < _knownOrdinal)
            {
                (_knownOrdinal, _knownNode) = (0, Block);
            }

            ReadOnlySpan<PlainXmlNode> nodes = Source.ReadState == ReadState.Closed ? default : Source.Document.Nodes;
            if (nodes.IsEmpty)
            {
                return default;
            }

            while (_knownOrdinal < ordinal)
            {
                _knownNode++;
                _knownOrdinal += nodes[_knownNode].Kind == PlainXmlKind.Element ? 1 : 0;
            }

            (int line, int column) = Source.PositionOf(_knownNode);
            return new InputPosition(line, column);
        }
    }

    /// <summary>
    /// The reader of a selected branch: the branch element and its content from the captured block, then the block's end tag, at the input
    /// depths and positions, with the prefixes in scope outside the block resolved by the reader the block came from.
    /// </summary>
    private sealed class AlternateContentBranch : XmlReader, IXmlLineInfo, IXmlNamespaceResolver
    {
        private readonly XmlReader _outer;
        private readonly XmlReader _nested;
        private readonly int _baseDepth;
        private readonly bool _hasLineInfo;
        private readonly AlternateContentCapture _capture;
        private int _ordinal;
        private State _state;
        private bool _detached;

        public AlternateContentBranch(XmlReader outer, XmlReader nested, AlternateContentCapture capture, int branchOrdinal, int level)
        {
            _outer = outer;
            _nested = nested;
            _baseDepth = outer.Depth;
            _hasLineInfo = capture.HasLineInfo;
            _capture = capture;
            _ordinal = branchOrdinal;
            Level = level;
        }

        private enum State
        {
            Ready,
            InBranch,
            AfterBranch,
            OnBlockEnd,
            Done,
        }

        // The number of mc:AlternateContent blocks whose branches are open, this one included.
        public int Level { get; }

        // The reader of the captured text, when that is plain.
        public PlainXmlReader? Plain => _nested as PlainXmlReader;

        // Tells whether the reader is on the element of the branch, whose end tag closes the branch.
        public bool IsOnBranchElement => _nested.NodeType == XmlNodeType.Element && _nested.Depth == 1;

        public override int AttributeCount => _nested.AttributeCount;

        public override string BaseURI => _outer.BaseURI;

        public override bool CanResolveEntity => _nested.CanResolveEntity;

        public override bool CanReadValueChunk => _nested.CanReadValueChunk;

        public override int Depth => _baseDepth + _nested.Depth;

        public override bool EOF => _nested.EOF;

        public override bool HasValue => _nested.HasValue;

        public override bool IsDefault => _nested.IsDefault;

        public override bool IsEmptyElement => _nested.IsEmptyElement;

        public override string LocalName => _nested.LocalName;

        public override string Name => _nested.Name;

        public override string NamespaceURI => _nested.NamespaceURI;

        public override XmlNameTable NameTable => _nested.NameTable;

        public override XmlNodeType NodeType => _nested.NodeType;

        public override string Prefix => _nested.Prefix;

        public override char QuoteChar => _nested.QuoteChar;

        public override ReadState ReadState => _nested.ReadState;

        public override XmlReaderSettings? Settings => _outer.Settings;

        public override string Value => _nested.Value;

        public override string XmlLang => _nested.XmlLang;

        public override XmlSpace XmlSpace => _nested.XmlSpace;

        public int LineNumber => _hasLineInfo ? Position.Line : 0;

        public int LinePosition => _hasLineInfo ? Position.Column : 0;

        private InputPosition Position => _capture.PositionOf(Math.Min(_ordinal, _capture.ElementCount - 1));

        public bool HasLineInfo()
        {
            return _hasLineInfo;
        }

        public override bool Read()
        {
            switch (_state)
            {
                case State.Ready:
                    // On the branch element already.
                    _state = _nested.IsEmptyElement ? State.AfterBranch : State.InBranch;
                    return true;
                case State.InBranch:
                    if (!_nested.Read())
                    {
                        _state = State.Done;
                        return false;
                    }

                    if (_nested.NodeType == XmlNodeType.Element)
                    {
                        _ordinal++;
                    }
                    else if (_nested.NodeType == XmlNodeType.EndElement && _nested.Depth == 1)
                    {
                        _state = State.AfterBranch;
                    }

                    return true;
                case State.AfterBranch:
                    // The other children of the block are skipped with their content, up to the block's end tag.
                    bool read = _nested.Read();
                    while (read && _nested.Depth > 0)
                    {
                        if (_nested.NodeType == XmlNodeType.Element)
                        {
                            _nested.Skip();
                            read = !_nested.EOF;
                        }
                        else
                        {
                            read = _nested.Read();
                        }
                    }

                    _state = read ? State.OnBlockEnd : State.Done;
                    return read;
                default:
                    _state = State.Done;
                    return false;
            }
        }

        // Counts the elements in an element that is passed without reading them.
        public void PassElements(PlainXmlDocument document, int node)
        {
            int end = document.Nodes[node].Partner;
            for (int i = node + 1; i < end; i++)
            {
                _ordinal += document.Nodes[i].Kind == PlainXmlKind.Element ? 1 : 0;
            }
        }

        // Gives the reader the block came from back and releases the captured block.
        public XmlReader Detach()
        {
            _detached = true;
            _nested.Dispose();
            return _outer;
        }

        public override void Close()
        {
            _nested.Close();
            if (!_detached)
            {
                _outer.Close();
            }
        }

        public override string GetAttribute(int i)
        {
            return _nested.GetAttribute(i);
        }

        public override string? GetAttribute(string name)
        {
            return _nested.GetAttribute(name);
        }

        public override string? GetAttribute(string name, string? namespaceURI)
        {
            return _nested.GetAttribute(name, namespaceURI);
        }

        // A prefix that the block does not declare resolves as it did at the block, where the reader it came from still is.
        public override string? LookupNamespace(string prefix)
        {
            return _nested.LookupNamespace(prefix) ?? _outer.LookupNamespace(prefix);
        }

        public IDictionary<string, string> GetNamespacesInScope(XmlNamespaceScope scope)
        {
            return _nested is IXmlNamespaceResolver resolver ? resolver.GetNamespacesInScope(scope) : new Dictionary<string, string>();
        }

        public string? LookupPrefix(string namespaceName)
        {
            return _nested is IXmlNamespaceResolver resolver ? resolver.LookupPrefix(namespaceName) : null;
        }

        public override void MoveToAttribute(int i)
        {
            _nested.MoveToAttribute(i);
        }

        public override bool MoveToAttribute(string name)
        {
            return _nested.MoveToAttribute(name);
        }

        public override bool MoveToAttribute(string name, string? ns)
        {
            return _nested.MoveToAttribute(name, ns);
        }

        public override bool MoveToElement()
        {
            return _nested.MoveToElement();
        }

        public override bool MoveToFirstAttribute()
        {
            return _nested.MoveToFirstAttribute();
        }

        public override bool MoveToNextAttribute()
        {
            return _nested.MoveToNextAttribute();
        }

        public override bool ReadAttributeValue()
        {
            return _nested.ReadAttributeValue();
        }

        public override int ReadValueChunk(char[] buffer, int index, int count)
        {
            return _nested.ReadValueChunk(buffer, index, count);
        }

        public override void ResolveEntity()
        {
            _nested.ResolveEntity();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _nested.Dispose();
                if (!_detached)
                {
                    _outer.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }
}
