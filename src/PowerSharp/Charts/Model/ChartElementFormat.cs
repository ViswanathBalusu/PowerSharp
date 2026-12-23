// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Charts;

/// <summary>
/// The declared formatting of a chart element (<c>c:spPr</c>, spec 16 section 3.12), with the types of chapter 10. A member that is <see langword="null"/> is automatic: the chart style decides. That is not the same as a
/// declared <see cref="Fill.None"/>, which draws nothing (FR-CHM-190).
/// </summary>
/// <remarks>The records are immutable; to change one member of a line, assign <c>format.Line = (format.Line ?? new LineProperties()) with { … }</c>.</remarks>
public sealed class ChartElementFormat : ChartElement
{
    private static readonly EffectiveGroup<ChartElementFormat, EffectiveShapeFormat> s_effective = new("EffectiveShapeFormat", ChartFormatResolver.Resolve);

    // The file has the element without content.
    private bool _isEmptyElement;

    internal ChartElementFormat()
    {
        Shape = Adopt(new ShapeFormat());
    }

    /// <summary>Gets or sets the fill, or <see langword="null"/> when it is automatic.</summary>
    public Fill? Fill
    {
        get => Shape.Fill;
        set
        {
            BeforeSet();
            Shape.Fill = value;
        }
    }

    /// <summary>Gets or sets the line, or <see langword="null"/> when it is automatic. A line whose fill is <see cref="Fill.None"/> draws nothing.</summary>
    public LineProperties? Line
    {
        get => Shape.Line;
        set
        {
            BeforeSet();
            Shape.Line = value;
        }
    }

    /// <summary>Gets or sets the effects, or <see langword="null"/> when they are automatic.</summary>
    public EffectProperties? Effects
    {
        get => Shape.Effects;
        set
        {
            BeforeSet();
            Shape.Effects = value;
        }
    }

    /// <summary>Gets or sets the 3D scene, or <see langword="null"/>.</summary>
    public Scene3D? Scene3D
    {
        get => Shape.Scene3D;
        set
        {
            BeforeSet();
            Shape.Scene3D = value;
        }
    }

    /// <summary>Gets or sets the 3D of the element itself, or <see langword="null"/>.</summary>
    public Shape3D? Shape3D
    {
        get => Shape.Shape3D;
        set
        {
            BeforeSet();
            Shape.Shape3D = value;
        }
    }

    /// <summary>Gets a value indicating whether the element declares formatting (<c>c:spPr</c> is present). It becomes <see langword="false"/> when the last member is cleared.</summary>
    public bool IsDeclared => _isEmptyElement || HasPreserved || !Shape.IsEmpty;

    /// <summary>Gets the formatting of chapter 10, which also keeps the unknown content and the extensions of <c>c:spPr</c>.</summary>
    internal ShapeFormat Shape { get; }

    /// <summary>Gets the format that shows after inheritance and the automatic formatting of the chart style (spec 16 section 6.1, FR-CHM-194).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes. Every value has its source level.</returns>
    public EffectiveShapeFormat GetEffective()
    {
        return s_effective.Get(this);
    }

    /// <summary>Explains where the effective value of a property comes from: what every level declares, strongest first (FR-CHM-401).</summary>
    /// <param name="property">The property.</param>
    /// <returns>The explanation.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="property"/> is not a member of the enumeration.</exception>
    public EffectiveExplanation Explain(ShapeFormatProperty property)
    {
        return ChartFormatResolver.Explain(this, property);
    }

    /// <summary>Tells the format that the file has the element, also when the element is empty.</summary>
    internal void LoadDeclared()
    {
        _isEmptyElement = Shape.IsEmpty;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartElementFormat { _isEmptyElement = _isEmptyElement };
        copy.Shape.CopyStateFrom(Shape);
        cloner.MapImages(copy.Shape);
        return copy;
    }

    private void BeforeSet()
    {
        if (_isEmptyElement)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _isEmptyElement);
            _isEmptyElement = false;
        }
    }
}
