// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.SmartArt;

/// <summary>
/// The formatting of a whole diagram: the area behind it (<c>dgm:bg</c>, fill and effects) and its outline (<c>dgm:whole</c>, line and
/// effects; FR-SMA-005, SR-SMA-029). A member is <see langword="null"/> when the diagram does not declare it.
/// </summary>
/// <remarks>Every change makes the cached drawing stale (<see cref="SmartArtDiagram.DrawingState"/>).</remarks>
public sealed class SmartArtBackground : ModelNode
{
    internal SmartArtBackground()
    {
        Area = Adopt(new ShapeFormat());
        Whole = Adopt(new ShapeFormat());
    }

    /// <summary>Gets or sets the fill behind the diagram (<c>dgm:bg</c>).</summary>
    public Fill? Fill
    {
        get => Area.Fill;
        set
        {
            if (!Equals(Area.Fill, value))
            {
                using var batch = ChangeBatch.Begin(this);
                Area.Fill = value;
                MarkStale();
            }
        }
    }

    /// <summary>Gets or sets the effects of the area behind the diagram (<c>dgm:bg</c>).</summary>
    public EffectProperties? Effects
    {
        get => Area.Effects;
        set => SetEffects(Area, value);
    }

    /// <summary>Gets or sets the line around the diagram (<c>dgm:whole</c>).</summary>
    public LineProperties? Line
    {
        get => Whole.Line;
        set
        {
            if (!Equals(Whole.Line, value))
            {
                using var batch = ChangeBatch.Begin(this);
                Whole.Line = value;
                MarkStale();
            }
        }
    }

    /// <summary>Gets or sets the effects of the line around the diagram (<c>dgm:whole</c>).</summary>
    public EffectProperties? LineEffects
    {
        get => Whole.Effects;
        set => SetEffects(Whole, value);
    }

    /// <summary>Returns the effective formatting: the fill and the effects behind the diagram and the line around it, declared or none.</summary>
    /// <returns>The effective formatting.</returns>
    public EffectiveShapeFormat GetEffective()
    {
        return SmartArtEffectiveValues.Get(this);
    }

    // The [10] formatting of the two elements; each also keeps the unknown content of its element.
    internal ShapeFormat Area { get; }

    internal ShapeFormat Whole { get; }

    // Whether the file has the elements, so that empty ones are written back.
    internal bool IsAreaDeclared { get; set; }

    internal bool IsWholeDeclared { get; set; }

    internal override string DiagnosticName => "the background of a SmartArt diagram";

    internal void CopyStateFrom(SmartArtBackground source)
    {
        Area.CopyStateFrom(source.Area);
        Whole.CopyStateFrom(source.Whole);
        IsAreaDeclared = source.IsAreaDeclared;
        IsWholeDeclared = source.IsWholeDeclared;
    }

    private void SetEffects(ShapeFormat format, EffectProperties? value)
    {
        if (!Equals(format.Effects, value))
        {
            using var batch = ChangeBatch.Begin(this);
            format.Effects = value;
            MarkStale();
        }
    }

    private void MarkStale()
    {
        FindAncestor<SmartArtDiagram>()?.MarkStale(SmartArtStaleReason.DiagramFormatting);
    }
}
