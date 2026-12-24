// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Export.Xps;
using PowerSharp.Export.Xps.Fonts;
using PowerSharp.Export.Xps.Images;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>Writes the files of a XAML export: the pages, and the fonts and images beside them (T30.24.02, FR-WEB-282, FR-WEB-283). No name of a file comes from the deck.</summary>
/// <param name="output">Receives the files.</param>
/// <param name="rendition">The export.</param>
internal sealed class XamlResourceWriter(IExportOutput output, XpsRendition rendition)
{
    private readonly List<string> _files = [];

    /// <summary>Gets the paths of the files in the order in which they were written.</summary>
    public IReadOnlyList<string> Files => _files;

    /// <summary>Gets the number of bytes that were written.</summary>
    public long Bytes { get; private set; }

    /// <summary>Writes a page, in which the fonts and images now have their names.</summary>
    /// <param name="path">The path of the page.</param>
    /// <param name="page">The page.</param>
    public void WritePage(string path, XpsHeldPage page)
    {
        // A URI in the markup is relative to the page.
        string root = string.Concat(Enumerable.Repeat("../", path.Count(static c => c == '/')));
        Write(path, "application/xaml+xml", rendition.Resolve(page, part => root + GetPath(part)));
    }

    /// <summary>Writes the fonts and images that the pages use, each once.</summary>
    public void WriteResources(CancellationToken ct)
    {
        foreach (XpsFont font in rendition.Fonts.Fonts)
        {
            ct.ThrowIfCancellationRequested();
            Write(GetPath(font.PartName), "font/ttf", rendition.Fonts.Build(font).Bytes.Span);
        }

        rendition.Images.WriteParts(
            (part, format, write) =>
            {
                using var content = new MemoryStream();
                write(content);
                Write(GetPath(part), format == XpsImageFormat.Jpeg ? "image/jpeg" : "image/png", content.GetBuffer().AsSpan(0, (int)content.Length));
            },
            ct);
    }

    // The name of the file is that of the part, which is made of digits and letters.
    private static string GetPath(string part)
    {
        return part.StartsWith(XpsPartNames.FontsFolder + "/", StringComparison.Ordinal) ? "fonts" + part[XpsPartNames.FontsFolder.Length..] : "images" + part[XpsPartNames.ImagesFolder.Length..];
    }

    private void Write(string path, string mediaType, ReadOnlySpan<byte> content)
    {
        using Stream file = output.CreateFile(path, mediaType);
        file.Write(content);
        _files.Add(path);
        Bytes += content.Length;
    }
}
