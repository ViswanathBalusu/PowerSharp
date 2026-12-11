// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Layers;

/// <summary>
/// The compositing operator of a layer (spec 03 section 4.5, FR-DLS-047): the 13 operators of W3C Compositing and Blending Level 1
/// (the Porter-Duff operators and plus-lighter) that decide how the blended layer result and its backdrop contribute to the
/// output. The names follow the W3C operators with the hyphens removed.
/// </summary>
/// <remarks>
/// <para>
/// Each operator is a pair of factors (Fa, Fb) of the general compositing formula <c>co = αs·Fa·Cs + αb·Fb·Cb</c>,
/// <c>αo = αs·Fa + αb·Fb</c> on premultiplied colors, where s is the layer result (after its blend mode and opacity) and b the
/// backdrop. The reference compositor of the library is the executable definition.
/// </para>
/// <para>
/// The numeric values are stable, follow the order of the text grammar of the debug format (spec 03 section 5.8) and are stored
/// in the binary encoding of the display list; <see cref="SourceOver"/> is zero so that the default value is the default operator.
/// New operators would take new numbers.
/// </para>
/// </remarks>
public enum CompositeOperator
{
    /// <summary>Fa = 1, Fb = 1 - αs: the source is placed over the backdrop. The default.</summary>
    SourceOver = 0,

    /// <summary>Fa = 0, Fb = 0: nothing remains, the result is transparent black.</summary>
    Clear = 1,

    /// <summary>Fa = 1, Fb = 0: the source replaces the backdrop.</summary>
    Copy = 2,

    /// <summary>Fa = 0, Fb = 1: the backdrop remains and the source is ignored.</summary>
    Destination = 3,

    /// <summary>Fa = 1 - αb, Fb = 1: the backdrop is placed over the source.</summary>
    DestinationOver = 4,

    /// <summary>Fa = αb, Fb = 0: the part of the source that overlaps the backdrop.</summary>
    SourceIn = 5,

    /// <summary>Fa = 0, Fb = αs: the part of the backdrop that overlaps the source.</summary>
    DestinationIn = 6,

    /// <summary>Fa = 1 - αb, Fb = 0: the part of the source that lies outside the backdrop.</summary>
    SourceOut = 7,

    /// <summary>Fa = 0, Fb = 1 - αs: the part of the backdrop that lies outside the source.</summary>
    DestinationOut = 8,

    /// <summary>Fa = αb, Fb = 1 - αs: the source where it overlaps the backdrop, the backdrop elsewhere.</summary>
    SourceAtop = 9,

    /// <summary>Fa = 1 - αb, Fb = αs: the backdrop where it overlaps the source, the source elsewhere.</summary>
    DestinationAtop = 10,

    /// <summary>Fa = 1 - αb, Fb = 1 - αs: the parts of source and backdrop that do not overlap.</summary>
    Xor = 11,

    /// <summary>Fa = 1, Fb = 1: the premultiplied source and backdrop are added, and the sum is clamped to 1.</summary>
    PlusLighter = 12,
}
