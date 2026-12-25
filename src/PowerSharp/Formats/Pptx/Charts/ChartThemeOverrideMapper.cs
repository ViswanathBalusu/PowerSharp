// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes the theme override part of a chart or an extended chart with the reader and the writer of themes (SR-CHM-003, FR-CHM-005).</summary>
internal static class ChartThemeOverrideMapper
{
    /// <summary>Reads the override of the part.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="part">The theme override part.</param>
    /// <returns>The override, or <see langword="null"/> when the part cannot be used; the part is then kept as it is.</returns>
    public static ThemeOverride? Read(PptxReadContext context, OpcPart part)
    {
        try
        {
            using PptxPartReader reader = context.OpenPart(part);
            return ThemePartReader.ReadOverride(context, reader);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>Writes the override as the content of a part.</summary>
    /// <param name="themeOverride">The override.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="partName">The part, for diagnostics.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Write(ThemeOverride themeOverride, OperationScope scope, string partName)
    {
        using var output = new MemoryStream();
        ThemeOverridePartMapper.WritePart(themeOverride, output, scope, partName);
        return output.ToArray();
    }
}
