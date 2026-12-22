// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// What goes into a page object besides the page tree's own keys (spec 27 FR-PDF-012, FR-PDF-036, SR-PDF-003). The optional parts are
/// written only when they are used; there is no <c>/Rotate</c>, no <c>/CropBox</c> and no inheritable attribute.
/// </summary>
/// <param name="Width">The width of the page in points: the display list's <c>PageSize</c>, written as <c>/MediaBox [0 0 W H]</c>.</param>
/// <param name="Height">The height of the page in points.</param>
/// <param name="ContentsObject">The object number of the page's one content stream, written before the page is added.</param>
/// <param name="Resources">The resources the content stream uses; it must not change after the page is added.</param>
/// <param name="Annotations">The object numbers of the page's annotations in structure order, or empty when there are none.</param>
/// <param name="StructParents">The key of the page in the structure tree's parent tree, or <see langword="null"/> when the page is not tagged.</param>
/// <param name="TabOrderFollowsStructure">Whether to write <c>/Tabs /S</c>, which tagged pages with annotations need (FR-PDF-238).</param>
/// <param name="TransparencyGroup">Whether the page uses transparency and so carries <c>/Group &lt;&lt; /S /Transparency /CS /DeviceRGB &gt;&gt;</c> (FR-PDF-098).</param>
/// <param name="TransitionObject">The object number of the page's <c>/Trans</c> dictionary, or 0 when there is none.</param>
/// <param name="AdvanceAfterSeconds">The <c>/Dur</c> value in seconds, or <see langword="null"/> when the slide does not advance on time.</param>
/// <param name="AssociatedFiles">The object numbers of the page's associated file specifications for <c>/AF</c>, or empty when there are none.</param>
/// <param name="UserUnit">The size of one unit of the page in points; 1 leaves <c>/UserUnit</c> out (FR-PDF-013).</param>
internal readonly record struct PdfPageEntry(
    double Width,
    double Height,
    int ContentsObject,
    PdfResourceScope Resources,
    ReadOnlyMemory<int> Annotations = default,
    int? StructParents = null,
    bool TabOrderFollowsStructure = false,
    bool TransparencyGroup = false,
    int TransitionObject = 0,
    double? AdvanceAfterSeconds = null,
    ReadOnlyMemory<int> AssociatedFiles = default,
    double UserUnit = 1);

