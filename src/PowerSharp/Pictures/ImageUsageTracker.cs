// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Pictures;

/// <summary>
/// Every use of an image by the document, in the document order of FR-IMG-040, as it was when the walk ran: the model uses and the uses of preserved content, with the
/// handle each one holds. Instances are immutable; <see cref="ImageUsageTracker.GetUses"/> hands out the same instance for as long as the model does not change.
/// </summary>
internal sealed class ImageUses
{
    /// <summary>Initializes the list.</summary>
    /// <param name="uses">The uses; the list keeps the array.</param>
    /// <param name="version">The version of the presentation when the walk began.</param>
    /// <param name="preservedStamp">The state of the preserved usages that the walk read.</param>
    internal ImageUses((ImageReference Reference, ImageUsage Usage)[] uses, long version, long preservedStamp)
    {
        Items = uses;
        Version = version;
        PreservedStamp = preservedStamp;
    }

    /// <summary>Gets the uses in document order. A handle that no image of the collection answers to (a stale handle) is still listed here; the collection leaves it out.</summary>
    internal (ImageReference Reference, ImageUsage Usage)[] Items { get; }

    /// <summary>Gets the version of the presentation when the walk began.</summary>
    internal long Version { get; }

    /// <summary>Gets the state of the preserved usages that the walk read (<see cref="ImageUsageTracker"/>).</summary>
    internal long PreservedStamp { get; }
}

/// <summary>
/// Finds and keeps the uses of images (FR-IMG-040, FR-IMG-047): the walk over the document that lists them in the order of FR-IMG-040, and the registry of the uses by
/// preserved content that the readers record because the model does not understand that content.
/// </summary>
/// <remarks>
/// <para>
/// <b>No stored list of model uses.</b> The model uses are found by walking the document, so an insert, a delete, a move or a clone of a slide, a shape, a table or a group,
/// and an undo, a redo or a rollback of any of them, change the answer without telling anybody: those operations write fields back without a hook, and a list that was
/// kept in step with them would go stale at the first path that forgot to call it. The walk is cached instead, for the version of the presentation, the way the effective-value
/// cache is (FR-ARC-031): every mutation increments the version, so the next read walks again, and a read of an unchanged deck, such as the usages of each of 500 images
/// one after the other, walks once. While a change batch is open the version does not move, so nothing is cached then.
/// </para>
/// <para>
/// <b>Preserved uses</b> are the one stored state, because only the reader that met the preserved content knows what it refers to. A use belongs to a node and a
/// relationship identifier and counts while the node belongs to the presentation: removing the node stops the use, and putting it back (an undo) restores it without a hook.
/// A node that is cloned does not take the use along by itself: whoever clones it calls <see cref="ImageCollection.CopyPreservedUsages"/> (FR-IMG-047).
/// </para>
/// <para>
/// <b>Order</b> is the one of FR-IMG-040: the slides in show order, the layouts (the layouts of the first master, then those of the next), the masters, the notes slides,
/// the notes master and the handout master; on a page its background, then its shapes depth-first in drawing order (a group before its content). The uses of preserved content
/// stand at the node that keeps the content (a page, its background, its shape tree, a shape, a table or a cell), after the model uses of that node, so an image that only
/// preserved content uses has its place in the document and not at the end. Preserved content of a node that the walk does not reach (a theme, a node outside the pages) follows
/// in the order it was recorded. The order depends on the document alone, so it is the same for every order in which the document was built, and after a save and a load.
/// </para>
/// <para>
/// The notes slides are those of the slides of the presentation; the notes of a removed slide leave with it.
/// </para>
/// </remarks>
internal sealed class ImageUsageTracker
{
    // The key of what PageMemo keeps for Walk.
    private static readonly object s_usesOfPage = new();

    private readonly Presentation _presentation;
    private readonly Lock _gate = new();

