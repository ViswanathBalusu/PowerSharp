// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// All layouts of a presentation as one list: the layouts of the first master in their order, then those of the second
/// master and so on (spec 07 section 3.4, IR-DOM-002). It is a live view of <see cref="Presentation.Masters"/> and their
/// <see cref="SlideMaster.Layouts"/>, not a copy: it changes when they change and owns nothing itself.
/// </summary>
/// <remarks>
/// The view is never <see langword="null"/>. Adding and cloning layouts through it (<c>Add</c>, <c>AddClone</c>) are added
/// by T07.10.02 and the cloning tasks of E07. Reading <see cref="Count"/> or the indexer walks the masters, which is cheap
/// because a presentation has few of them. Enumerating the view while a master or layout collection changes throws
/// <see cref="InvalidOperationException"/>.
/// </remarks>
public sealed class PresentationLayouts : IReadOnlyList<SlideLayout>
{
    private readonly MasterCollection _masters;

    /// <summary>Initializes the view over <paramref name="masters"/>.</summary>
    /// <param name="masters">The masters of the presentation.</param>
    internal PresentationLayouts(MasterCollection masters)
    {
        _masters = masters;
    }

    /// <summary>Gets the number of layouts of all masters.</summary>
    public int Count
    {
        get
        {
            int count = 0;
            foreach (SlideMaster master in _masters)
            {
                count += master.Layouts.Count;
            }

            return count;
        }
    }

    /// <summary>Gets the layout at <paramref name="index"/>, counting the layouts of the masters in master order.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public SlideLayout this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            int remaining = index;
            foreach (SlideMaster master in _masters)
            {
                LayoutCollection layouts = master.Layouts;
                if (remaining < layouts.Count)
                {
                    return layouts[remaining];
                }

                remaining -= layouts.Count;
            }

            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not less than the number of layouts.");
        }
    }

    /// <summary>Returns the zero-based position of <paramref name="layout"/> in this view.</summary>
    /// <param name="layout">The layout to find, compared by reference.</param>
    /// <returns>The position, or -1 when the layout does not belong to one of the presentation's masters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    public int IndexOf(SlideLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        int offset = 0;
        foreach (SlideMaster master in _masters)
        {
            LayoutCollection layouts = master.Layouts;
            if (ReferenceEquals(layout.Parent, master))
            {
                int position = layouts.IndexOf(layout);
                return position < 0 ? -1 : offset + position;
            }

            offset += layouts.Count;
        }

        return -1;
    }

    /// <summary>Adds a layout to a master of the presentation (FR-DOM-050), as <see cref="LayoutCollection.Add"/> of that master does.</summary>
    /// <param name="master">A master of the presentation.</param>
    /// <param name="type">One of the 36 layout types of the schema.</param>
    /// <param name="name">The name of the layout.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="master"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="master"/> is not one of the masters of the presentation.</exception>
    public SlideLayout Add(SlideMaster master, SlideLayoutType type, string name)
    {
        ArgumentNullException.ThrowIfNull(master);
        if (!_masters.Contains(master))
        {
            throw new ArgumentException("The master is not one of the masters of the presentation.", nameof(master));
        }

        return master.Layouts.Add(type, name);
    }

    /// <summary>Adds a deep copy of a layout to a master (FR-DOM-050, FR-DOM-053), as <see cref="LayoutCollection.AddClone"/> of that master does.</summary>
    /// <param name="source">A layout of this presentation.</param>
    /// <param name="targetMaster">A master of the presentation, or <see langword="null"/> for the master of <paramref name="source"/>.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The master is not one of the masters of the presentation, or none is given and the layout is on none.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="source"/> is of another presentation, or holds content that cannot be copied yet.</exception>
    public SlideLayout AddClone(SlideLayout source, SlideMaster? targetMaster = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        SlideMaster? master = targetMaster ?? source.Master;
        if (master is null || !_masters.Contains(master))
        {
            throw new ArgumentException("The master is not one of the masters of the presentation.", nameof(targetMaster));
        }

        return master.Layouts.AddClone(source);
    }

    /// <summary>Returns the layouts of all masters in master order, then layout order.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<SlideLayout> GetEnumerator()
    {
        foreach (SlideMaster master in _masters)
        {
            foreach (SlideLayout layout in master.Layouts)
            {
                yield return layout;
            }
        }
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