/// <summary>
/// Builds the page tree of a document while the pages stream out (spec 27 FR-PDF-035, FR-PDF-036, SR-PDF-002): page objects with the
/// required keys only, <c>/Pages</c> nodes of at most <see cref="MaxKids"/> kids with correct <c>/Count</c> values, and the root as object 2.
/// </summary>
/// <remarks>
/// <para>
/// Shape: pages are grouped in order, <see cref="MaxKids"/> to a leaf node, then the nodes of each level are grouped the same way until one
/// node is left, which is the root. All pages are at the same depth, every node but the last of a level is full, and a deck of up to 64
/// pages has the root as its only node. Nodes carry <c>/Type</c>, <c>/Kids</c>, <c>/Count</c> and, except the root, <c>/Parent</c>
/// and nothing else, so nothing is inherited (SR-PDF-002).
/// </para>
/// <para>
/// Streaming: a page names its parent, and for a deck of more than 64 pages the first leaf cannot be the root, but the page count is
/// not known when the first page arrives (the page-count hint of the document description is only a hint). The builder therefore holds the
/// descriptions of the first 64 pages, never their content, and writes them when the 65th page arrives or in <see cref="Finish"/>; from
/// then on a page is written at once. The nodes are written in <see cref="Finish"/>, top-down, at <c>EndDocument</c> right after the last
/// page and before the deferred objects of FR-PDF-040. Object numbers are allocated at first reference: a page's when its destination or
/// the page itself is first asked for through <see cref="GetPageObjectNumber"/>, a node's when the page or node that refers to it is written.
/// </para>
/// <para>
/// Page objects and nodes are not streams, so in a file with object streams they go through the <see cref="ObjectStreamPacker"/> given to
/// the constructor (FR-PDF-027); without one they are top-level objects of the <see cref="PdfObjectWriter"/>.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class PageTreeBuilder
{
    /// <summary>The most kids a <c>/Pages</c> node has (FR-PDF-035).</summary>
    public const int MaxKids = 64;

    /// <summary>The most pages one document has; the limit keeps a wrong page index from allocating without bound.</summary>
    public const int MaxPageCount = 1_000_000;

    private readonly PdfObjectWriter _objects;
    private readonly ObjectStreamPacker? _packer;
    private readonly List<int> _pageNumbers = [];
    private readonly List<PdfPageEntry> _held = [];
    private readonly List<int> _leaves = [];
    private int _added;
    private bool _flushed;
    private bool _finished;

    /// <summary>Creates a builder.</summary>
    /// <param name="objects">The object layer; object 2 is the root of the tree and is written by <see cref="Finish"/>.</param>
    /// <param name="packer">The packer over the same object layer through which page objects and nodes are written, or <see langword="null"/> to write them as top-level objects.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    public PageTreeBuilder(PdfObjectWriter objects, ObjectStreamPacker? packer = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        _objects = objects;
        _packer = packer;
    }

    /// <summary>Gets the number of pages added so far.</summary>
    public int PageCount => _added;

    /// <summary>
    /// Gets the object number of the page at an index, allocating it on the first request, so that a link can name a page that is not
    /// rendered yet. <see cref="AddPage"/> writes the page under this number.
    /// </summary>
    /// <param name="pageIndex">The zero-based index of the page in the document, below <see cref="MaxPageCount"/>.</param>
    /// <returns>The object number.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is negative or not below <see cref="MaxPageCount"/>.</exception>
    /// <exception cref="InvalidOperationException">The tree is finished and the page was never asked for.</exception>
    public int GetPageObjectNumber(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, MaxPageCount);

        if (pageIndex < _pageNumbers.Count && _pageNumbers[pageIndex] != 0)
        {
            return _pageNumbers[pageIndex];
        }

        if (_finished)
        {
            throw new InvalidOperationException("The page tree is finished; page " + pageIndex.ToString(CultureInfo.InvariantCulture) + " cannot be added to it.");
        }

        while (_pageNumbers.Count <= pageIndex)
        {
            _pageNumbers.Add(0);
        }

        int number = _objects.AllocateObjectNumber();
        _pageNumbers[pageIndex] = number;
        return number;
    }

    /// <summary>Adds the next page. The page is written now, or held until it is known whether the root is its parent (see the remarks of the class).</summary>
    /// <param name="page">The description of the page.</param>
    /// <returns>The object number of the page.</returns>
    /// <exception cref="ArgumentException">The page size is not a positive finite number below <see cref="PdfValueWriter.MaxRealMagnitude"/>, the contents object number is below 1, the resource scope is missing, or an object number is below 1.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page limit <see cref="MaxPageCount"/> is reached.</exception>
    /// <exception cref="InvalidOperationException">The tree is finished, or another object is open when a held page is written.</exception>
    public int AddPage(in PdfPageEntry page)
    {
        Validate(page);
        if (_finished)
        {
            throw new InvalidOperationException("The page tree is finished.");
        }

        int index = _added;
        int number = GetPageObjectNumber(index);
        _added++;

        if (!_flushed)
        {
            if (index < MaxKids)
            {
                _held.Add(page);
                return number;
            }

            // The 65th page: the tree has more than one leaf, so the first leaf is not the root.
            int firstLeaf = _objects.AllocateObjectNumber();
            _leaves.Add(firstLeaf);
            for (int held = 0; held < _held.Count; held++)
            {
                WritePage(_pageNumbers[held], firstLeaf, _held[held]);
            }

            _held.Clear();
            _flushed = true;
        }

        int leaf = index / MaxKids;
        if (leaf == _leaves.Count)
        {
            _leaves.Add(_objects.AllocateObjectNumber());
        }

        WritePage(number, _leaves[leaf], page);
        return number;
    }

    /// <summary>
    /// Writes the held pages and every <c>/Pages</c> node, with the root as object 2. Call it once, after the last page and before the deferred
    /// objects. A deck without pages gets a root with no kids.
    /// </summary>
    /// <exception cref="InvalidOperationException">Called twice, another object is open, or a page number was requested for a page that was never added.</exception>
    public void Finish()
    {
        if (_finished)
        {
            throw new InvalidOperationException("The page tree is finished already.");
        }

        if (_pageNumbers.Count != _added)
        {
            throw new InvalidOperationException("Page " + _added.ToString(CultureInfo.InvariantCulture) + " has an object number but was never added.");
        }

        _finished = true;
        if (!_flushed)
        {
            for (int held = 0; held < _held.Count; held++)
            {
                WritePage(_pageNumbers[held], PdfObjectWriter.PageTreeRootObjectNumber, _held[held]);
            }

            _held.Clear();
            WriteNode(PdfObjectWriter.PageTreeRootObjectNumber, parent: 0, _added, CollectionsMarshal.AsSpan(_pageNumbers));
            return;
        }

        WriteNodes();
    }

    // The nodes of a deck with more than 64 pages, from the root down to the leaves. The leaves have their numbers already, because their
    // pages name them as parents; the numbers of the nodes in between are allocated when the node above them is written.
    private void WriteNodes()
    {
        // levelCounts[k] is the number of nodes on level k; level 0 holds the leaves, the last level holds the root alone.
        List<int> levelCounts = [_leaves.Count];
        while (levelCounts[^1] > 1)
        {
            levelCounts.Add((levelCounts[^1] + MaxKids - 1) / MaxKids);
        }

        int[] numbers = [PdfObjectWriter.PageTreeRootObjectNumber];
        int[] parents = [];
        for (int level = levelCounts.Count - 1; level >= 1; level--)
        {
            int[] kidNumbers = level == 1 ? [.. _leaves] : new int[levelCounts[level - 1]];
            long span = PagesPerNode(level);
            for (int node = 0; node < numbers.Length; node++)
            {
                int firstKid = node * MaxKids;
                int kidCount = Math.Min(MaxKids, kidNumbers.Length - firstKid);
                for (int kid = firstKid; kid < firstKid + kidCount; kid++)
                {
                    if (kidNumbers[kid] == 0)
                    {
                        kidNumbers[kid] = _objects.AllocateObjectNumber();
                    }
                }

                WriteNode(numbers[node], level == levelCounts.Count - 1 ? 0 : parents[node / MaxKids], PagesUnder(node, span), kidNumbers.AsSpan(firstKid, kidCount));
            }

            parents = numbers;
            numbers = kidNumbers;
        }

        // Level 0: the leaves, whose kids are pages.
        for (int leaf = 0; leaf < numbers.Length; leaf++)
        {
            int firstKid = leaf * MaxKids;
            WriteNode(numbers[leaf], parents[leaf / MaxKids], PagesUnder(leaf, MaxKids), CollectionsMarshal.AsSpan(_pageNumbers).Slice(firstKid, Math.Min(MaxKids, _added - firstKid)));
        }
    }

    // The number of pages under a node of a level (the leaves are level 0): 64 to the power of level + 1 for a full node.
    private static long PagesPerNode(int level)
    {
        long pages = MaxKids;
        for (int step = 0; step < level; step++)
        {
            pages *= MaxKids;
        }

        return pages;
    }

    private int PagesUnder(int node, long span)
    {
        long first = node * span;
        return (int)Math.Min(span, _added - first);
    }

    private PdfValueWriter BeginObject(int number)
    {
        return _packer is null ? _objects.BeginObject(number) : _packer.BeginObject(number);
    }

    private void EndObject()
    {
        if (_packer is null)
        {
            _objects.EndObject();
        }
        else
        {
            _packer.EndObject();
        }
    }

    private void WriteNode(int number, int parent, int count, ReadOnlySpan<int> kids)
    {
        PdfValueWriter values = BeginObject(number);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Pages"u8);
        if (parent != 0)
        {
            values.WriteName("Parent"u8);
            values.WriteReference(parent);
        }

        values.WriteName("Kids"u8);
        values.BeginArray();
        foreach (int kid in kids)
        {
            values.WriteReference(kid);
        }

        values.EndArray();
        values.WriteName("Count"u8);
        values.WriteInteger(count);
        values.EndDictionary();
        EndObject();
    }

    private void WritePage(int number, int parent, in PdfPageEntry page)
    {
        PdfValueWriter values = BeginObject(number);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Page"u8);
        values.WriteName("Parent"u8);
        values.WriteReference(parent);
        values.WriteName("MediaBox"u8);
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(0);
        values.WriteReal(page.Width);
        values.WriteReal(page.Height);
        values.EndArray();
        if (page.UserUnit != 1)
        {
            // FR-PDF-013: the size of one unit of the page in points.
            values.WriteName("UserUnit"u8);
            values.WriteReal(page.UserUnit);
        }

        values.WriteName("Resources"u8);
        page.Resources.Write(values);
        values.WriteName("Contents"u8);
        values.WriteReference(page.ContentsObject);

        if (!page.Annotations.IsEmpty)
        {
            values.WriteName("Annots"u8);
            values.BeginArray();
            foreach (int annotation in page.Annotations.Span)
            {
                values.WriteReference(annotation);
            }

            values.EndArray();
        }

        if (page.StructParents is { } structParents)
        {
            values.WriteName("StructParents"u8);
            values.WriteInteger(structParents);
        }

        if (page.TabOrderFollowsStructure)
        {
            values.WriteName("Tabs"u8);
            values.WriteName("S"u8);
        }

        if (page.TransparencyGroup)
        {
            values.WriteName("Group"u8);
            values.BeginDictionary();
            values.WriteName("S"u8);
            values.WriteName("Transparency"u8);
            values.WriteName("CS"u8);
            values.WriteName("DeviceRGB"u8);
            values.EndDictionary();
        }

        if (page.TransitionObject != 0)
        {
            values.WriteName("Trans"u8);
            values.WriteReference(page.TransitionObject);
        }

        if (page.AdvanceAfterSeconds is { } advance)
        {
            values.WriteName("Dur"u8);
            values.WriteReal(advance);
        }

        if (!page.AssociatedFiles.IsEmpty)
        {
            values.WriteName("AF"u8);
            values.BeginArray();
            foreach (int file in page.AssociatedFiles.Span)
            {
                values.WriteReference(file);
            }

            values.EndArray();
        }

        values.EndDictionary();
        EndObject();
    }

    private static void Validate(in PdfPageEntry page)
    {
        if (!(page.Width > 0 && page.Width < PdfValueWriter.MaxRealMagnitude && page.Height > 0 && page.Height < PdfValueWriter.MaxRealMagnitude))
        {
            throw new ArgumentException("The page size must be a positive finite number of points.", nameof(page));
        }

        if (!(page.UserUnit > 0 && page.UserUnit < PdfValueWriter.MaxRealMagnitude))
        {
            throw new ArgumentException("The user unit of a page must be a positive finite number.", nameof(page));
        }

        if (page.ContentsObject < 1)
        {
            throw new ArgumentException("A page needs the object number of its content stream.", nameof(page));
        }

        if (page.Resources is null)
        {
            throw new ArgumentException("A page needs a resource scope, which may be empty.", nameof(page));
        }

        if (page.TransitionObject < 0 || page.StructParents is < 0)
        {
            throw new ArgumentException("An object number or structure key of a page is negative.", nameof(page));
        }

        if (page.AdvanceAfterSeconds is { } advance && !(advance >= 0 && advance < PdfValueWriter.MaxRealMagnitude))
        {
            throw new ArgumentException("The advance time of a page must be a finite number of seconds, zero or more.", nameof(page));
        }

        if (HasNumberBelowOne(page.Annotations.Span) || HasNumberBelowOne(page.AssociatedFiles.Span))
        {
            throw new ArgumentException("An object number of a page is below 1.", nameof(page));
        }
    }

    private static bool HasNumberBelowOne(ReadOnlySpan<int> numbers)
    {
        foreach (int number in numbers)
        {
            if (number < 1)
            {
                return true;
            }
        }

        return false;
    }
}
