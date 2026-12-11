// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
