// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Defaults;
using PowerSharp.SmartArt;

namespace PowerSharp;

/// <summary>
/// The layouts of one slide master in file order (<c>p:sldLayoutIdLst</c>, spec 07 sections 3.4 and 4.3, IR-DOM-002). The
/// master owns every layout in it: a layout's <see cref="ModelNode.Parent"/> and <see cref="SlideLayout.Master"/> are the
/// master.
/// </summary>
/// <remarks>
/// The collection is never <see langword="null"/>. Adding, inserting, moving, finding by type or name, removing and
/// cleaning up layouts are added by T07.10.02 and T07.10.03; the format readers attach the layouts they read through the
/// collection, which indexes them by ID for <see cref="Presentation.FindById"/> while the master is one of the
/// presentation's masters.
/// </remarks>
public sealed class LayoutCollection : ModelCollection<SlideLayout>
{
    private readonly SlideMaster _master;

    /// <summary>Initializes the empty layout collection of <paramref name="master"/>.</summary>
    /// <param name="master">The master that owns the layouts.</param>
    internal LayoutCollection(SlideMaster master)
        : base(master)
    {
        _master = master;
    }

    /// <inheritdoc/>
    /// <summary>
    /// Adds a layout of a type after the last layout of the master (FR-DOM-043). It has the placeholders of the template of the type (spec 07 section 6.12),
    /// each bound to the master by its type, with frames stretched to the slide size. The call is one change.
    /// </summary>
    /// <param name="type">One of the 36 layout types of the schema.</param>
    /// <param name="name">The name of the layout.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is <see cref="SlideLayoutType.Unknown"/> or not a member.</exception>
    public SlideLayout Add(SlideLayoutType type, string name)
    {
        return Insert(Count, type, name);
    }

    /// <summary>Adds a layout like <see cref="Add"/>, at a position among the layouts of the master.</summary>
    /// <param name="index">The position, from 0 to <c>Count</c>.</param>
    /// <param name="type">One of the 36 layout types of the schema.</param>
    /// <param name="name">The name of the layout.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range, or <paramref name="type"/> is <see cref="SlideLayoutType.Unknown"/> or not a member.</exception>
    public SlideLayout Insert(int index, SlideLayoutType type, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        if ((uint)type > (uint)SlideLayoutType.PictureWithCaption)
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Only the 36 types of the schema can be added.");
        }

