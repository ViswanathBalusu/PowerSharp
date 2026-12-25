// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Tags;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>
/// Collects the structure elements of the document while its pages are written and writes the structure tree at the end (spec 27 section 6.11,
/// FR-PDF-330 to FR-PDF-333).
/// </summary>
/// <remarks>
/// The bottom of the stack is the one Document element; a tag with the role Document at the top level of a page is that element. The order of
/// the elements is that of the tags, except that siblings with reading-order indices follow these (FR-DLS-104). An element that got no content
/// is left out unless its presence says something: table cells and rows, list labels and bodies, sections, and elements with a text of their
/// own.
/// </remarks>
internal sealed class PdfStructureBuilder
{
    private readonly PdfStructureElement _root = new(new StructureTag(StructureRole.Document), parent: null, pageIndex: 0);
    private readonly List<PdfStructureElement> _open = [];
    private readonly ParentTreeWriter _parents = new();
    private readonly bool _pdf20;
    private readonly SortedDictionary<int, (int Number, int Page)> _sections = [];
    private bool _isArranged;
    private int _page;
    private double _pageHeight;

    /// <summary>Creates the builder.</summary>
    /// <param name="attributes">Writes the attributes of the elements.</param>
    /// <param name="pdf20">Whether the file is PDF 2.0, whose elements name the namespace of their types.</param>
    public PdfStructureBuilder(StructureAttributeWriter attributes, bool pdf20 = false)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        Attributes = attributes;
        _pdf20 = pdf20;
        _open.Add(_root);
    }

    /// <summary>Gets a value that tells whether the file is PDF 2.0.</summary>
    public bool IsPdf20 => _pdf20;

    /// <summary>Gets the writer of the attributes.</summary>
    public StructureAttributeWriter Attributes { get; }

    /// <summary>Gets the Document element.</summary>
    public PdfStructureElement Root => _root;

    /// <summary>Gets the innermost open element.</summary>
    public PdfStructureElement Current => _open[^1];

    /// <summary>Gets a value that tells whether a tag of the page is open.</summary>
    public bool IsInTag => _open.Count > 1;

    /// <summary>Gets the 0-based index of the page that is being written.</summary>
    public int PageIndex { get; private set; }

    /// <summary>Gets or sets the language of the document, which its elements do not repeat.</summary>
    public string? Language { get; set; }

    /// <summary>Gets the number of structure elements written, with the Document element.</summary>
    public int ElementCount { get; private set; }

    /// <summary>Starts a page.</summary>
    /// <param name="page">The object number of the page.</param>
    /// <param name="pageIndex">Its 0-based index.</param>
    /// <param name="pageHeight">Its height in units of default user space.</param>
    /// <returns>The key for the <c>/StructParents</c> of the page.</returns>
    public int BeginPage(int page, int pageIndex, double pageHeight)
    {
        if (IsInTag)
        {
            throw new InvalidOperationException("A structure element of the page before is still open.");
        }

        _page = page;
        _pageHeight = pageHeight;
        PageIndex = pageIndex;
        return _parents.AddStream();
    }

    /// <summary>Gets the structure type of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The name without the solidus.</returns>
    public string GetTypeName(PdfStructureElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.TypeName ?? (_pdf20 ? StructureNamespaceWriter.GetTypeName(element.Role) : element.Role.ToString());
    }

    /// <summary>Gets the object number of the first element of a page at the top level, for destinations. The page may still be to be written.</summary>
    /// <param name="pageIndex">The 0-based index of the page.</param>
    /// <param name="page">The object number of the page.</param>
    /// <param name="objects">Allocates the number at the first call for the page.</param>
    /// <returns>The object number; a page without an element gets an empty section.</returns>
    public int GetSectionNumber(int pageIndex, int page, PdfObjectWriter objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (!_sections.TryGetValue(pageIndex, out (int Number, int Page) section))
        {
            section = (objects.AllocateObjectNumber(), page);
            _sections.Add(pageIndex, section);
        }

        return section.Number;
    }

    /// <summary>Puts the elements in reading order. The pages must be written.</summary>
    /// <returns>The elements, as <see cref="GetElements()"/> lists them from now on.</returns>
    /// <exception cref="InvalidOperationException">An element is still open.</exception>
    public IEnumerable<PdfStructureElement> Arrange()
    {
        if (IsInTag)
        {
            throw new InvalidOperationException("A structure element is still open at the end of the document.");
        }

        if (!_isArranged)
        {
            _isArranged = true;
            foreach (PdfStructureElement element in GetElements())
            {
                element.OrderKids();
            }
        }

        return GetElements();
    }

    /// <summary>Allocates the key for the <c>/StructParents</c> of a Form XObject whose content has tags.</summary>
    /// <returns>The key.</returns>
    public int AddStream()
    {
        return _parents.AddStream();
    }

    /// <summary>Opens an element in the innermost open one.</summary>
    /// <param name="tag">The role and the attributes.</param>
    /// <param name="elementRef">The ref of the scene element, for messages.</param>
    /// <param name="typeName">A structure type that stands for the one of the role, or <see langword="null"/>.</param>
    public void Open(StructureTag tag, string? elementRef = null, string? typeName = null)
    {
        ArgumentNullException.ThrowIfNull(tag);
        if (tag.Role == StructureRole.Document && !IsInTag)
        {
            // FR-PDF-331: the Document of a page is the one of the file.
            _open.Add(_root);
            return;
        }

        PdfStructureElement parent = Current;
        var element = new PdfStructureElement(tag, parent, PageIndex) { ElementRef = elementRef ?? parent.ElementRef, TypeName = typeName };
        parent.Kids.Add(new StructureKid(element));
        _open.Add(element);
    }

    /// <summary>Gets the last element of the page at the top level, which is its section, or <see langword="null"/> when the page has none.</summary>
    public PdfStructureElement? PageElement => _root.Kids is [.., { Element: { } last }] && last.PageIndex == PageIndex ? last : null;

    /// <summary>Opens a closed element again, for more content.</summary>
    /// <param name="element">A child of the innermost open element.</param>
    public void Reopen(PdfStructureElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Parent != Current)
        {
            throw new InvalidOperationException("Only a child of the open element can be opened again.");
        }

        _open.Add(element);
    }

    /// <summary>Closes the innermost open element.</summary>
    /// <exception cref="InvalidOperationException">No element of the page is open.</exception>
    public void Close()
    {
        if (!IsInTag)
        {
            throw new InvalidOperationException("No structure element is open.");
        }

        PdfStructureElement element = Current;
        _open.RemoveAt(_open.Count - 1);
        if (element != _root && element.Kids.Count == 0 && !KeepsWithoutContent(element.Tag))
        {
            List<StructureKid> siblings = element.Parent!.Kids;
            siblings.RemoveAt(siblings.Count - 1);
        }
    }

    /// <summary>Gives the innermost open element a marked-content sequence.</summary>
    /// <param name="key">The key of the content stream, from <see cref="BeginPage"/> or <see cref="AddStream"/>.</param>
    /// <param name="stream">The object number of the Form XObject that has the sequence, or 0 for the content of the page.</param>
    /// <returns>The MCID, which is unique in the content stream.</returns>
    public int AddContent(int key, int stream = 0)
    {
        PdfStructureElement element = Current;
        int id = _parents.AddContent(key, element);
        AddKid(element, new StructureKid(null, id, _page, stream));
        return id;
    }

    /// <summary>Gives the innermost open element an annotation of the page (FR-PDF-237).</summary>
    /// <param name="annotation">The object number of the annotation.</param>
    /// <returns>The key for the <c>/StructParent</c> of the annotation.</returns>
    public int AddAnnotation(int annotation)
    {
        PdfStructureElement element = Current;
        AddKid(element, new StructureKid(null, Page: _page, Annotation: annotation));
        return _parents.AddObject(element);
    }

    /// <summary>Tells whether an element stays in the tree when it has no content.</summary>
    /// <param name="tag">The tag of the element.</param>
    /// <returns><see langword="true"/> when it stays.</returns>
    public static bool KeepsWithoutContent(StructureTag tag)
    {
        return tag.Role is StructureRole.Sect or StructureRole.Part or StructureRole.TR or StructureRole.TH or StructureRole.TD or StructureRole.LI
                or StructureRole.Lbl or StructureRole.LBody
            || !string.IsNullOrEmpty(tag.AlternateText)
            || !string.IsNullOrEmpty(tag.ActualText);
    }

    /// <summary>Lists the elements in reading order, each before its children.</summary>
    /// <returns>The elements, the Document element first.</returns>
    public IEnumerable<PdfStructureElement> GetElements()
    {
        return GetElements(_root);
    }

    /// <summary>Lists an element and what is in it in reading order, each before its children.</summary>
    /// <param name="first">The element.</param>
    /// <returns>The elements.</returns>
    public static IEnumerable<PdfStructureElement> GetElements(PdfStructureElement first)
    {
        var pending = new Stack<PdfStructureElement>();
        pending.Push(first);
        while (pending.TryPop(out PdfStructureElement? element))
        {
            yield return element;
            for (int i = element.Kids.Count - 1; i >= 0; i--)
            {
                if (element.Kids[i].Element is { } kid)
                {
                    pending.Push(kid);
                }
            }
        }
    }

    /// <summary>Writes the structure tree root, its elements and the parent tree.</summary>
    /// <param name="objects">Allocates the object numbers.</param>
    /// <param name="packer">Writes the objects.</param>
    /// <returns>The object number of the structure tree root.</returns>
    public int Write(PdfObjectWriter objects, ObjectStreamPacker packer)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(packer);
        _ = Arrange();
        NumberSections();
        int treeRoot = objects.AllocateObjectNumber();
        List<PdfStructureElement> elements = [];
        List<KeyValuePair<string, int>> identifiers = [];
        foreach (PdfStructureElement element in GetElements())
        {
            element.Number = element.Number != 0 ? element.Number : objects.AllocateObjectNumber();
            elements.Add(element);
            if (element.Role == StructureRole.Note)
            {
                // ISO 14289-1 section 7.9: every Note has a unique identifier. An FENote needs none, and one does no harm.
                identifiers.Add(new("note-" + (identifiers.Count + 1).ToString(CultureInfo.InvariantCulture), element.Number));
            }
        }

        ElementCount = elements.Count;
        Verify();
        StructureNamespaceWriter? space = _pdf20 ? new StructureNamespaceWriter(objects) : null;
        int note = 0;
        foreach (PdfStructureElement element in elements)
        {
            string? identifier = element.Role == StructureRole.Note ? identifiers[note++].Key : null;
            WriteElement(packer, element, treeRoot, space, identifier);
        }

        space?.WriteDefinition(packer);
        int parentTree = _parents.Write(objects);
        int identifierTree = identifiers.Count == 0 ? 0 : NumberTreeWriter.WriteNameTree(objects, identifiers, static (values, number) => values.WriteReference(number));
        PdfValueWriter values = packer.BeginObject(treeRoot);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("StructTreeRoot"u8);
        values.WriteName("K"u8);
        values.WriteReference(_root.Number);
        values.WriteName("ParentTree"u8);
        values.WriteReference(parentTree);
        values.WriteName("ParentTreeNextKey"u8);
        values.WriteInteger(_parents.NextKey);
        if (identifierTree != 0)
        {
            values.WriteName("IDTree"u8);
            values.WriteReference(identifierTree);
        }

        space?.WriteList(values);
        values.EndDictionary();
        packer.EndObject();
        return treeRoot;
    }

    /// <summary>
    /// Checks that every MCID has exactly one owner, that the tree and the parent tree agree, and that every element with content names its page
    /// (FR-PDF-348).
    /// </summary>
    /// <exception cref="InvalidOperationException">The tree is wrong.</exception>
    [Conditional("DEBUG")]
    internal void Verify()
    {
        _parents.Verify(GetElements());
    }

    // Gives the first element of each page that a destination names the number that the destination has.
    private void NumberSections()
    {
        foreach ((int pageIndex, (int number, int page)) in _sections)
        {
            int at = _root.Kids.FindIndex(kid => kid.Element is { } element && element.PageIndex >= pageIndex);
            if (at < 0 || _root.Kids[at].Element!.PageIndex != pageIndex)
            {
                at = at < 0 ? _root.Kids.Count : at;
                _root.Kids.Insert(at, new StructureKid(new PdfStructureElement(new StructureTag(StructureRole.Sect), _root, pageIndex) { Page = page }));
            }

            _root.Kids[at].Element!.Number = number;
        }
    }

    private void AddKid(PdfStructureElement element, in StructureKid kid)
    {
        element.Kids.Add(kid);
        if (element.Page == 0)
        {
            element.Page = _page;
            element.PageHeight = _pageHeight;
        }
    }

    private void WriteElement(ObjectStreamPacker packer, PdfStructureElement element, int treeRoot, StructureNamespaceWriter? space, string? identifier)
    {
        PdfValueWriter values = packer.BeginObject(element.Number);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("StructElem"u8);
        values.WriteName("S"u8);
        values.WriteName(GetTypeName(element));
        space?.WriteEntry(values);
        values.WriteName("P"u8);
        values.WriteReference(element.Parent?.Number ?? treeRoot);
        if (element.Page != 0)
        {
            values.WriteName("Pg"u8);
            values.WriteReference(element.Page);
        }

        if (identifier is not null)
        {
            values.WriteName("ID"u8);
            values.WriteTextString(identifier);
        }

        if (element.AssociatedFiles.Count > 0)
        {
            values.WriteName("AF"u8);
            values.BeginArray();
            foreach (int file in element.AssociatedFiles)
            {
                values.WriteReference(file);
            }

            values.EndArray();
        }

        Attributes.Write(values, element, Language);
        WriteKids(values, element);
        values.EndDictionary();
        packer.EndObject();
    }

    private static void WriteKids(PdfValueWriter values, PdfStructureElement element)
    {
        List<StructureKid> kids = element.Kids;
        if (kids.Count == 0)
        {
            return;
        }

        values.WriteName("K"u8);
        if (kids.Count > 1)
        {
            values.BeginArray();
        }

        foreach (StructureKid kid in kids)
        {
            WriteKid(values, element, kid);
        }

        if (kids.Count > 1)
        {
            values.EndArray();
        }
    }

    private static void WriteKid(PdfValueWriter values, PdfStructureElement element, in StructureKid kid)
    {
        if (kid.Element is { } child)
        {
            values.WriteReference(child.Number);
            return;
        }

        bool isAnnotation = kid.Annotation != 0;
        if (!isAnnotation && kid.Stream == 0 && kid.Page == element.Page)
        {
            values.WriteInteger(kid.ContentId);
            return;
        }

        // ISO 32000-1 Tables 324 and 325.
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName(isAnnotation ? "OBJR"u8 : "MCR"u8);
        if (kid.Page != element.Page)
        {
            values.WriteName("Pg"u8);
            values.WriteReference(kid.Page);
        }

        if (isAnnotation)
        {
            values.WriteName("Obj"u8);
            values.WriteReference(kid.Annotation);
        }
        else
        {
            if (kid.Stream != 0)
            {
                values.WriteName("Stm"u8);
                values.WriteReference(kid.Stream);
            }

            values.WriteName("MCID"u8);
            values.WriteInteger(kid.ContentId);
        }

        values.EndDictionary();
    }
}
