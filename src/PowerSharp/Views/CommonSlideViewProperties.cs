// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The properties of the slide view or of the notes page view (<c>p:cSldViewPr</c>, <c>CT_CommonSlideViewProperties</c> of
/// ECMA-376 part 1 section 19.2.2, spec 07 section 4.13, FR-DOM-242, SR-DOM-092): the snapping options, the guide display and
/// the scale and origin of <see cref="CommonViewProperties"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every setting is a nullable declared value with an <c>Effective…</c> counterpart for the schema default (AP3). The
/// <see cref="Guides"/> are the drawing guides of the view at presentation level (FR-DOM-245).
/// </para>
/// <para>
/// The properties are created by the application or the format readers and assigned to <see cref="ViewProperties.Slide"/> or
/// <see cref="ViewProperties.Notes"/>.
/// </para>
/// </remarks>
public sealed class CommonSlideViewProperties : CommonViewProperties
{
    private bool? _snapToGrid;
    private bool? _snapToObjects;
    private bool? _showGuides;

    /// <summary>Initializes properties that declare nothing.</summary>
    public CommonSlideViewProperties()
    {
        Guides = new DrawingGuideCollection(this);
    }

    /// <summary>
    /// Gets the drawing guides of the view (<c>p15:sldGuideLst</c> or <c>p15:notesGuideLst</c> of the presentation and
    /// <c>p:guideLst</c> of the view properties, FR-DOM-245, SR-DOM-013). Never <see langword="null"/>; the properties own the
    /// collection for their whole life. While the properties are not assigned to a presentation, the guides are checked only
    /// for a negative position (see <see cref="DrawingGuideCollection"/>).
    /// </summary>
    public DrawingGuideCollection Guides { get; }

    /// <summary>
    /// Gets or sets the declared <c>snapToGrid</c>: whether shapes snap to the grid. <see langword="null"/> when undeclared;
    /// the schema default is <see langword="true"/>.
    /// </summary>
    public bool? SnapToGrid
    {
        get => _snapToGrid;
        set => ModelProperty.Set(this, ref _snapToGrid, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>snapToObjects</c>: whether shapes snap to other shapes. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? SnapToObjects
    {
        get => _snapToObjects;
        set => ModelProperty.Set(this, ref _snapToObjects, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>showGuides</c>: whether the drawing guides are shown. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? ShowGuides
    {
        get => _showGuides;
        set => ModelProperty.Set(this, ref _showGuides, value);
    }

    /// <summary>Gets <see cref="SnapToGrid"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveSnapToGrid => _snapToGrid ?? true;

    /// <summary>Gets <see cref="SnapToObjects"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveSnapToObjects => _snapToObjects ?? false;

    /// <summary>Gets <see cref="ShowGuides"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveShowGuides => _showGuides ?? false;

    /// <inheritdoc/>
    internal override string DiagnosticName => "CommonSlideViewProperties";
}
