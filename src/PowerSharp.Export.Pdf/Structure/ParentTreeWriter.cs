// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>
/// The parent tree of the structure tree (ISO 32000-1 section 14.7.4.4, spec 27 FR-PDF-333): a content stream has an array whose entry n is the
/// element that owns MCID n, and an annotation has its element. The keys are given in the order in which they are asked for.
/// </summary>
internal sealed class ParentTreeWriter
{
    // An array for a content stream, one element for an annotation.
    private readonly List<(List<PdfStructureElement>? Contents, PdfStructureElement? Owner)> _entries = [];

    /// <summary>Gets the next free key, for <c>/ParentTreeNextKey</c>.</summary>
    public int NextKey => _entries.Count;

    /// <summary>Adds a content stream: that of a page or of a Form XObject.</summary>
    /// <returns>Its key, for <c>/StructParents</c>.</returns>
    public int AddStream()
    {
        _entries.Add(([], null));
        return _entries.Count - 1;
    }

    /// <summary>Adds an object that is content as a whole.</summary>
    /// <param name="owner">The element that refers to it.</param>
    /// <returns>Its key, for <c>/StructParent</c>.</returns>
    public int AddObject(PdfStructureElement owner)
    {
        _entries.Add((null, owner));
        return _entries.Count - 1;
    }

    /// <summary>Gives a content stream its next marked-content sequence.</summary>
    /// <param name="key">The key of the content stream.</param>
    /// <param name="owner">The element that the sequence belongs to.</param>
    /// <returns>The MCID.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not that of a content stream.</exception>
    public int AddContent(int key, PdfStructureElement owner)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(key);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(key, _entries.Count);
        List<PdfStructureElement> contents = _entries[key].Contents ?? throw new ArgumentException("The key belongs to an annotation.", nameof(key));
        contents.Add(owner);
        return contents.Count - 1;
    }

    /// <summary>Writes the number tree.</summary>
    /// <param name="objects">Writes the objects; the elements have their object numbers.</param>
    /// <returns>The object number of the tree.</returns>
    public int Write(PdfObjectWriter objects)
    {
        var entries = new List<KeyValuePair<int, (List<PdfStructureElement>? Contents, PdfStructureElement? Owner)>>(_entries.Count);
        for (int key = 0; key < _entries.Count; key++)
        {
            entries.Add(new(key, _entries[key]));
        }

        return NumberTreeWriter.WriteNumberTree(
            objects,
            entries,
            static (values, entry) =>
            {
                if (entry.Owner is { } owner)
                {
                    values.WriteReference(owner.Number);
                    return;
                }

                values.BeginArray();
                foreach (PdfStructureElement element in entry.Contents!)
                {
                    values.WriteReference(element.Number);
                }

                values.EndArray();
            });
    }

    /// <summary>Compares the tree with the elements that refer to the content.</summary>
    /// <param name="elements">Every element of the structure tree.</param>
    /// <exception cref="InvalidOperationException">They do not agree.</exception>
    public void Verify(IEnumerable<PdfStructureElement> elements)
    {
        var seen = new Dictionary<PdfStructureElement, (int Contents, int Objects)>();
        foreach (PdfStructureElement element in elements)
        {
            (int contents, int objects) = (0, 0);
            foreach (StructureKid kid in element.Kids)
            {
                contents += kid.ContentId >= 0 ? 1 : 0;
                objects += kid.Annotation != 0 ? 1 : 0;
            }

            if (contents + objects > 0 && element.Page == 0)
            {
                throw new InvalidOperationException("A structure element with content has no page.");
            }

            seen.Add(element, (contents, objects));
        }

        foreach ((List<PdfStructureElement>? contents, PdfStructureElement? owner) in _entries)
        {
            foreach (PdfStructureElement element in contents ?? [owner!])
            {
                (int Contents, int Objects) left = seen.GetValueOrDefault(element);
                left = contents is null ? left with { Objects = left.Objects - 1 } : left with { Contents = left.Contents - 1 };
                if (left.Contents < 0 || left.Objects < 0)
                {
                    throw new InvalidOperationException("The parent tree names an element that does not have the content.");
                }

                seen[element] = left;
            }
        }

        foreach ((PdfStructureElement element, (int contents, int objects)) in seen)
        {
            if (contents + objects != 0)
            {
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"The parent tree lacks {contents + objects} references of an element of type {element.Role}."));
            }
        }
    }
}
