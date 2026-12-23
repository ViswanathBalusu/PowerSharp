// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Rendering.Tests.Raster.Output.Tiff;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// The tags of every page of a TIFF file as text. Strip offsets and lengths depend on the compressor, so only their number is written, and
/// the version of the Software tag is left out.
/// </summary>
internal static class TiffTagDump
{
    private static readonly Dictionary<int, string> s_names = new()
    {
        [254] = "NewSubfileType",
        [256] = "ImageWidth",
        [257] = "ImageLength",
        [258] = "BitsPerSample",
        [259] = "Compression",
        [262] = "PhotometricInterpretation",
        [273] = "StripOffsets",
        [277] = "SamplesPerPixel",
        [278] = "RowsPerStrip",
        [279] = "StripByteCounts",
        [282] = "XResolution",
        [283] = "YResolution",
        [284] = "PlanarConfiguration",
        [285] = "PageName",
        [292] = "T4Options",
        [293] = "T6Options",
        [296] = "ResolutionUnit",
        [297] = "PageNumber",
        [305] = "Software",
        [317] = "Predictor",
        [320] = "ColorMap",
        [338] = "ExtraSamples",
    };

    public static string Of(byte[] file)
    {
        var text = new StringBuilder();
        List<SortedDictionary<int, long[]>> pages = TiffTestReader.Pages(file);
        for (int i = 0; i < pages.Count; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"page {i}\n");
            foreach ((int tag, long[] values) in pages[i])
            {
                string name = s_names.GetValueOrDefault(tag, "tag");
                string value = tag switch
                {
                    273 or 279 or 320 => string.Create(CultureInfo.InvariantCulture, $"({values.Length} values)"),
                    285 => TiffTestReader.Name(pages[i])!,
                    305 => Encoding.ASCII.GetString(Array.ConvertAll(values, static v => (byte)v)).TrimEnd('\0').Split(' ')[0],
                    _ => string.Join(' ', values.Select(static v => v.ToString(CultureInfo.InvariantCulture))),
                };
                _ = text.Append(CultureInfo.InvariantCulture, $"  {tag} {name} = {value}\n");
            }
        }

        return text.ToString();
    }
}