        Presentation presentation = _master.HomePresentation;
        var layout = new SlideLayout(presentation) { CreationId = presentation.Ids.NewCreationId(), LayoutType = type };
        LayoutTemplates.ApplyTo(layout, type);
        layout.Name = name;
        presentation.PageIds.AssignNewId(layout);
        AttachAt(index, layout);
        return layout;
    }

    /// <summary>
    /// Adds a deep copy of a layout of the presentation after the last layout of the master (FR-DOM-053): shapes, background, settings and content that was kept from a
    /// file, with a new ID and creation ID. The call is one change.
    /// </summary>
    /// <param name="source">A layout of this presentation.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="source"/> is of another presentation, or holds content that cannot be copied yet.</exception>
    public SlideLayout AddClone(SlideLayout source)
    {
        return InsertClone(Count, source);
    }

    /// <summary>Adds a copy like <see cref="AddClone"/>, at a position among the layouts of the master.</summary>
    /// <param name="index">The position, from 0 to <c>Count</c>.</param>
    /// <param name="source">A layout of this presentation.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="source"/> is of another presentation, or holds content that cannot be copied yet.</exception>
    public SlideLayout InsertClone(int index, SlideLayout source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        if (!ReferenceEquals(source.HomePresentation, _master.HomePresentation))
        {
            return _master.HomePresentation.Importer.ImportLayout(source, _master, index);
        }

        SlideLayout copy = PageCloner.Clone(source);
        AttachAt(index, copy);
        SmartArtThemeFonts.OnCopied(source, copy);
        return copy;
    }

    /// <summary>Moves a layout of the master to another position among its layouts; the call is one change.</summary>
    /// <param name="layout">A layout of this master.</param>
    /// <param name="newIndex">The position it ends at, from 0 to <c>Count - 1</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The layout is not one of this master.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newIndex"/> is out of range.</exception>
    public void Move(SlideLayout layout, int newIndex)
    {
        ArgumentNullException.ThrowIfNull(layout);
        int index = IndexOf(layout);
        if (index < 0)
        {
            throw new ArgumentException("The layout is not one of the layouts of this master.", nameof(layout));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(newIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newIndex, Count);
        MoveItem(index, newIndex);
    }

    /// <summary>Finds the first layout of a type (FR-DOM-049).</summary>
    /// <param name="type">The type.</param>
    /// <returns>The layout, or <see langword="null"/> when the master has none of the type.</returns>
    public SlideLayout? FindByType(SlideLayoutType type)
    {
        foreach (SlideLayout layout in this)
        {
            if (layout.LayoutType == type)
            {
                return layout;
            }
        }

        return null;
    }

    /// <summary>Finds the first layout whose name equals a name, ordinally and ignoring case (FR-DOM-049).</summary>
    /// <param name="name">The name.</param>
    /// <returns>The layout, or <see langword="null"/> when the master has none of that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public SlideLayout? FindByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (SlideLayout layout in this)
        {
            if (string.Equals(layout.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return layout;
            }
        }

        return null;
    }

    /// <summary>
    /// Removes a layout (FR-DOM-044). Slides that use it are first bound to <paramref name="reassignTo"/> with
    /// <see cref="Slide.ApplyLayout"/>.
    /// </summary>
    /// <param name="layout">A layout of this master.</param>
    /// <param name="reassignTo">The layout for the slides that use the removed one; another layout of the presentation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The layout is not one of this master, or <paramref name="reassignTo"/> is the removed
    /// layout or belongs to no master of the presentation.</exception>
    /// <exception cref="InvalidOperationException">Slides use the layout and <paramref name="reassignTo"/> is
    /// <see langword="null"/>, or the layout is the only one of its master (INV-DOM-3).</exception>
    public void Remove(SlideLayout layout, SlideLayout? reassignTo = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        int index = IndexOf(layout);
        if (index < 0)
        {
            throw new ArgumentException("The layout is not one of the layouts of this master.", nameof(layout));
        }

        if (reassignTo is not null
            && (ReferenceEquals(reassignTo, layout) || reassignTo.Master is not { } target || !ReferenceEquals(reassignTo.HomePresentation, _master.HomePresentation)
                || !_master.HomePresentation.Masters.Contains(target)))
        {
            throw new ArgumentException("Slides can be reassigned only to another layout of a master of this presentation.", nameof(reassignTo));
        }

        if (Count == 1)
        {
            throw new InvalidOperationException("A master keeps at least one layout. Remove the master instead.");
        }

        Slide[] slides = [.. layout.DependentSlides];
        if (slides.Length > 0 && reassignTo is null)
        {
            throw new InvalidOperationException("Slides use the layout; give reassignTo, the layout they use instead.");
        }

        foreach (Slide slide in slides)
        {
            slide.ApplyLayout(reassignTo!);
        }

        _ = DetachAt(index);
    }

    /// <summary>Removes the layout at a position; see <see cref="Remove"/>. A layout that slides use is not removed.</summary>
    /// <param name="index">The position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not the position of a layout.</exception>
    /// <exception cref="InvalidOperationException">Slides use the layout, or it is the only one of its master.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        Remove(this[index]);
    }

    /// <summary>
    /// Removes the layouts that no slide uses and that are not <see cref="SlideLayout.Preserve">preserved</see>, keeping at least
    /// one layout (FR-DOM-045).
    /// </summary>
    /// <returns>The number of layouts removed.</returns>
    public int RemoveUnused()
    {
        List<SlideLayout> unused = FindUnused();
        foreach (SlideLayout layout in unused)
        {
            _ = DetachItem(layout);
        }

        return unused.Count;
    }

    // What RemoveUnused removes, in order; when every layout would go, the first one stays.
    internal List<SlideLayout> FindUnused()
    {
        var unused = new List<SlideLayout>();
        foreach (SlideLayout layout in this)
        {
            if (!layout.Preserve && layout.DependentSlides.Count == 0)
            {
                unused.Add(layout);
            }
        }

        if (unused.Count > 0 && unused.Count == Count)
        {
            unused.RemoveAt(0);
        }

        return unused;
    }

    private protected override void OnAttaching(SlideLayout item)
    {
        item.ThrowIfFromAnotherPresentation(_master.HomePresentation);
        PageIndex.ThrowIfOutOfRange(item);
        IndexOfMaster()?.ThrowIfCannotAdd(item);
    }

    /// <inheritdoc/>
    private protected override void OnAttached(SlideLayout item)
    {
        IndexOfMaster()?.Add(item);
    }

    /// <inheritdoc/>
    private protected override void OnDetached(SlideLayout item)
    {
        IndexOfMaster()?.Remove(item);
    }

    // The ID index the layouts are kept in: the presentation's while the master is one of its masters, else none. A master
    // that is detached, or attached to the presentation by other means than its masters, has its layouts indexed when (and
    // only if) it joins the masters.
    private PageIndex? IndexOfMaster()
    {
        PageIndex? index = _master.Presentation?.PageIndex;
        return index is not null && index.Contains(_master) ? index : null;
    }
}
