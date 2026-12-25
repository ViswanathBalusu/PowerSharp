// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// A changed timing that is written from the XML that it was read from, with other elements in place of those that the model changed (NFR-ANI-002). Only these are made and merged (<see cref="TimingMerge"/>); inside of them a
/// <see cref="TimingXml.Place"/> stands for every node below, so that an edit of one effect does not make thousands of elements.
/// </summary>
internal sealed class TimingPatch : IPageMarkup
{
    private readonly TimingDocument _document;

    // The document of the load, whose list has been given back. It knows the items, and the nodes refer to it.
    private readonly TimingDocument _loaded;
    private readonly Dictionary<int, XElement?> _pieces = [];
    private readonly Dictionary<int, XElement> _places = [];
    private readonly TimingWriter _writer;
    private bool _isSupported = true;

    // The places of the pieces in their order, when what is between them is copied as it is.
    private int[]? _copiedAround;

    private TimingPatch(TimingDocument document, TimingDocument loaded, TimeNode root)
    {
        _document = document;
        _loaded = loaded;
        _writer = new TimingWriter(this, root);
    }

    /// <summary>Makes the patch of a timing.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="payload">The payload that it was read from.</param>
    /// <param name="part">The writer of the part.</param>
    /// <param name="addSound">Gives the relationship of an audio.</param>
    /// <param name="patch">The patch, or <see langword="null"/> when the timing has nothing else than the file.</param>
    /// <returns><see langword="false"/> when the timing or its file has something for which the whole element has to be made (<see cref="TimingWriter.TryWriteChanged"/>).</returns>
    public static bool TryMake(SlideTiming timing, PreservedPayload payload, PptxXmlWriter part, Func<BlobId, string>? addSound, out TimingPatch? patch)
    {
        patch = null;
        if (timing.IsReadOnly || timing.Loaded is not { Requires.Length: 0, Root.Document: { HasNotes: false } loaded } || timing.RootOrNull is not { } root || TimingDocument.TryRead(payload, loaded.TakeSaved(payload)) is not { } document)
        {
            return false;
        }

        var made = new TimingPatch(document, loaded, root);
        bool isMade = document.IsCompact && document.HasOnlyKnownNamespaces && document.Count == loaded.Count && made.TryCompare(timing, root) && made.TryFinish(part, addSound);
        if (isMade && made._pieces.Count > 0)
        {
            patch = made;
        }
        else
        {
            document.Release(isReferredTo: false);
        }

        return isMade;
    }

    /// <summary>Gives the place of a node that the file has, and looks at the node and what is below it.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The place with the element that it stands for as its source, or <see langword="null"/> for a node that is not from the file.</returns>
    public XElement? TryPlace(TimeNode node)
    {
        if (!IsFromFile(node.ReadSource))
        {
            return null;
        }

        Compare(node);
        return PlaceWithSource(node.ReadSource.Index);
    }

    /// <inheritdoc />
    public void WriteTo(XmlWriter writer)
    {
        try
        {
            // A writer that counts or compares the elements has to see each of them.
            if (writer is BranchTrackingXmlWriter { IsCounting: false } && _document.CanCopy(writer))
            {
                _copiedAround = [.. _pieces.Keys.Order()];
            }

            Write(0, writer);
        }
        finally
        {
            _document.ReleaseTo(_loaded);
        }
    }

    private bool TryCompare(SlideTiming timing, ParallelTimeNode root)
    {
        TimingElement element = _document.Root;
        if (!IsFromFile(root.ReadSource) || element.Element(TimingXml.NodeList) is not { } nodes || NextItem(_document.FirstChildOf(nodes.Index)) != root.ReadSource.Index || NextItem(_document.NextOf(root.ReadSource.Index)) >= 0)
        {
            return false;
        }

        Compare(root);
        return _isSupported && !_writer.HasShown && TryCompareBuilds(timing, element.Element(TimingXml.BuildList));
    }