    // The preserved uses by node, and the nodes in the order of their first use. Guarded by _gate; the stamp changes whenever the content does.
    private readonly Dictionary<ModelNode, List<PreservedUsage>> _preserved = new(ReferenceEqualityComparer.Instance);
    private readonly List<ModelNode> _owners = [];
    private long _preservedStamp;

    private ImageUses? _cached;
    private int _walks;

    /// <summary>Initializes the tracker of a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    internal ImageUsageTracker(Presentation presentation)
    {
        _presentation = presentation;
    }

    /// <summary>Gets the number of walks over the document so far, for tests that check that a read of an unchanged deck walks once.</summary>
    internal int WalkCount => Volatile.Read(ref _walks);

    /// <summary>
    /// Gets every use of an image by the document in document order: the cached list when the document has not changed since it was made, otherwise a new walk. The list
    /// is always current, also inside a change batch.
    /// </summary>
    /// <returns>The uses. The same instance is returned while nothing changes.</returns>
    internal ImageUses GetUses()
    {
        PresentationVersion stamp = _presentation.VersionStamp;
        bool batching = stamp.InBatch;

        // The version is read before the walk: a list is never stamped with a version newer than the model it read.
        long version = stamp.Current;
        ImageUses? cached = Volatile.Read(ref _cached);
        long preservedStamp;
        lock (_gate)
        {
            preservedStamp = _preservedStamp;
        }

        if (!batching && cached is not null && cached.Version == version && cached.PreservedStamp == preservedStamp)
        {
            return cached;
        }

        PreservedView view = TakePreservedView();
        ImageUses made = Walk(version, view);
        if (!batching)
        {
            Volatile.Write(ref _cached, made);
        }

        return made;
    }

    /// <summary>Gets what <see cref="GetUses"/> gives without keeping a new walk, for readers that must leave the presentation as it is.</summary>
    /// <returns>The uses.</returns>
    internal ImageUses ReadUses()
    {
        PresentationVersion stamp = _presentation.VersionStamp;
        long version = stamp.Current;
        PreservedView view = TakePreservedView();
        ImageUses? cached = Volatile.Read(ref _cached);
        return !stamp.InBatch && cached is not null && cached.Version == version && cached.PreservedStamp == view.Stamp ? cached : Walk(version, view);
    }

    /// <summary>Records that preserved content of a node refers to an image through a relationship; recording the same use again changes nothing.</summary>
    /// <param name="image">The handle of the image.</param>
    /// <param name="owner">The node that keeps the preserved content.</param>
    /// <param name="relationshipId">The relationship identifier in the preserved content.</param>
    internal void AddPreserved(ImageReference image, ModelNode owner, string relationshipId)
    {
        var usage = new PreservedUsage(owner, relationshipId, image);
        lock (_gate)
        {
            if (AddLocked(usage))
            {
                _preservedStamp++;
            }
        }
    }

    /// <summary>Gets the image that preserved content of a node refers to now.</summary>
    /// <param name="owner">The node that keeps the preserved content.</param>
    /// <param name="relationshipId">The relationship identifier in the preserved content.</param>
    /// <param name="read">The image that the relationship led to when the content was read.</param>
    /// <returns>The recorded image, which a replacement may have changed; <paramref name="read"/> when no use is recorded.</returns>
    internal ImageReference GetPreserved(ModelNode owner, string relationshipId, ImageReference read)
    {
        lock (_gate)
        {
            if (_preserved.TryGetValue(owner, out List<PreservedUsage>? usages))
            {
                foreach (PreservedUsage usage in usages)
                {
                    if (string.Equals(usage.RelationshipId, relationshipId, StringComparison.Ordinal))
                    {
                        return usage.Image;
                    }
                }
            }
        }

        return read;
    }

