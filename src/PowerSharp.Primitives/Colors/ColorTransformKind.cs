// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// The 28 color transforms of <c>EG_ColorTransform</c>, in schema order (FR-CORE-160). The semantics are in spec 04
/// section 6.8.
/// </summary>
/// <remarks>
/// The numeric value of a member is its position in the schema group, so that <see cref="ColorTransform.ElementName"/>
/// and the name lookup <see cref="ColorTransform.TryGetKind(System.ReadOnlySpan{char}, out ColorTransformKind)"/> index
/// tables by it. The summary of each member names its element.
/// </remarks>
public enum ColorTransformKind
{
    /// <summary>Mixes the color with white (<c>a:tint</c>).</summary>
    Tint,

    /// <summary>Mixes the color with black (<c>a:shade</c>).</summary>
    Shade,

    /// <summary>Replaces the color with its complement (<c>a:comp</c>).</summary>
    Complement,

    /// <summary>Replaces each component with its inverse (<c>a:inv</c>).</summary>
    Inverse,

    /// <summary>Replaces the color with its gray equivalent (<c>a:gray</c>).</summary>
    Gray,

    /// <summary>Sets the opacity (<c>a:alpha</c>).</summary>
    Alpha,

    /// <summary>Adds to the opacity (<c>a:alphaOff</c>).</summary>
    AlphaOffset,

    /// <summary>Multiplies the opacity (<c>a:alphaMod</c>).</summary>
    AlphaModulation,

    /// <summary>Sets the hue (<c>a:hue</c>).</summary>
    Hue,

    /// <summary>Adds to the hue (<c>a:hueOff</c>).</summary>
    HueOffset,

    /// <summary>Multiplies the hue (<c>a:hueMod</c>).</summary>
    HueModulation,

    /// <summary>Sets the saturation (<c>a:sat</c>).</summary>
    Saturation,

    /// <summary>Adds to the saturation (<c>a:satOff</c>).</summary>
    SaturationOffset,

    /// <summary>Multiplies the saturation (<c>a:satMod</c>).</summary>
    SaturationModulation,

    /// <summary>Sets the luminance (<c>a:lum</c>).</summary>
    Luminance,

    /// <summary>Adds to the luminance (<c>a:lumOff</c>).</summary>
    LuminanceOffset,

    /// <summary>Multiplies the luminance (<c>a:lumMod</c>).</summary>
    LuminanceModulation,

    /// <summary>Sets the red component (<c>a:red</c>).</summary>
    Red,

    /// <summary>Adds to the red component (<c>a:redOff</c>).</summary>
    RedOffset,

    /// <summary>Multiplies the red component (<c>a:redMod</c>).</summary>
    RedModulation,

    /// <summary>Sets the green component (<c>a:green</c>).</summary>
    Green,

    /// <summary>Adds to the green component (<c>a:greenOff</c>).</summary>
    GreenOffset,

    /// <summary>Multiplies the green component (<c>a:greenMod</c>).</summary>
    GreenModulation,

    /// <summary>Sets the blue component (<c>a:blue</c>).</summary>
    Blue,

    /// <summary>Adds to the blue component (<c>a:blueOff</c>).</summary>
    BlueOffset,

    /// <summary>Multiplies the blue component (<c>a:blueMod</c>).</summary>
    BlueModulation,

    /// <summary>Converts from linear light to the gamma-encoded space (<c>a:gamma</c>).</summary>
    Gamma,

    /// <summary>Converts from the gamma-encoded space to linear light (<c>a:invGamma</c>).</summary>
    InverseGamma,
}
