// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>What <c>AddSmartArt</c> makes besides the layout (spec 18 section 3.2).</summary>
public sealed record SmartArtCreateOptions
{
    /// <summary>Gets the color style; <see cref="SmartArtColorStyle.ColoredFillAccent1"/> unless given.</summary>
    public SmartArtColorStyle ColorStyle { get; init; } = SmartArtColorStyle.ColoredFillAccent1;

    /// <summary>Gets the quick style; <see cref="SmartArtQuickStyle.SimpleFill"/> unless given.</summary>
    public SmartArtQuickStyle QuickStyle { get; init; } = SmartArtQuickStyle.SimpleFill;

    /// <summary>Gets the nodes; <see langword="null"/> for the layout's default number of empty nodes.</summary>
    public IReadOnlyList<SmartArtNodeSpec>? Nodes { get; init; }

    /// <summary>Gets a value indicating whether the diagram runs from right to left.</summary>
    public bool Reversed { get; init; }

    /// <summary>Gets the library of the definitions; <see langword="null"/> for <see cref="SmartArtLibrary.BuiltIn"/>.</summary>
    public SmartArtLibrary? Library { get; init; }
}
