// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>
/// A shape with preset or custom geometry that can hold text: a rectangle, an arrow, a callout or a text box (ECMA-376
/// Part 1 §19.3.1.43, <c>p:sp</c>; spec 09 sections 3.3 and 3.4, IR-SHP-001, FR-SHP-002).
/// </summary>
/// <remarks>
/// <para>
/// A text box is an auto shape whose <see cref="IsTextBox"/> is set (<c>p:cNvSpPr@txBox="1"</c>); its <see cref="Kind"/> is
/// <see cref="ShapeKind.TextBox"/>, otherwise <see cref="ShapeKind.AutoShape"/>. Both kinds support the same locks.
/// </para>
/// <para>
/// The other members of spec 09 section 3.4 are added by the tasks that own them: the geometry and
/// <c>GetEffectiveGeometry</c> (S09.03 to S09.06), the formatting (<c>Format</c>, chapter 10), the style reference
/// (<c>Style</c>, chapter 08) and the text body (<c>TextBody</c> and <c>EnsureTextBody</c>, chapter 11 through the text-body
/// owner contract of T11.01.08).
/// </para>
/// </remarks>
public sealed partial class AutoShape : Shape
{
    private bool _isTextBox;
    private bool _useBackgroundFill;

    /// <summary>Initializes a detached auto shape without an ID; it is not a text box and does not use the background fill.</summary>
    internal AutoShape()
    {
    }

    /// <summary>
    /// Gets <see cref="ShapeKind.TextBox"/> when <see cref="IsTextBox"/> is set, otherwise <see cref="ShapeKind.AutoShape"/>
    /// (FR-SHP-010).
    /// </summary>
    public override ShapeKind Kind => _isTextBox ? ShapeKind.TextBox : ShapeKind.AutoShape;

    /// <summary>
    /// Gets or sets a value indicating whether the shape is a text box (<c>p:cNvSpPr@txBox</c>, SR-SHP-024); the default is
    /// <see langword="false"/>. Setting it changes <see cref="Kind"/> between <see cref="ShapeKind.AutoShape"/> and
    /// <see cref="ShapeKind.TextBox"/> and nothing else: the geometry, text and formatting stay as they are.
    /// </summary>
    public bool IsTextBox
    {
        get => _isTextBox;
        set => ModelProperty.Set(this, ref _isTextBox, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the shape is filled with the background of the slide behind it instead of its
    /// own fill (<c>p:sp@useBgFill</c>, SR-SHP-003); the default is <see langword="false"/>. How the background fill is
    /// rendered is chapter 10.
    /// </summary>
    public bool UseBackgroundFill
    {
        get => _useBackgroundFill;
        set => ModelProperty.Set(this, ref _useBackgroundFill, value);
    }
}
