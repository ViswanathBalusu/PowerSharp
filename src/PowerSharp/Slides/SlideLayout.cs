// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>A slide layout (<c>p:sldLayout</c>, spec 07 section 4.3). Every layout belongs to one slide master.</summary>
/// <remarks>
/// New layouts take their IDs from the ID space they share with masters (FR-DOM-042, T07.01.03). The layout-specific members
/// of spec 07 section 3.4 are added by later tasks: <c>MoveToMaster</c> (T07.10.05), header and footer flags (T07.06.04), placeholders and dependent slides (E07)
/// and the theme override (chapter 08).
/// </remarks>
public sealed partial class SlideLayout : SlideBase
{
    private SlideLayoutType _layoutType = SlideLayoutType.Custom;
    private string? _unknownLayoutTypeToken;
    private string? _matchingName;
    private bool _preserve;
    private bool _userDrawn;
    private bool _showMasterShapes = true;
    private bool _showMasterPlaceholderAnimations = true;

    /// <summary>Initializes a detached layout that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the layout is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal SlideLayout(Presentation presentation)
        : base(presentation)
    {
        Guides = new DrawingGuideCollection(this);
    }

    /// <summary>
    /// Gets the slides of the presentation that are based on this layout (FR-DOM-048), in the order of their IDs. The list is made from an index that follows every change, so reading
    /// it does not scan the slides; a later change does not alter a list that was returned.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<Slide> DependentSlides => DependentsIndex.Of(this);

    // What DependentsIndex keeps: the slides that were bound to this layout.
    internal System.Collections.Generic.HashSet<Slide>? DependentCandidates { get; set; }

    /// <summary>Gets <see cref="PageKind.Layout"/>.</summary>
    public override PageKind Kind => PageKind.Layout;

    /// <summary>
    /// Gets the ID of the layout (<c>p:sldLayoutId@id</c>): 2,147,483,648 or more, unique across the masters and layouts of
    /// the presentation and never reused (INV-DOM-2, FR-DOM-042). <see cref="Presentation.FindById"/> finds the layout by it.
    /// </summary>
    public uint Id => PageId;

    /// <summary>
    /// Gets the master the layout belongs to (INV-DOM-1): the master whose <see cref="SlideMaster.Layouts"/> holds it, or
    /// <see langword="null"/> only while the layout is in no master, which a layout of a presentation never is outside
    /// loading and after it was removed.
    /// </summary>
    public SlideMaster? Master => Parent as SlideMaster;

    /// <summary>Gets the drawing guides of the layout (<c>p15:sldGuideLst</c>, FR-DOM-245). Never <see langword="null"/>; the layout owns the collection for its whole life.</summary>
    public DrawingGuideCollection Guides { get; }

    /// <summary>
    /// Gets or sets the type of the layout (<c>p:sldLayout@type</c>, FR-DOM-041); the default is
    /// <see cref="SlideLayoutType.Custom"/>. A file token that is not in the schema is <see cref="SlideLayoutType.Unknown"/>
    /// and <see cref="LayoutTypeToken"/> keeps its spelling. Assigning a type replaces such a token.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is not a member of <see cref="SlideLayoutType"/>, or it is <see cref="SlideLayoutType.Unknown"/> while the
    /// layout has a known type: an unknown type only comes from a file token.
    /// </exception>
    public SlideLayoutType LayoutType
    {
        get => _layoutType;
        set
        {
            if (value == SlideLayoutType.Unknown && _layoutType == SlideLayoutType.Unknown)
            {
                return;
            }

            if ((uint)value > (uint)SlideLayoutType.PictureWithCaption)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "Only the 36 types of the schema can be assigned; an unknown type comes from a file token.");
            }

            if (_layoutType == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _layoutType);
            _layoutType = value;
            ModelProperty.WillSet(this, ref _unknownLayoutTypeToken);
            _unknownLayoutTypeToken = null;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the <c>p:sldLayout@type</c> token of the layout: the schema token of <see cref="LayoutType"/>, for example
    /// <c>title</c> or <c>cust</c>, or the raw token of an unknown type with the spelling the file used.
    /// </summary>
    public string LayoutTypeToken => _layoutType == SlideLayoutType.Unknown
        ? _unknownLayoutTypeToken ?? string.Empty
        : SlideLayoutTypeTokens.ToToken(_layoutType);

    /// <summary>
    /// Gets or sets the matching name of the layout (<c>p:sldLayout@matchingName</c>), the name PowerPoint uses to find the
    /// layout of the same purpose in another master. <see langword="null"/> when the file declares none; an empty string is a
    /// declared, empty name and is kept as such.
    /// </summary>
    public string? MatchingName
    {
        get => _matchingName;
        set
        {
            if (string.Equals(_matchingName, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _matchingName);
            _matchingName = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the layout stays in the presentation when no slide uses it
    /// (<c>p:sldLayout@preserve</c>, default <see langword="false"/>, FR-DOM-055).
    /// </summary>
    public bool Preserve
    {
        get => _preserve;
        set
        {
            if (_preserve == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _preserve);
            _preserve = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the layout was created by a user rather than being a built-in layout of the
    /// editor (<c>p:sldLayout@userDrawn</c>, default <see langword="false"/>, FR-DOM-055).
    /// </summary>
    public bool UserDrawn
    {
        get => _userDrawn;
        set
        {
            if (_userDrawn == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _userDrawn);
            _userDrawn = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the shapes of the master are drawn on the layout and on its slides
    /// (<c>p:sldLayout@showMasterSp</c>, default <see langword="true"/>, FR-DOM-031).
    /// </summary>
    public bool ShowMasterShapes
    {
        get => _showMasterShapes;
        set
        {
            if (_showMasterShapes == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _showMasterShapes);
            _showMasterShapes = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the animations of the master's placeholders run on the layout
    /// (<c>p:sldLayout@showMasterPhAnim</c>, default <see langword="true"/>, FR-DOM-031).
    /// </summary>
    public bool ShowMasterPlaceholderAnimations
    {
        get => _showMasterPlaceholderAnimations;
        set
        {
            if (_showMasterPlaceholderAnimations == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _showMasterPlaceholderAnimations);
            _showMasterPlaceholderAnimations = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Sets the type from the <c>p:sldLayout@type</c> attribute of a file: a schema token selects its member, any other spelling
    /// (including a different case) becomes <see cref="SlideLayoutType.Unknown"/> and is kept in <see cref="LayoutTypeToken"/>.
    /// </summary>
    /// <param name="token">The attribute value, which may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetLayoutTypeFromToken(string token)
    {
        SlideLayoutType type = SlideLayoutTypeTokens.Parse(token);
        string? raw = type == SlideLayoutType.Unknown ? token : null;
        if (_layoutType == type && string.Equals(_unknownLayoutTypeToken, raw, StringComparison.Ordinal))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _layoutType);
        _layoutType = type;
        ModelProperty.WillSet(this, ref _unknownLayoutTypeToken);
        _unknownLayoutTypeToken = raw;
        OnChanged(ChangeKind.Property);
    }
}