    private bool TryCompareBuilds(SlideTiming timing, TimingElement? list)
    {
        int count = timing.BuildsOrNull?.Count ?? 0;
        if (list is not { } source)
        {
            return count == 0;
        }

        bool isSame = true;
        int next = _document.FirstChildOf(source.Index);
        for (int i = 0; i < count; i++)
        {
            BuildEntry entry = timing.BuildsOrNull![i];
            if (entry is ParagraphBuild { Templates.Count: > 0 })
            {
                // The templates hold nodes of their own.
                return false;
            }

            next = isSame ? NextItem(next) : -1;
            isSame = isSame && IsFromFile(entry.ReadSource) && entry.ReadSource.Index == next;
            next = next < 0 ? next : _document.NextOf(next);
            if (IsFromFile(entry.ReadSource) && _loaded.IsChanged(entry.ReadSource.Index))
            {
                int index = entry.ReadSource.Index;
                if (new TimingElement(_document, index).Element(TimingXml.TemplateList) is not null)
                {
                    return false;
                }

                XElement origin = TreeOf(index, isShallow: false);
                AddPiece(index, _writer.WriteBuild(entry, origin), origin);
            }
        }

        if (!isSame || NextItem(next) >= 0)
        {
            XElement origin = TreeOf(source.Index, isShallow: true);
            var items = new List<XElement>(count);
            foreach (BuildEntry entry in timing.BuildsOrNull ?? (IEnumerable<BuildEntry>)[])
            {
                items.Add(IsFromFile(entry.ReadSource) ? PlaceWithSource(entry.ReadSource.Index) : _writer.WriteBuild(entry, entry.ReadFrom));
            }

            _pieces[source.Index] = TimingMerge.MergeItems(origin, TimingXml.BuildList, items);
        }

        return true;
    }

    // Makes the piece of a node when it is not the one of the file, and looks at the nodes below it.
    private void Compare(TimeNode node)
    {
        int index = node.ReadSource.Index;
        var element = new TimingElement(_document, index);
        TimingElement common = (element.Element(TimingXml.CommonBehavior) ?? element.Element(TimingXml.CommonMedia) ?? element).Element(TimingXml.CommonNode)!.Value;

        // The writer decides for the whole timing which nodes have an ID, and which marks are out of date.
        if (!_isSupported || !node.Timing.HasId || TimingReadContext.Again.Unsigned(common, TimingAttributes.Id) != node.Timing.Id || TimingMaintenance.IsMarkOutOfDate(node, out _))
        {
            _isSupported = false;
            return;
        }

        if (_loaded.IsChanged(index) || !HasItems(common.Element(TimingXml.ChildList), node.ChildrenOrNull) || !HasItems(common.Element(TimingXml.SubNodeList), node.SubNodesOrNull))
        {
            XElement origin = TreeOf(index, isShallow: true);
            AddPiece(index, _writer.WriteNode(node, origin), origin);
            return;
        }

        CompareAll(node.ChildrenOrNull);
        CompareAll(node.SubNodesOrNull);
    }

    private void CompareAll(TimeNodeList? nodes)
    {
        for (int i = 0; i < (nodes?.Count ?? 0); i++)
        {
            Compare(nodes![i]);
        }
    }

    private void AddPiece(int index, XElement piece, XElement origin)
    {
        if (!TimingXml.IsSameMarkup(piece, origin))
        {
            _pieces[index] = piece;
        }
    }

    // Colors and sounds of new nodes get their markup, and an audio its relationship in the order of the document, so that only one part may have some.
    private bool TryFinish(PptxXmlWriter part, Func<BlobId, string>? addSound)
    {
        int withSound = 0;
        foreach (XElement? piece in _pieces.Values)
        {
            if (piece is null)
            {
                continue;
            }

            if (piece.Descendants(TimingXml.BookmarkTarget).Any())
            {
                return false;
            }

            withSound += piece.Descendants(TimingXml.SoundTarget).Any() ? 1 : 0;
        }

        if (withSound > 1)
        {
            return false;
        }

        foreach (XElement? piece in _pieces.Values)
        {
            if (piece is not null)
            {
                TimingWriter.Finish(piece, part, addSound);
                AnimationXml.TrimDeclarations(piece, forPage: true);
            }
        }

        return true;
    }

    private bool IsFromFile(TimingElement source)
    {
        return ReferenceEquals(source.Document, _loaded);
    }