    /// <summary>Makes the preserved content of a node refer to another image wherever it referred to <paramref name="old"/>.</summary>
    /// <param name="owner">The node that keeps the preserved content.</param>
    /// <param name="old">The handle that is replaced.</param>
    /// <param name="replacement">The handle to use instead.</param>
    internal void RetargetPreserved(ModelNode owner, ImageReference old, ImageReference replacement)
    {
        lock (_gate)
        {
            if (!_preserved.TryGetValue(owner, out List<PreservedUsage>? usages))
            {
                return;
            }

            var next = new List<PreservedUsage>(usages.Count);
            foreach (PreservedUsage usage in usages)
            {
                PreservedUsage moved = usage.Image == old ? usage with { Image = replacement } : usage;
                if (!next.Contains(moved))
                {
                    next.Add(moved);
                }
            }

            _preserved[owner] = next;
            _preservedStamp++;
        }
    }

    /// <summary>Records the preserved uses of a node for a clone of it: the clone refers to the same images through the same relationships.</summary>
    /// <param name="source">The node whose uses are copied.</param>
    /// <param name="clone">The node that receives them.</param>
    /// <returns>The number of uses the clone has now that it did not have before.</returns>
    internal int CopyPreserved(ModelNode source, ModelNode clone)
    {
        if (ReferenceEquals(source, clone))
        {
            return 0;
        }

        lock (_gate)
        {
            if (!_preserved.TryGetValue(source, out List<PreservedUsage>? usages))
            {
                return 0;
            }

            int added = 0;
            foreach (PreservedUsage usage in usages.ToArray())
            {
                if (AddLocked(usage with { Owner = clone }))
                {
                    added++;
                }
            }

            if (added > 0)
            {
                _preservedStamp++;
            }

            return added;
        }
    }

    /// <summary>
    /// Tells whether the writer of a node follows a retargeted use of preserved content: it asks <see cref="ImageCollection.GetPreservedImage"/> for the image that a relationship of the
    /// node leads to. Picture frames, shapes, connectors and run properties do, through the writers of the blip of their fill. Any other node writes its preserved content as it was read.
    /// </summary>
    /// <param name="owner">The node that keeps the preserved content.</param>
    /// <returns><see langword="true"/> when <c>ReplaceEverywhere</c> may retarget the use.</returns>
    internal static bool CanRetarget(ModelNode owner)
    {
        return owner is PictureFrame or AutoShape or Connector or RunProperties;
    }

    /// <summary>Gets the fill of a shape's formatting, without creating the formatting object.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The fill, or <see langword="null"/> when the shape has none or has no formatting that can hold one.</returns>
    internal static Fill? GetFormatFill(Shape shape)
    {
        return shape switch
        {
            PictureFrame picture => picture.FormatOrNull?.Fill,
            AutoShape autoShape => autoShape.FormatOrNull?.Fill,
            Connector connector => connector.FormatOrNull?.Fill,
            GroupShape group => group.FormatOrNull?.Fill,
            ZoomFrame zoom => zoom.FormatOrNull?.Fill,
            _ => null,
        };
    }

    /// <summary>Gets the effects of a shape's formatting, whose fill overlay or graph can hold images, without creating the formatting object.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The effects, or <see langword="null"/> when the shape has none or has no formatting that can hold them.</returns>
    internal static EffectProperties? GetFormatEffects(Shape shape)
    {
        return shape switch
        {
            PictureFrame picture => picture.FormatOrNull?.Effects,
            AutoShape autoShape => autoShape.FormatOrNull?.Effects,
            Connector connector => connector.FormatOrNull?.Effects,
            GroupShape group => group.FormatOrNull?.Effects,
            ZoomFrame zoom => zoom.FormatOrNull?.Effects,
            _ => null,
        };
    }

