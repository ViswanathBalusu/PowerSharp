// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text;
using PowerSharp.Graphics.Tags;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>
/// One child of a structure element: a child element, a marked-content sequence, or an annotation (ISO 32000-1 section 14.7.4.1).
/// </summary>
/// <param name="Element">The child element, or <see langword="null"/> for the other two kinds.</param>
/// <param name="ContentId">The MCID of a marked-content sequence, or -1.</param>
/// <param name="Page">The object number of the page that has the sequence or the annotation, or 0 for an element.</param>
/// <param name="Stream">The object number of the Form XObject whose content has the sequence, or 0 for the content of the page itself.</param>
/// <param name="Annotation">The object number of an annotation, or 0.</param>
internal readonly record struct StructureKid(PdfStructureElement? Element, int ContentId = -1, int Page = 0, int Stream = 0, int Annotation = 0);

/// <summary>An element of the structure tree while the pages are written (spec 27 section 6.11).</summary>
internal sealed class PdfStructureElement(StructureTag tag, PdfStructureElement? parent, int pageIndex)
{
    /// <summary>Gets the tag, which has the role and the attributes.</summary>
    public StructureTag Tag { get; } = tag;

    /// <summary>Gets the structure type.</summary>
    public StructureRole Role => Tag.Role;

    /// <summary>Gets the parent, or <see langword="null"/> for the Document element.</summary>
    public PdfStructureElement? Parent { get; set; } = parent;

    /// <summary>Gets or sets a structure type that stands for the one of the role, such as <c>Aside</c>, or <see langword="null"/>.</summary>
    public string? TypeName { get; init; }

    /// <summary>Gets the 0-based index of the page whose content opened the element.</summary>
    public int PageIndex { get; } = pageIndex;

    /// <summary>Gets or sets the object numbers of the file specifications of the element for <c>/AF</c> (PDF 2.0).</summary>
    public IReadOnlyList<int> AssociatedFiles { get; set; } = [];

    /// <summary>Gets the children in reading order.</summary>
    public List<StructureKid> Kids { get; } = [];

    /// <summary>Gets or sets the object number, which the tree assigns when it is written.</summary>
    public int Number { get; set; }

    /// <summary>Gets or sets the object number of the page of the first marked content or annotation, or 0.</summary>
    public int Page { get; set; }

    /// <summary>Gets or sets the height of that page in points, which turns page space into default user space.</summary>
    public double PageHeight { get; set; }

    /// <summary>Gets or sets the ref of the scene element that the content belongs to, for messages.</summary>
    public string? ElementRef { get; set; }

    /// <summary>Gets the text of a list label, from which the numbering of its list follows.</summary>
    public StringBuilder? Label { get; } = tag.Role == StructureRole.Lbl ? new StringBuilder() : null;

    /// <summary>Gets the language of the content: that of the nearest tag that has one.</summary>
    public string? Language => Tag.Language ?? Parent?.Language;

    /// <summary>Puts the child elements in the order of their reading-order indices (spec 03 FR-DLS-104). Without indices nothing moves.</summary>
    public void OrderKids()
    {
        List<int> slots = [];
        bool indexed = false;
        for (int i = 0; i < Kids.Count; i++)
        {
            if (Kids[i].Element is { } element)
            {
                slots.Add(i);
                indexed |= element.Tag.ReadingOrder is not null;
            }
        }

        if (!indexed)
        {
            return;
        }

        var tags = new StructureTag[slots.Count];
        var kids = new StructureKid[slots.Count];
        for (int i = 0; i < tags.Length; i++)
        {
            kids[i] = Kids[slots[i]];
            tags[i] = kids[i].Element!.Tag;
        }

        ImmutableArray<int> order = StructureTag.OrderSiblings(tags);
        for (int i = 0; i < order.Length; i++)
        {
            Kids[slots[i]] = kids[order[i]];
        }
    }
}