    private bool HasItems(TimingElement? list, TimeNodeList? nodes)
    {
        int next = list is { } source ? _document.FirstChildOf(source.Index) : -1;
        for (int i = 0; i < (nodes?.Count ?? 0); i++)
        {
            next = NextItem(next);
            if (next < 0 || !IsFromFile(nodes![i].ReadSource) || nodes[i].ReadSource.Index != next)
            {
                return false;
            }

            next = _document.NextOf(next);
        }

        return NextItem(next) < 0;
    }

    // The place itself or the next one behind it that the model has an item for.
    private int NextItem(int index)
    {
        while (index >= 0 && !_loaded.IsItem(index))
        {
            index = _document.NextOf(index);
        }

        return index;
    }

    // An element of the file as a tree. In a shallow one places stand for what is in the lists of nodes.
    private XElement TreeOf(int index, bool isShallow)
    {
        XName name = _document.NameOf(index);
        XElement element = _document.ToTree(index, withChildren: false);
        if (_loaded.IsItem(index))
        {
            TimingXml.MarkItem(element);
        }

        bool hasPlaces = isShallow && (name == TimingXml.ChildList || name == TimingXml.SubNodeList || name == TimingXml.BuildList);
        for (int child = _document.FirstChildOf(index); child >= 0; child = _document.NextOf(child))
        {
            element.Add(hasPlaces ? SourceOf(child) : TreeOf(child, isShallow));
        }

        return element;
    }

    // The element of a shallow tree that stands for one of the file.
    private XElement SourceOf(int index)
    {
        if (!_places.TryGetValue(index, out XElement? place))
        {
            place = NewPlace(index);
            _places.Add(index, place);
            if (_loaded.IsItem(index))
            {
                TimingXml.MarkItem(place);
            }
        }

        return place;
    }

    private XElement PlaceWithSource(int index)
    {
        XElement place = NewPlace(index);
        place.AddAnnotation(new TimingSource(SourceOf(index)));
        return place;
    }

    private static XElement NewPlace(int index)
    {
        return new XElement(TimingXml.Place, new XAttribute("n", index.ToString(CultureInfo.InvariantCulture)));
    }

    private void Write(int index, XmlWriter writer)
    {
        if (_pieces.TryGetValue(index, out XElement? piece))
        {
            if (piece is not null)
            {
                Write(piece, writer);
            }

            return;
        }

        if (index > 0 && IsCopied(index, out int from, out int to))
        {
            _document.Copy(from, to, (BranchTrackingXmlWriter)writer);
            return;
        }

        _document.WriteStart(index, writer);
        int child = _document.FirstChildOf(index);
        if (child < 0)
        {
            _document.WriteText(index, writer);
        }

        // Elements without a piece that follow each other are copied together.
        int start = -1;
        int end = -1;
        for (; child >= 0; child = _document.NextOf(child))
        {
            if (IsCopied(child, out from, out to))
            {
                start = start < 0 ? from : start;
                end = to;
                continue;
            }

            CopyRun();
            Write(child, writer);
        }

        CopyRun();
        writer.WriteEndElement();

        void CopyRun()
        {
            if (start >= 0)
            {
                _document.Copy(start, end, (BranchTrackingXmlWriter)writer);
                start = -1;
            }
        }
    }

    // Tells whether an element has no piece in it and may be copied, and where its XML is.
    private bool IsCopied(int index, out int start, out int end)
    {
        start = -1;
        end = -1;
        if (_copiedAround is not { } pieces)
        {
            return false;
        }

        (start, end) = _document.RangeOf(index);
        int next = Array.BinarySearch(pieces, index);
        next = next < 0 ? ~next : next;
        return next == pieces.Length || _document.RangeOf(pieces[next]).Start >= end;
    }

    private void Write(XElement element, XmlWriter writer)
    {
        if (element.Name == TimingXml.Place)
        {
            Write(int.Parse(element.Attribute("n")!.Value, CultureInfo.InvariantCulture), writer);
            return;
        }

        if (!element.Descendants(TimingXml.Place).Any())
        {
            element.WriteTo(writer);
            return;
        }

        writer.WriteStartElement(null, element.Name.LocalName, element.Name.NamespaceName);
        foreach (XAttribute attribute in element.Attributes())
        {
            writer.WriteAttributeString(null, attribute.Name.LocalName, attribute.Name.NamespaceName, attribute.Value);
        }

        foreach (XElement child in element.Elements())
        {
            Write(child, writer);
        }

        writer.WriteEndElement();
    }
}