    // The pages in the order of FR-IMG-040. The notes slides, which their slides own, come between the masters and the notes master. The inventory of external
    // resources (T05.16.01) lists in the same order, so that a link and an image of one page come out in one sequence.
    internal static IEnumerable<SlideBase> EnumeratePages(Presentation presentation)
    {
        foreach (Slide slide in presentation.Slides)
        {
            yield return slide;
        }

        foreach (SlideLayout layout in presentation.Layouts)
        {
            yield return layout;
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            yield return master;
        }

        foreach (Slide slide in presentation.Slides)
        {
            if (slide.Notes is { } notes)
            {
                yield return notes;
            }
        }

        if (presentation.NotesMaster is { } notesMaster)
        {
            yield return notesMaster;
        }

        if (presentation.HandoutMaster is { } handoutMaster)
        {
            yield return handoutMaster;
        }
    }

    private bool AddLocked(PreservedUsage usage)
    {
        if (!_preserved.TryGetValue(usage.Owner, out List<PreservedUsage>? usages))
        {
            usages = [];
            _preserved.Add(usage.Owner, usages);
            _owners.Add(usage.Owner);
        }

        if (usages.Contains(usage))
        {
            return false;
        }

        usages.Add(usage);
        return true;
    }

    // A copy of the registry that the walk reads without a lock.
    private PreservedView TakePreservedView()
    {
        lock (_gate)
        {
            var byOwner = new Dictionary<ModelNode, PreservedUsage[]>(_owners.Count, ReferenceEqualityComparer.Instance);
            foreach (ModelNode owner in _owners)
            {
                byOwner.Add(owner, [.. _preserved[owner]]);
            }

            return new PreservedView(byOwner, [.. _owners], _preservedStamp);
        }
    }

    private ImageUses Walk(long version, PreservedView preserved)
    {
        _ = Interlocked.Increment(ref _walks);
        var uses = new List<(ImageReference Reference, ImageUsage Usage)>();
        bool any = preserved.Owners.Length > 0;
        var emitted = new HashSet<ModelNode>(ReferenceEqualityComparer.Instance);
        var memo = PageMemo.For(_presentation);
        foreach (SlideBase page in EnumeratePages(_presentation))
        {
            if (any)
            {
                WalkPage(page);
                continue;
            }

            // Without preserved uses, which are not part of the page, the uses of a page stay the same until it changes.
            List<(ImageReference Reference, ImageUsage Usage)> all = uses;
            all.AddRange(memo.Get(page, s_usesOfPage, page =>
            {
                uses = [];
                WalkPage(page);
                return uses.ToArray();
            }));
            uses = all;
        }

        CollectText(_presentation.DefaultTextStyle);

        // Nodes the walk did not reach, in the order they were recorded; they count while they belong to the presentation.
        foreach (ModelNode owner in preserved.Owners)
        {
            if (!emitted.Contains(owner) && ReferenceEquals(owner.Presentation, _presentation))
            {
                Emit(owner);
            }
        }

        return new ImageUses([.. uses], version, preserved.Stamp);

        void WalkPage(SlideBase page)
        {
            if (page.BackgroundOrNull?.Properties is { } background)
            {
                ImageHandles.Collect(background.Fill, page, ImageUsageKind.Background, uses);
                ImageHandles.Collect(background.Effects, page, ImageUsageKind.Background, uses);
            }

            CollectText(page);
            AddPreserved(page);
            AddPreserved(page.BackgroundOrNull);
            AddPreserved(page.Shapes);
            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape is PictureFrame frame)
                {
                    ImageHandles.Collect(frame.Fill, frame, ImageUsageKind.Picture, uses);
                }

                ImageHandles.Collect(GetFormatFill(shape), shape, ImageUsageKind.ShapeFill, uses);
                ImageHandles.Collect(GetFormatEffects(shape), shape, ImageUsageKind.ShapeFill, uses);
                CollectText(shape);
                if (shape is IPreviewImageOwner preview)
                {
                    ImageHandles.Collect(preview.PreviewImage, shape, ImageUsageKind.Picture, uses);
                }

                if (shape is ChartFrame chart)
                {
                    CollectChart(chart);
                }

                if (shape is SummaryZoomFrame summary)
                {
                    foreach (SummaryZoomItem item in summary.Items)
                    {
                        ImageHandles.Collect(item.Image, item, ImageUsageKind.Picture, uses);
                        AddPreserved(item);
                    }
                }

                if (shape is Table table)
                {
                    ImageHandles.Collect(table.Background, table, ImageUsageKind.ShapeFill, uses);
                    ImageHandles.Collect(table.Effects, table, ImageUsageKind.ShapeFill, uses);
                    AddPreserved(table);

                    foreach (TableRow row in table.Rows)
                    {
                        foreach (TableCell cell in row.Cells)
                        {
                            ImageHandles.Collect(cell.FormatOrNull?.Fill, cell, ImageUsageKind.ShapeFill, uses);
                            CollectText(cell);
                            AddPreserved(cell);
                        }
                    }
                }
                else
                {
                    AddPreserved(shape);
                }
            }

