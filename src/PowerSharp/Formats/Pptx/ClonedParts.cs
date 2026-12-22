// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Gives the clone of a shape its own copy of the parts that belong to one shape (spec 09 section 6.15): charts, SmartArt, embedded objects and controls, with the parts below them. PowerPoint does not open a presentation
/// in which two graphic frames show the same chart part. Images, ink and other parts stay shared.
/// </summary>
internal sealed class ClonedParts
{
    private readonly Dictionary<PartName, PartDraft> _drafts;
    private readonly PartNameAllocator _names;
    private readonly Func<PartDraft, IBlobSource> _read;

    /// <summary>Initializes the copier of one save.</summary>
    /// <param name="drafts">The parts of the save, to which the copies are added.</param>
    /// <param name="names">The names of the save.</param>
    /// <param name="read">Gives the content of a part that has no writer.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public ClonedParts(Dictionary<PartName, PartDraft> drafts, PartNameAllocator names, Func<PartDraft, IBlobSource> read)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(read);
        _drafts = drafts;
        _names = names;
        _read = read;
    }

    /// <summary>Copies a part when it belongs to one shape.</summary>
    /// <param name="part">The part that the original shows.</param>
    /// <returns>The copy, or <paramref name="part"/> itself when it can be shared or is not in the save.</returns>
    public PartName Copy(PartName part)
    {
        return Copy(part, []);
    }

    /// <summary>Adds a part that came with an imported shape, and the parts below it. A part that can be shared, such as a video, is added once for each content.</summary>
    /// <param name="parts">The parts of the import.</param>
    /// <param name="name">The name that the part had.</param>
    /// <param name="done">The parts that the shape has in this save, to which this one is added.</param>
    /// <param name="drawing">The relationship of the page to the drawing of a SmartArt, for its data part.</param>
    /// <returns>The name in this save, or <see langword="null"/> when the import did not bring the part.</returns>
    public PartName? Import(ImportedParts parts, PartName name, Dictionary<PartName, PartName> done, string? drawing = null)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(done);
        if (done.TryGetValue(name, out PartName known))
        {
            return known;
        }

        if (!parts.TryGet(name, out ImportedPart? part))
        {
            return null;
        }

        bool isShared = !BelongsToOneShape(part.Kind) && part.Relationships.IsEmpty;
        if (isShared && FindImported(part) is { } same)
        {
            done.Add(name, same);
            return same;
        }

        PartName copy = Name(part.Kind, name);
        done.Add(name, copy);
        var relationships = new RelationshipCollection(copy);
        foreach (Relationship relationship in part.Relationships)
        {
            if (relationship.TargetMode == TargetMode.External)
            {
                _ = relationships.Add(relationship.Type, relationship.Target, TargetMode.External, relationship.Id);
            }
            else if (relationship.ResolvedTarget is { } target && Import(parts, target, done) is { } below)
            {
                _ = relationships.AddInternal(relationship.Type, below, relationship.Id);
            }
        }

        byte[]? renamed = drawing is null || part.DrawingRelationshipId is null ? null : part.WithDrawing(drawing);
        _drafts.Add(copy, new PartDraft(copy, part.Kind, part.ContentType, [.. relationships])
        {
            Write = renamed is null ? null : output => output.Write(renamed),
            Blob = renamed is null ? part.Content : null,
            ImportedContent = isShared ? part.Id : null,
        });
        return copy;
    }

    private PartName? FindImported(ImportedPart part)
    {
        foreach (PartDraft draft in _drafts.Values)
        {
            if (draft.ImportedContent == part.Id
                && draft.Kind == part.Kind
                && string.Equals(draft.ContentType, part.ContentType, StringComparison.OrdinalIgnoreCase))
            {
                return draft.Name;
            }
        }

        return null;
    }

    /// <summary>Gives a part of the save other content.</summary>
    /// <param name="part">The part, which keeps its relationships and content type.</param>
    /// <param name="content">The content.</param>
    /// <returns><see langword="false"/> when the part is not in the save.</returns>
    public bool SetContent(PartName part, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!_drafts.TryGetValue(part, out PartDraft? draft))
        {
            return false;
        }

        _drafts[part] = new PartDraft(part, draft.Kind, draft.ContentType, draft.Relationships) { Source = draft.Source, Write = output => output.Write(content) };
        return true;
    }

    private PartName Copy(PartName part, Dictionary<PartName, PartName> done)
    {
        if (done.TryGetValue(part, out PartName known))
        {
            return known;
        }

        if (!_drafts.TryGetValue(part, out PartDraft? draft) || !BelongsToOneShape(draft.Kind))
        {
            return part;
        }

        PartName name = Name(draft.Kind, draft.Name);
        done.Add(part, name);
        var relationships = new RelationshipCollection(name);
        foreach (Relationship relationship in draft.Relationships)
        {
            _ = relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target }
                ? relationships.AddInternal(relationship.Type, Copy(target, done), relationship.Id)
                : relationships.Add(relationship.Type, relationship.Target, relationship.TargetMode, relationship.Id);
        }

        _drafts.Add(name, new PartDraft(name, draft.Kind, draft.ContentType, [.. relationships]) { Write = draft.Write, Blob = draft.Write is null ? _read(draft) : null });
        return name;
    }

    private static bool BelongsToOneShape(PartKind kind)
    {
        return kind is PartKind.Chart or PartKind.ChartEx or PartKind.ChartStyle or PartKind.ChartColorStyle or PartKind.ChartUserShapes
            or PartKind.DiagramData or PartKind.DiagramLayout or PartKind.DiagramQuickStyle or PartKind.DiagramColors or PartKind.DiagramDrawing
            or PartKind.OleObject or PartKind.EmbeddedPackage or PartKind.ActiveXControl or PartKind.ActiveXBinary;
    }

    // Embedded objects and controls have no numbered family, so a number is added to the name of the original.
    private PartName Name(PartKind kind, PartName original)
    {
        string value = original.Value;
        string extension = Path.GetExtension(value);
        if (PptxPartTable.Get(kind).Naming == PartNamingFamily.Numbered)
        {
            return _names.Allocate(kind, extension.TrimStart('.'));
        }

        string stem = value[..^extension.Length].TrimEnd("0123456789".ToCharArray());
        for (int number = 1; ; number++)
        {
            var name = PartName.Parse(stem + number.ToString(CultureInfo.InvariantCulture) + extension);
            if (_names.Reserve(name))
            {
                return name;
            }
        }
    }
}