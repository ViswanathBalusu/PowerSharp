// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>
/// The scale and origin that a view of the editor remembers (<c>p:cViewPr</c>, <c>CT_CommonViewProperties</c> of ECMA-376 part 1
/// section 19.2.2, spec 07 section 4.13, FR-DOM-242, FR-DOM-244, SR-DOM-092, SR-DOM-093). It is the base of the properties of
/// the slide, notes, outline, notes-text and sorter views.
/// </summary>
/// <remarks>
/// <para>
/// Every setting is a nullable declared value: <see langword="null"/> means the file does not declare it, and the matching
/// <c>Effective…</c> property gives the value the editor assumes (AP3). A loaded value is kept as read, also when it is the
/// default.
/// </para>
/// <para>
/// The scale is two <see cref="Rational"/> pairs kept as written (<c>100/100</c> and <c>1/1</c> are different values to a
/// round trip). The setters do not validate them, so that a pair read from a file is kept; a consumer that uses a pair with a
/// zero denominator treats it as <c>1/1</c> (<see cref="Rational"/>). The origin is the file's <c>p:origin</c>: two integers in
/// the units of the view, held in a <see cref="Point2D"/> without conversion.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class CommonViewProperties : ModelNode
{
    private static readonly Rational s_defaultScale = new(1, 1);

    private bool? _variableScale;
    private Rational? _scaleX;
    private Rational? _scaleY;
    private Point2D? _origin;

    /// <summary>Initializes properties that declare nothing. Only the view property types of the document model derive from this class.</summary>
    private protected CommonViewProperties()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>varScale</c>: whether the view scales to the window. <see langword="null"/> when
    /// undeclared; the default is <see langword="false"/> (<see cref="EffectiveVariableScale"/>).
    /// </summary>
    public bool? VariableScale
    {
        get => _variableScale;
        set => ModelProperty.Set(this, ref _variableScale, value);
    }

    /// <summary>
    /// Gets or sets the declared horizontal scale (<c>p:scale/a:sx@n@d</c>). <see langword="null"/> when undeclared; the
    /// default is <c>1/1</c> (<see cref="EffectiveScaleX"/>). The pair is kept as written.
    /// </summary>
    public Rational? ScaleX
    {
        get => _scaleX;
        set => ModelProperty.Set(this, ref _scaleX, value);
    }

    /// <summary>
    /// Gets or sets the declared vertical scale (<c>p:scale/a:sy@n@d</c>). <see langword="null"/> when undeclared; the
    /// default is <c>1/1</c> (<see cref="EffectiveScaleY"/>). The pair is kept as written.
    /// </summary>
    public Rational? ScaleY
    {
        get => _scaleY;
        set => ModelProperty.Set(this, ref _scaleY, value);
    }

    /// <summary>
    /// Gets or sets the declared origin of the view (<c>p:origin@x@y</c>), the position of the view's top left corner.
    /// <see langword="null"/> when undeclared; the default is the zero point (<see cref="EffectiveOrigin"/>).
    /// </summary>
    public Point2D? Origin
    {
        get => _origin;
        set => ModelProperty.Set(this, ref _origin, value);
    }

    /// <summary>Gets <see cref="VariableScale"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveVariableScale => _variableScale ?? false;

    /// <summary>Gets <see cref="ScaleX"/>, or <c>1/1</c> when it is undeclared.</summary>
    public Rational EffectiveScaleX => _scaleX ?? s_defaultScale;

    /// <summary>Gets <see cref="ScaleY"/>, or <c>1/1</c> when it is undeclared.</summary>
    public Rational EffectiveScaleY => _scaleY ?? s_defaultScale;

    /// <summary>Gets <see cref="Origin"/>, or the zero point when it is undeclared.</summary>
    public Point2D EffectiveOrigin => _origin ?? Point2D.Zero;
}