            if (page is Slide { ControlsOrNull: { } controls })
            {
                foreach (ActiveXControl control in controls)
                {
                    ImageHandles.Collect(control.Fallback, control, ImageUsageKind.Picture, uses);
                    AddPreserved(control);
                }
            }
        }

        // The images that a chart part of a file showed when it was read are preserved uses of the frame, which keeps the part; they are not counted twice.
        void CollectChart(ChartFrame frame)
        {
            int first = uses.Count;
            ChartImages.Collect(frame, uses);
            if (any && uses.Count > first && preserved.ByOwner.TryGetValue(frame, out PreservedUsage[]? kept))
            {
                for (int i = uses.Count - 1; i >= first; i--)
                {
                    ImageReference image = uses[i].Reference;
                    if (Array.Exists(kept, usage => usage.Image == image))
                    {
                        uses.RemoveAt(i);
                    }
                }
            }
        }

        void AddPreserved(ModelNode? node)
        {
            if (any && node is not null && preserved.ByOwner.ContainsKey(node))
            {
                Emit(node);
            }
        }

        // The images of the text that a node holds: one use for each picture bullet, with the preserved uses inside its blip right after it, and then those of the runs.
        void CollectText(ModelNode host)
        {
            foreach ((ParagraphProperties owner, ImageReference image) in BulletImages.OfHost(host))
            {
                uses.Add((image, new ImageUsage(host, ImageUsageKind.PictureBullet, ImageUsageRole.Image)));
                AddPreserved(owner);
            }

            foreach (RunProperties run in RunImages.OfHost(host))
            {
                RunImages.Visit(run, fill => ImageHandles.Collect(fill, host, ImageUsageKind.TextFill, uses), effects => ImageHandles.Collect(effects, host, ImageUsageKind.TextFill, uses));
                AddPreserved(run);
            }
        }

        void Emit(ModelNode node)
        {
            if (emitted.Add(node))
            {
                foreach (PreservedUsage usage in preserved.ByOwner[node])
                {
                    uses.Add((usage.Image, new ImageUsage(node, ImageUsageKind.Preserved, ImageUsageRole.Image, usage.RelationshipId)));
                }
            }
        }
    }

    // The handle is compared last, because comparing it can read an image.
    /// <summary>Lists the preserved uses of a node, for whoever copies the node into another presentation.</summary>
    /// <param name="owner">The node.</param>
    /// <returns>The relationship identifiers and their images, in the order they were recorded.</returns>
    internal (string RelationshipId, ImageReference Image)[] PreservedOf(ModelNode owner)
    {
        lock (_gate)
        {
            return _preserved.TryGetValue(owner, out List<PreservedUsage>? usages) ? [.. usages.Select(static usage => (usage.RelationshipId, usage.Image))] : [];
        }
    }

    private sealed record PreservedUsage(ModelNode Owner, string RelationshipId, ImageReference Image);

    private sealed record PreservedView(Dictionary<ModelNode, PreservedUsage[]> ByOwner, ModelNode[] Owners, long Stamp);
}
