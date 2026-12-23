// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.Objects;

namespace PowerSharp;

// The view, slide show, print, photo album and kinsoku settings of the presentation (spec 07 section 3.4, T07.08.01,
// T07.08.03, T07.08.05). The view, show and print settings exist for the whole life of the presentation but are created when
// they are first read: most presentations never touch them, and creating a node that is attached to its owner is not a
// mutation.
public sealed partial class Presentation
{
    private ViewProperties? _viewProperties;
    private SlideShowSettings? _slideShow;
    private PrintSettings? _print;
    private PhotoAlbumSettings? _photoAlbum;
    private KinsokuSettings? _kinsoku;

    // For readers (views): what a settings object that was never made tells is what a new one tells, and reading must not attach one.
    internal ViewProperties ViewPropertiesForReading => Volatile.Read(ref _viewProperties) ?? new ViewProperties();

    internal SlideShowSettings SlideShowForReading => Volatile.Read(ref _slideShow) ?? new SlideShowSettings();

    internal PrintSettings PrintForReading => Volatile.Read(ref _print) ?? new PrintSettings();

    /// <summary>
    /// Gets the view properties: the view the presentation was last in and the settings of each view (FR-DOM-240). Never
    /// <see langword="null"/>; the presentation owns them for its whole life.
    /// </summary>
    public ViewProperties ViewProperties => Volatile.Read(ref _viewProperties) ?? CreateOwned(ref _viewProperties, new ViewProperties());

    /// <summary>
    /// Gets the slide show settings (FR-DOM-260). Never <see langword="null"/>; the presentation owns them for its whole life.
    /// </summary>
    public SlideShowSettings SlideShow => Volatile.Read(ref _slideShow) ?? CreateOwned(ref _slideShow, new SlideShowSettings());

    /// <summary>
    /// Gets the print settings (FR-DOM-266). Never <see langword="null"/>; the presentation owns them for its whole life.
    /// </summary>
    public PrintSettings Print => Volatile.Read(ref _print) ?? CreateOwned(ref _print, new PrintSettings());

    /// <summary>
    /// Gets or sets the photo album settings (<c>p:photoAlbum</c>, FR-DOM-264), or <see langword="null"/> when the
    /// presentation is no photo album. Assigning <see langword="null"/> removes them.
    /// </summary>
    /// <exception cref="System.InvalidOperationException">The settings are owned by another presentation. Nothing changes.</exception>
    public PhotoAlbumSettings? PhotoAlbum
    {
        get => _photoAlbum;
        set => SetSettingsSlot(ref _photoAlbum, value);
    }

    /// <summary>
    /// Gets or sets the kinsoku settings (<c>p:kinsoku</c>, FR-DOM-265), or <see langword="null"/> when the presentation
    /// declares none. Assigning <see langword="null"/> removes them.
    /// </summary>
    /// <exception cref="System.InvalidOperationException">The settings are owned by another presentation. Nothing changes.</exception>
    public KinsokuSettings? Kinsoku
    {
        get => _kinsoku;
        set => SetSettingsSlot(ref _kinsoku, value);
    }

    /// <summary>
    /// Updates the settings that refer to slides after <paramref name="slide"/> was removed from <see cref="Slides"/>: its
    /// entry leaves the collapse list of the outline view (FR-DOM-243), it leaves every custom show (FR-DOM-024) and the
    /// hyperlinks that jump to it become <see cref="Hyperlink.None"/> with <c>PS0703</c> (T07.07.04). A zoom to it stays and is reported (<c>PS1508</c>). The slide collection calls it
    /// for every removal.
    /// </summary>
    /// <param name="slide">The removed slide, now detached.</param>
    internal IReadOnlyList<HyperlinkUse> OnSlideRemoved(Slide slide)
    {
        Volatile.Read(ref _viewProperties)?.Outline?.Remove(slide);
        Volatile.Read(ref _customShows)?.OnSlideRemoved(slide);
        _ = ZoomTargetTracker.OnTargetRemoved(this, slide);
        return HyperlinkTargetTracker.OnSlideRemoved(this, slide);
    }

    // Attaches a new node to the presentation and publishes it; when another thread published first, that node wins and the
    // new one is dropped.
    private TNode CreateOwned<TNode>(ref TNode? slot, TNode created)
        where TNode : ModelNode
    {
        created.AttachTo(this);
        return Interlocked.CompareExchange(ref slot, created, null) ?? created;
    }

    // A single optional node owned by the presentation itself; the counterpart of ModelNode.SetChild for top-level nodes. The
    // new node is checked and attached before the old one is detached, so a refused node leaves the slot as it was.
    private void SetSettingsSlot<TNode>(ref TNode? slot, TNode? value)
        where TNode : ModelNode
    {
        if (ReferenceEquals(slot, value))
        {
            return;
        }

        using var mutation = MutationScope.Begin(_versionStamp);
        if (value is not null)
        {
            value.ThrowIfCannotAttachTo(this);
            value.AttachTo(this);
        }

        TNode? old = slot;
        old?.Detach();
        slot = value;
        if (old is null)
        {
            _versionStamp.Record(ChangeKind.Insert, this, value);
        }
        else if (value is null)
        {
            _versionStamp.Record(ChangeKind.Remove, this, old);
        }
        else
        {
            _versionStamp.Record(ChangeKind.Replace, this, value, previous: old);
        }
    }
}
