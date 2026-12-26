// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;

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

    // A longer part grows its buffer as it is written, and is searched by a parser.
    private const int MaxExpectedLength = 1 << 24;

    // The parts that Rewrite replaced, as they were: a clone copies what its original had, not what it has now.
    private readonly Dictionary<PartName, PartDraft> _originals = [];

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
            IsMedia = part.IsMedia,
        });
        return copy;
    }

    private PartName? FindImported(ImportedPart part)
    {
        foreach (PartDraft draft in _drafts.Values)
        {
            if (draft.ImportedContent == part.Id
                && draft.Kind == part.Kind
                && draft.IsMedia == part.IsMedia
                && string.Equals(draft.ContentType, part.ContentType, StringComparison.OrdinalIgnoreCase))
            {
                return draft.Name;
            }
        }

        return null;
    }

    /// <summary>Tells whether a part is in the save.</summary>
    /// <param name="part">The part.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool Contains(PartName part)
    {
        return _drafts.ContainsKey(part);
    }

    /// <summary>Gives new parts of one object names with the same number.</summary>
    /// <param name="kinds">The kinds of the parts.</param>
    /// <returns>The names.</returns>
    public ImmutableArray<PartName> AllocateNames(ReadOnlySpan<PartKind> kinds)
    {
        return _names.AllocateTogether(kinds);
    }

    /// <summary>Writes a part from the model. Its relationships keep their identifiers; one goes when the XML that is replaced named it and the new XML does not.</summary>
    /// <param name="context">The context that the XML is searched in.</param>
    /// <param name="part">The part, which is in the save.</param>
    /// <param name="write">Writes the XML and adds the relationships it needs.</param>
    public void Rewrite(PptxReadContext context, PartName part, Action<Stream, RelationshipCollection> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        PartDraft draft = _drafts[part];
        _ = _originals.TryAdd(part, draft);
        RelationshipCollection relationships = PptxPresentationSaver.ToCollection(part, draft.Relationships);
        long? length = draft.Write is null ? _read(draft).Length : null;

        // The new XML is about as long as the one it replaces.
        var output = new MemoryStream((int)Math.Clamp(length ?? 0, 0, MaxExpectedLength));
        write(output, relationships);
        ReadOnlyMemory<byte> content = output.GetBuffer().AsMemory(0, (int)output.Length);
        HashSet<string> unused = [];
        if (draft.Relationships.Length > 0)
        {
            var ids = draft.Relationships.Select(static relationship => relationship.Id).ToHashSet(StringComparer.Ordinal);
            if (!RelationshipUse.AreAllNamed(content.Span, FindQuoted(draft, length, ids)))
            {
                using (Stream before = OpenContent(draft))
                {
                    unused = RelationshipUse.Find(context, before, part.Value, ids, anyAttribute: false, length: length);
                }

                using var after = new MemoryStream(output.GetBuffer(), 0, (int)output.Length, writable: false);
                unused.ExceptWith(RelationshipUse.Find(context, after, part.Value, ids, anyAttribute: true));
            }
        }

        _drafts[part] = new PartDraft(part, draft.Kind, draft.ContentType, [.. relationships.Where(relationship => !unused.Contains(relationship.Id))])
        {
            Source = draft.Source,
            Write = stream => stream.Write(content.Span),
        };
    }

    // The identifiers that the XML of a part can name, all of them when that takes a parser.
    private HashSet<string> FindQuoted(PartDraft draft, long? length, HashSet<string> ids)
    {
        if (length is not (> 0 and <= MaxExpectedLength))
        {
            return ids;
        }

        byte[] buffer = ArrayPool<byte>.Shared.Rent((int)length.Value + 1);
        try
        {
            using Stream content = OpenContent(draft);
            int read = content.ReadAtLeast(buffer, (int)length.Value + 1, throwOnEndOfStream: false);
            return read == length ? RelationshipUse.FindQuoted(buffer.AsSpan(0, read), ids) : ids;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Adds a new part that has relationships.</summary>
    /// <param name="name">The name (<see cref="AllocateNames"/>).</param>
    /// <param name="kind">The kind of the part.</param>
    /// <param name="write">Writes the XML and adds the relationships it needs.</param>
    public void Add(PartName name, PartKind kind, Action<Stream, RelationshipCollection> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        var relationships = new RelationshipCollection(name);
        using var output = new MemoryStream();
        write(output, relationships);
        byte[] content = output.ToArray();
        _drafts.Add(name, new PartDraft(name, kind, PptxPartTable.Get(kind).WriteContentType!, [.. relationships]) { Write = stream => stream.Write(content) });
    }

    /// <summary>Gets what an earlier step of the save wrote into a part, so that a second change starts from it.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The bytes, or <see langword="null"/> when the part has its content of the file.</returns>
    public byte[]? GetWritten(PartName part)
    {
        if (!_drafts.TryGetValue(part, out PartDraft? draft) || draft.Write is not { } write)
        {
            return null;
        }

        using var content = new MemoryStream();
        write(content);
        return content.ToArray();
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

    /// <summary>Adds a part that the presentation does not have yet: the ink of a new shape, a new embedded object or model.</summary>
    /// <param name="kind">The kind of the part.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="extension">The extension of the name, without a dot.</param>
    /// <param name="content">The content.</param>
    /// <param name="stem">The name up to its number, for a kind without a numbered family.</param>
    /// <returns>The name of the part.</returns>
    public PartName Add(PartKind kind, string contentType, string extension, IBlobSource content, string? stem = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        PartName name = AllocateFor(kind, extension, stem);
        _drafts.Add(name, new PartDraft(name, kind, contentType, []) { Blob = content });
        return name;
    }

    /// <summary>Adds a part with content that is in memory.</summary>
    /// <inheritdoc cref="Add(PartKind, string, string, IBlobSource, string?)"/>
    public PartName Add(PartKind kind, string contentType, string extension, ReadOnlyMemory<byte> content, string? stem = null)
    {
        PartName name = AllocateFor(kind, extension, stem);
        _drafts.Add(name, new PartDraft(name, kind, contentType, []) { Write = output => output.Write(content.Span) });
        return name;
    }

    /// <summary>Adds the workbook of a chart. The first one of its kind has no number (SR-CHM-005).</summary>
    /// <param name="family">The family of the workbook.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="content">The bytes.</param>
    /// <returns>The name of the part.</returns>
    public PartName AddChartWorkbook(Charts.ChartPartFamily family, string contentType, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        PartName name = new Charts.ChartPartNaming(_names).Allocate(family);
        _drafts.Add(name, new PartDraft(name, PartKind.EmbeddedPackage, contentType, []) { Write = output => output.Write(content) });
        return name;
    }

    /// <summary>
    /// Gets the one part of a media asset (FR-MED-006): its part of the loaded file, the part that another frame or a sound of a hyperlink added for the same bytes, or a new one. A sound and media with
    /// the same WAVE bytes have one part each (<see cref="PartDraft.IsMedia"/>).
    /// </summary>
    /// <param name="asset">The asset.</param>
    /// <param name="isSound">Whether <c>a:wavAudioFile</c> names the part.</param>
    /// <returns>The name of the part.</returns>
    public PartName AddMedia(MediaAsset asset, bool isSound)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (asset.PartName is { } own && _drafts.TryGetValue(own, out PartDraft? read) && read.IsSourceContent && CanServe(read, isSound))
        {
            return read.Name;
        }

        BlobId id = asset.Data;
        foreach (PartDraft draft in _drafts.Values)
        {
            if (draft.ImportedContent == id && draft.Kind is PartKind.Audio or PartKind.Video or PartKind.MediaFile && CanServe(draft, isSound))
            {
                return draft.Name;
            }
        }

        PartKind kind = asset.Kind == MediaKind.Video ? PartKind.Video : PartKind.Audio;
        PartName name = _names.Allocate(kind, asset.FileExtension is { } extension && extension.All(char.IsAsciiLetterOrDigit) ? extension : null);
        _drafts.Add(name, new PartDraft(name, kind, asset.ContentType, []) { Blob = asset.Home.Blobs.Get(id), ImportedContent = id, IsMedia = !isSound });
        return name;
    }

    // A WAVE part that no p14:media names may be a sound.
    private static bool CanServe(PartDraft draft, bool isSound)
    {
        return isSound ? !draft.IsMedia : draft.IsMedia || !draft.ContentType.Contains("wav", StringComparison.OrdinalIgnoreCase);
    }

    private PartName AllocateFor(PartKind kind, string extension, string? stem)
    {
        return stem is null ? _names.Allocate(kind, extension) : Name(kind, PartName.Parse(stem + "." + extension));
    }

    /// <summary>Gets the relationship of the page that a SmartArt data part names as its drawing.</summary>
    /// <param name="scope">The operation.</param>
    /// <param name="part">The part.</param>
    /// <returns>The identifier, or <see langword="null"/> for another part and for one that names none.</returns>
    public string? GetDrawingLink(OperationScope scope, PartName part)
    {
        if (!_drafts.TryGetValue(part, out PartDraft? draft) || draft.Kind != PartKind.DiagramData)
        {
            return null;
        }

        using Stream content = OpenContent(draft);
        return DiagramDrawingLink.Find(scope, content, part);
    }

    /// <summary>Makes a SmartArt data part name another drawing.</summary>
    /// <param name="scope">The operation.</param>
    /// <param name="part">The part, for which <see cref="GetDrawingLink"/> gave an identifier.</param>
    /// <param name="relationshipId">The relationship of the page to the drawing.</param>
    public void SetDrawingLink(OperationScope scope, PartName part, string relationshipId)
    {
        using Stream content = OpenContent(_drafts[part]);
        _ = SetContent(part, DiagramDrawingLink.Replace(scope, content, part, relationshipId));
    }

    private Stream OpenContent(PartDraft draft)
    {
        if (draft.Write is null)
        {
            return _read(draft).OpenRead();
        }

        var content = new MemoryStream();
        draft.Write(content);
        content.Position = 0;
        return content;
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

        draft = _originals.GetValueOrDefault(part) ?? draft;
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
