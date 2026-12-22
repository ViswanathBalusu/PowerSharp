// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.SmartArt;

/// <summary>The colors that a style label gives to one part of its shapes (<c>dgm:fillClrLst</c> and the other color lists; SR-SMA-082).</summary>
/// <param name="Method">How the colors are spread over the shapes (<c>@meth</c>).</param>
/// <param name="HueDirection">The direction in which the hue changes between two colors (<c>@hueDir</c>).</param>
/// <param name="Colors">The colors in file order. The list is copied.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record ColorList(ColorApplicationMethod Method, HueDirection HueDirection, IReadOnlyList<ColorSpec> Colors)
{
    /// <summary>Gets the colors in file order.</summary>
    public IReadOnlyList<ColorSpec> Colors { get; init; } = DefinitionList.Copy(Colors);

    /// <summary>
    /// Gets a value indicating whether the definition has the list. An absent list and an empty one both give no color (SR-SMA-083).
    /// </summary>
    public bool IsDeclared { get; init; } = true;

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;

    /// <summary>Gets the list that a label without one has.</summary>
    internal static ColorList Absent { get; } = new(ColorApplicationMethod.Span, HueDirection.Clockwise, []) { IsDeclared = false };
}
