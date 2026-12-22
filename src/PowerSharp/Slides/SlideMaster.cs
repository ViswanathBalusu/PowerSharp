// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp;

/// <summary>
/// A slide master (<c>p:sldMaster</c>, spec 07 section 4.3). It holds the layouts based on it and the theme they share.
/// </summary>
/// <remarks>
/// New masters take their IDs from the ID space they share with layouts (FR-DOM-042, T07.01.03). The master-specific members
/// of spec 07 section 3.4 that are not in this file are in its other parts: header and footer flags (T07.06.04) and the theme and color map (chapter 08);
/// dependent slides are added by a later task of E07.
/// </remarks>
public sealed partial class SlideMaster : SlideBase
{
    private bool _preserve;

    /// <summary>Initializes a detached master that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the master is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal SlideMaster(Presentation presentation)
        : base(presentation)
    {
        Layouts = new LayoutCollection(this);
        Guides = new DrawingGuideCollection(this);
        TextStyles = Adopt(new MasterTextStyles());
    }

    /// <summary>
    /// Gets the slides of the presentation that are based on a layout of this master (FR-DOM-048), in the order of their IDs. Reading it looks at the layouts of the master, not at
    /// the slides of the presentation.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<Slide> DependentSlides => DependentsIndex.Of(this);

    /// <summary>Gets <see cref="PageKind.Master"/>.</summary>
    public override PageKind Kind => PageKind.Master;

    /// <summary>
    /// Gets the ID of the master (<c>p:sldMasterId@id</c>): 2,147,483,648 or more, unique across the masters and layouts of
    /// the presentation and never reused (INV-DOM-2, FR-DOM-042). <see cref="Presentation.FindById"/> finds the master by it.
    /// </summary>
    public uint Id => PageId;

    /// <summary>Gets the layouts based on this master, in file order. Never <see langword="null"/>.</summary>
    public LayoutCollection Layouts { get; }

    /// <summary>Gets the drawing guides of the master (<c>p15:sldGuideLst</c>, FR-DOM-245). Never <see langword="null"/>; the master owns the collection for its whole life.</summary>
    public DrawingGuideCollection Guides { get; }

    /// <summary>
    /// Gets the text styles of the master (<c>p:txStyles</c>, spec 11 FR-TXT-111): the text formatting that placeholders of the slides, layouts and the master take when neither they nor their
    /// layout and master placeholders declare it. Never <see langword="null"/>; the master owns the styles for its whole life, and a style that the file does not hold declares nothing.
    /// </summary>
    public MasterTextStyles TextStyles { get; }

    /// <summary>Gets the list style of titles (<c>p:titleStyle</c>, FR-DOM-040), which is <see cref="MasterTextStyles.Title"/> of <see cref="TextStyles"/>.</summary>
    public ListStyle TitleStyle => TextStyles.Title;

    /// <summary>Gets the list style of bodies (<c>p:bodyStyle</c>, FR-DOM-040), which is <see cref="MasterTextStyles.Body"/> of <see cref="TextStyles"/>.</summary>
    public ListStyle BodyStyle => TextStyles.Body;

    /// <summary>Gets the list style of other text (<c>p:otherStyle</c>, FR-DOM-040), which is <see cref="MasterTextStyles.Other"/> of <see cref="TextStyles"/>.</summary>
    public ListStyle OtherStyle => TextStyles.Other;

    /// <summary>
    /// Gets or sets a value indicating whether the master stays in the presentation when no slide uses it
    /// (<c>p:sldMaster@preserve</c>, default <see langword="false"/>, FR-DOM-055).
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

    /// <inheritdoc/>
    /// <remarks>
    /// The layouts are separate parts, not children of the master's XML, so they take no part in the anchors of the
    /// master's preserved content.
    /// </remarks>
    internal override int PreservedChildBase(object collection)
    {
        return ReferenceEquals(collection, Layouts) ? -1 : base.PreservedChildBase(collection);
    }
}
