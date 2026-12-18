// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;

namespace PowerSharp.Export.Pdf.Tests.Metadata;

/// <summary>Reads the XMP packet and the information dictionary out of an exported file with the helpers of the end-to-end tests and <see cref="XDocument"/>, not with the writer's types.</summary>
internal static class MetadataFiles
{
    public static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    public static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    public static readonly XNamespace Mm = "http://ns.adobe.com/xap/1.0/mm/";
    public static readonly XNamespace PdfaExtension = "http://www.aiim.org/pdfa/ns/extension/";
    public static readonly XNamespace PdfaSchema = "http://www.aiim.org/pdfa/ns/schema#";
    public static readonly XNamespace PdfaProperty = "http://www.aiim.org/pdfa/ns/property#";

    public static DisplayList Scene(int index = 0)
    {
        string name = ConformanceScenes.All.Where(static s => string.Equals(s.Category, "fill", StringComparison.Ordinal)).ElementAt(index).Name;
        return ConformanceScenes.Load(name).List;
    }

    /// <summary>Gets the bytes of the XMP stream of a file, or <see langword="null"/> when it has none.</summary>
    public static byte[]? XmpBytes(byte[] file)
    {
        List<(int Number, string Dictionary, byte[] Data)> streams = ExportedPdf.TopLevelStreams(file);
        foreach ((int _, string dictionary, byte[] data) in streams)
        {
            if (dictionary.Contains("/Type/Metadata", StringComparison.Ordinal))
            {
                return data;
            }
        }

        return null;
    }

    /// <summary>Gets the <c>rdf:Description</c> of the XMP packet of a file; the packet must exist and be well-formed XML.</summary>
    public static XElement Description(byte[] file)
    {
        byte[]? bytes = XmpBytes(file);
        Assert.IsNotNull(bytes, "The file has no XMP stream.");
        return XDocument.Parse(new UTF8Encoding(false, true).GetString(bytes)).Descendants(Rdf + "Description").Single();
    }

    /// <summary>Gets the body of the information dictionary of a classic file, or <see langword="null"/> when the trailer has no <c>/Info</c>.</summary>
    public static string? InfoBody(byte[] file)
    {
        Match info = Regex.Match(ExportedPdf.Latin1(file), @"/Info (\d+) 0 R", RegexOptions.CultureInvariant);
        return info.Success ? ExportedPdf.ObjectBody(file, int.Parse(info.Groups[1].Value, CultureInfo.InvariantCulture)) : null;
    }
}
