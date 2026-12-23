// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Animation;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>The transitions of a <c>SlideShowSlideInfoAtom</c> as the effects of PresentationML (spec 22 section 5.7, FR-PPT-205, T22.14.05).</summary>
internal static class TransitionMap
{
    private const string Direction = "dir";
    private const byte Undefined = 0xFF;
    private const byte NoCut = 2;
    private const byte DefaultSpokes = 4;

    // The first direction of each list is the default, which PowerPoint does not write.
    private static readonly string[] s_sides = ["l", "u", "r", "d"];
    private static readonly string[] s_eight = ["l", "u", "r", "d", "lu", "ru", "ld", "rd"];
    private static readonly string[] s_corners = ["lu", "ru", "ld", "rd"];
    private static readonly string[] s_orientations = ["horz", "vert"];

    /// <summary>Makes the effect of a transition.</summary>
    /// <param name="effectType">The <c>effectType</c>.</param>
    /// <param name="direction">The <c>effectDirection</c>. One that the effect does not have stands for the default.</param>
    /// <param name="effect">The element, or <see langword="null"/> for a slide without an effect.</param>
    /// <returns>Whether [MS-PPT] defines the effect.</returns>
    internal static bool TryCreate(byte effectType, byte direction, out XElement? effect)
    {
        effect = effectType switch
        {
            0 => direction == NoCut ? null : Element("cut", "thruBlk", direction == 1 ? "1" : null),
            1 => Element("random"),
            2 => Element("blinds", Direction, direction == 0 ? "vert" : null),
            3 => Element("checker", Direction, Pick(s_orientations, direction)),
            4 => Element("cover", Direction, Pick(s_eight, direction)),
            5 => Element("dissolve"),
            6 => Element("fade", "thruBlk", "1"),
            7 => Element("pull", Direction, Pick(s_eight, direction)),
            8 => Element("randomBar", Direction, Pick(s_orientations, direction)),
            9 => Element("strips", Direction, Pick(s_corners, direction - 4)),
            10 => Element("wipe", Direction, Pick(s_sides, direction)),
            11 => Element("zoom", Direction, direction == 1 ? "in" : null),
            13 => TimingXml.Element("split", TimingXml.Attribute("orient", direction is 2 or 3 ? "vert" : null), TimingXml.Attribute(Direction, direction is 1 or 3 ? "in" : null)),
            17 => Element("diamond"),
            18 => Element("plus"),
            19 => Element("wedge"),
            20 => Element("push", Direction, Pick(s_sides, direction)),
            21 => Element("comb", Direction, Pick(s_orientations, direction)),
            22 => Element("newsflash"),
            23 => Element("fade"),
            26 => Element("wheel", "spokes", direction is not (0 or DefaultSpokes) ? direction.ToString(CultureInfo.InvariantCulture) : null),
            27 => Element("circle"),
            _ => null,
        };
        return effect is not null || effectType is 0 or Undefined;
    }

    private static string? Pick(string[] directions, int direction)
    {
        return direction > 0 && direction < directions.Length ? directions[direction] : null;
    }

    private static XElement Element(string name, string? attribute = null, string? value = null)
    {
        return TimingXml.Element(name, attribute is null ? null : TimingXml.Attribute(attribute, value));
    }
}
