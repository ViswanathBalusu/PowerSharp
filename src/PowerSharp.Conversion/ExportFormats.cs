// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.OutOfScope;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion;

/// <summary>What is known about each <see cref="ExportFormat"/>: extension, kind and package (spec 34 sections 3.2 and 6.1).</summary>
public static class ExportFormats
{
    private const string Core = "PowerSharp";
    private const string Rendering = "PowerSharp.Rendering";
    private const string Pdf = "PowerSharp.Export.Pdf";
    private const string Xps = "PowerSharp.Export.Xps";
    private const string Svg = "PowerSharp.Export.Svg";
    private const string Web = "PowerSharp.Export.Web";
    private const string Conversion = "PowerSharp.Conversion";

    // In the order of the enumeration, one row for each member.
    private static readonly Row[] s_rows =
    [
        new(ExportFormat.Pptx, ".pptx", ExportFormatKind.Document, Core, DocumentFormat.Pptx),
        new(ExportFormat.Pptm, ".pptm", ExportFormatKind.Document, Core, DocumentFormat.Pptm),
        new(ExportFormat.Ppsx, ".ppsx", ExportFormatKind.Document, Core, DocumentFormat.Ppsx),
        new(ExportFormat.Ppsm, ".ppsm", ExportFormatKind.Document, Core, DocumentFormat.Ppsm),
        new(ExportFormat.Potx, ".potx", ExportFormatKind.Document, Core, DocumentFormat.Potx),
        new(ExportFormat.Potm, ".potm", ExportFormatKind.Document, Core, DocumentFormat.Potm),
        new(ExportFormat.PptxFlatXml, ".xml", ExportFormatKind.Document, Core, DocumentFormat.PptxFlatXml),
        new(ExportFormat.Ppt, ".ppt", ExportFormatKind.Document, Core, DocumentFormat.Ppt),
        new(ExportFormat.Pps, ".pps", ExportFormatKind.Document, Core, DocumentFormat.Pps),
        new(ExportFormat.Pot, ".pot", ExportFormatKind.Document, Core, DocumentFormat.Pot),
        new(ExportFormat.Odp, ".odp", ExportFormatKind.Document, Core, DocumentFormat.Odp),
        new(ExportFormat.Otp, ".otp", ExportFormatKind.Document, Core, DocumentFormat.Otp),
        new(ExportFormat.Fodp, ".fodp", ExportFormatKind.Document, Core, DocumentFormat.Fodp),
        new(ExportFormat.Pdf, ".pdf", ExportFormatKind.FixedLayout, Pdf),
        new(ExportFormat.Xps, ".xps", ExportFormatKind.FixedLayout, Xps),
        new(ExportFormat.Tiff, ".tiff", ExportFormatKind.FixedLayout, Rendering),
        new(ExportFormat.Gif, ".gif", ExportFormatKind.FixedLayout, Web),
        new(ExportFormat.Html, ".html", ExportFormatKind.FixedLayout, Web),
        new(ExportFormat.Html5, ".html", ExportFormatKind.FixedLayout, Web),
        new(ExportFormat.Markdown, ".md", ExportFormatKind.FixedLayout, Web),
        new(ExportFormat.Xaml, ".xaml", ExportFormatKind.FixedLayout, Web),
        new(ExportFormat.Png, ".png", ExportFormatKind.PerSlide, Rendering),
        new(ExportFormat.Jpeg, ".jpg", ExportFormatKind.PerSlide, Rendering),
        new(ExportFormat.Bmp, ".bmp", ExportFormatKind.PerSlide, Rendering),
        new(ExportFormat.Svg, ".svg", ExportFormatKind.PerSlide, Svg),
        new(ExportFormat.Emf, ".emf", ExportFormatKind.PerSlide, Svg),
        new(ExportFormat.TiffPerSlide, ".tiff", ExportFormatKind.PerSlide, Rendering),
        new(ExportFormat.GifPerSlide, ".gif", ExportFormatKind.PerSlide, Rendering),
        new(ExportFormat.Text, ".txt", ExportFormatKind.Text, Conversion),
    ];

    // Html5, TiffPerSlide and GifPerSlide share an extension with another format and are only made when they are asked for by name.
    private static readonly KeyValuePair<string, ExportFormat>[] s_extensions =
    [
        .. s_rows
            .Where(static row => row.Format is not (ExportFormat.Html5 or ExportFormat.TiffPerSlide or ExportFormat.GifPerSlide))
            .Select(static row => KeyValuePair.Create(row.Extension, row.Format)),
        KeyValuePair.Create(".oxps", ExportFormat.Xps),
        KeyValuePair.Create(".tif", ExportFormat.Tiff),
        KeyValuePair.Create(".htm", ExportFormat.Html),
        KeyValuePair.Create(".markdown", ExportFormat.Markdown),
        KeyValuePair.Create(".jpeg", ExportFormat.Jpeg),
    ];

