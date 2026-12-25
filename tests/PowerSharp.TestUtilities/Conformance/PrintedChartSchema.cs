// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;

namespace PowerSharp.Testing.Conformance;

/// <summary>The extended chart parts in the form of the printed schema, for the schema checks of tests.</summary>
public static class PrintedChartSchema
{
    /// <summary>
    /// Gets a copy for the schema that [MS-ODRAWXML] prints, which differs from what PowerPoint writes and accepts in four places (spec 16 sections 5.11 and 5.12, corpus/charts/observations/chartex-requires).
    /// These, and only these, get the form of the schema; everything else is checked as it is.
    /// </summary>
    /// <param name="file">A presentation package.</param>
    /// <returns>The copy.</returns>
    public static byte[] Convert(byte[] file)
    {
        XNamespace cx = "http://schemas.microsoft.com/office/drawing/2014/chartex";
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in package.Entries.Where(static entry => entry.FullName.StartsWith("ppt/charts/chartEx", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)).ToArray())
            {
                using Stream part = entry.Open();
                var root = XElement.Load(part);
                foreach (XElement element in root.Descendants().Where(element => element.Name == cx + "axisId" || element.Name == cx + "binSize" || element.Name == cx + "binCount"))
                {
                    XAttribute value = element.Attribute("val")!;
                    element.Value = value.Value;
                    value.Remove();
                }

                foreach (XAttribute update in root.Descendants(cx + "externalData").Attributes(cx + "autoUpdate").ToArray())
                {
                    update.Parent!.SetAttributeValue("autoUpdate", update.Value);
                    update.Remove();
                }

                part.SetLength(0);
                root.Save(part);
            }
        }

        return stream.ToArray();
    }
}
