// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The 3D format of the text of a body (<c>EG_Text3D</c>; spec 11 section 3.3, FR-TXT-029, SR-TXT-027): a 3D format of its own (<c>a:sp3d</c>) or flat text (<c>a:flatTx</c>).
/// </summary>
[ModelHierarchy]
[EditorBrowsable(EditorBrowsableState.Advanced)]
public abstract record Text3DSpec
{
    private protected Text3DSpec()
    {
    }

    /// <summary>Text with a 3D format of its own (<c>a:sp3d</c>).</summary>
    /// <param name="Shape">The format.</param>
    public sealed record Extruded(Shape3D Shape) : Text3DSpec;

    /// <summary>Flat text in a 3D scene (<c>a:flatTx</c>).</summary>
    /// <param name="Z">The z position, or <see langword="null"/> when none is declared, which is 0.</param>
    public sealed record Flat(Length? Z = null) : Text3DSpec;
}
