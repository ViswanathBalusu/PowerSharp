// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>cs:colorStyle</c> (SR-CHM-091, spec 16 table 5.10.3).</summary>
internal static class ChartColorStylePartMapper
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly ImmutableArray<(string Token, ColorStyleMethod Method)> s_methods =
    [
        ("cycle", ColorStyleMethod.Cycle), ("withinLinear", ColorStyleMethod.WithinLinear), ("acrossLinear", ColorStyleMethod.AcrossLinear),
        ("withinLinearReversed", ColorStyleMethod.WithinLinearReversed), ("acrossLinearReversed", ColorStyleMethod.AcrossLinearReversed),
    ];

    /// <summary>Reads the part.</summary>
    /// <param name="content">The bytes of the part.</param>
    /// <param name="colors">Reads the DrawingML colors and transforms.</param>
    /// <returns>The model, or <see langword="null"/> when the part is no color style.</returns>
    public static ChartColorStylePart? Read(byte[] content, ChartStylePartMapper colors)
    {
        XElement root = ChartStylePartMapper.LoadToRead(content);
        if (root.Name != XName.Get("colorStyle", ChartStylePartMapper.Cs) || !int.TryParse((string?)root.Attribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out int id)
            || (string?)root.Attribute("meth") is not { } token)
        {
            return null;
        }

        ColorStyleMethod method = s_methods.FirstOrDefault(pair => pair.Token == token) is { Token: not null } known ? known.Method : ColorStyleMethod.Unknown;
        List<ColorSpec> list = [];
        foreach (XElement color in root.Elements().Where(static child => child.Name.NamespaceName == A))
        {
            if (colors.ReadColor(new XElement(XName.Get("holder", A), color)) is { } read)
            {
                list.Add(read);
            }
        }

        List<ColorVariation> variations = [.. root.Elements(XName.Get("variation", ChartStylePartMapper.Cs)).Select(variation => new ColorVariation(colors.ReadTransforms(variation)))];
        return new ChartColorStylePart(id, method, token, list, variations, content);
    }

    /// <summary>Writes the part of a model.</summary>
    /// <param name="part">The model.</param>
    /// <returns>The bytes, or <see langword="null"/> when nothing was changed.</returns>
    public static byte[]? Write(ChartColorStylePart part)
    {
        if (part.Id == part.LoadedId && part.Method == part.LoadedMethod)
        {
            return null;
        }

        XElement root = ChartStylePartMapper.Load(part.Content);
        root.SetAttributeValue("id", part.Id.ToString(CultureInfo.InvariantCulture));
        root.SetAttributeValue("meth", part.Method == part.LoadedMethod ? part.MethodToken : s_methods.First(pair => pair.Method == part.Method).Token);
        return ChartStylePartMapper.Save(root);
    }
}