    private static readonly FrozenDictionary<string, ExportFormat> s_byExtension = s_extensions.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds the format of an extension, whatever its case. <c>.tif</c> and <c>.gif</c> are the formats of one file for all slides.</summary>
    /// <param name="extension">The extension, with or without its dot, such as <c>.pdf</c>.</param>
    /// <returns>The format.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="extension"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">The format is out of scope, such as <c>.swf</c>; the message names alternatives.</exception>
    /// <exception cref="UnsupportedFormatException">No format has the extension; the message lists those that have one.</exception>
    public static ExportFormat FromExtension(string extension)
    {
        if (TryFromExtension(extension, out ExportFormat format))
        {
            return format;
        }

        string name = extension.TrimStart('.');
        if (OutOfScopeRegister.TryFind(name, out OutOfScopeItem? item))
        {
            throw new FeatureNotSupportedException(item.ExceptionCode(FormatErrorCodes.Write), item.RefusalMessage("PowerSharp cannot write the format '" + MessageText.Sanitize(name) + "': " + item.Name + " is out of scope"));
        }

        throw new UnsupportedFormatException(
            FormatErrorCodes.Write,
            "No format is written with the extension '" + MessageText.Sanitize(extension) + "'. The extensions are " + string.Join(", ", s_extensions.Select(static pair => pair.Key)) + ".");
    }

    /// <summary>Finds the format of an extension, whatever its case.</summary>
    /// <param name="extension">The extension, with or without its dot.</param>
    /// <param name="format">The format, or the default value when there is none.</param>
    /// <returns><see langword="true"/> when a format has the extension.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="extension"/> is <see langword="null"/>.</exception>
    public static bool TryFromExtension(string extension, out ExportFormat format)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return s_byExtension.TryGetValue(extension.StartsWith('.') ? extension : "." + extension, out format);
    }

    /// <summary>Gets the extension that files of a format get, with its dot.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The extension in lower case, such as <c>.pdf</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not defined.</exception>
    public static string GetDefaultExtension(ExportFormat format)
    {
        return Find(format).Extension;
    }

    /// <summary>Gets what a format makes of a presentation.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The kind.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not defined.</exception>
    public static ExportFormatKind GetKind(ExportFormat format)
    {
        return Find(format).Kind;
    }

    /// <summary>Gets the package that writes a format, for messages and documentation (FR-LOW-007).</summary>
    /// <param name="format">The format.</param>
    /// <returns>The name of the package, such as <c>PowerSharp.Export.Pdf</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not defined.</exception>
    public static string GetPackageName(ExportFormat format)
    {
        return Find(format).Package;
    }

    /// <summary>
    /// Gets the format in which a document that was loaded is saved again (FR-LOW-004): the same format, but <see cref="ExportFormat.Ppt"/> for a file of PowerPoint 95, which
    /// is read and not written.
    /// </summary>
    /// <param name="format">The format of the source.</param>
    /// <returns>The format to save in.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is <see cref="DocumentFormat.Unknown"/> or not defined.</exception>
    public static ExportFormat ToExportFormat(this DocumentFormat format)
    {
        if (format == DocumentFormat.Ppt95)
        {
            return ExportFormat.Ppt;
        }

        foreach (Row row in s_rows)
        {
            if (row.Document == format && format != DocumentFormat.Unknown)
            {
                return row.Format;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not one of a document.");
    }

    /// <summary>Gets the document format of a format whose kind is <see cref="ExportFormatKind.Document"/>, or <see cref="DocumentFormat.Unknown"/>.</summary>
    internal static DocumentFormat ToDocumentFormat(ExportFormat format)
    {
        return Find(format).Document;
    }

    /// <summary>Tells whether a file of the format is a package of the PPTX family.</summary>
    internal static bool IsPackage(ExportFormat format)
    {
        return format is ExportFormat.Pptx or ExportFormat.Pptm or ExportFormat.Ppsx or ExportFormat.Ppsm or ExportFormat.Potx or ExportFormat.Potm;
    }

    private static Row Find(ExportFormat format)
    {
        return (uint)format < (uint)s_rows.Length
            ? s_rows[(int)format]
            : throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not defined.");
    }

    private sealed record Row(ExportFormat Format, string Extension, ExportFormatKind Kind, string Package, DocumentFormat Document = DocumentFormat.Unknown);
}
