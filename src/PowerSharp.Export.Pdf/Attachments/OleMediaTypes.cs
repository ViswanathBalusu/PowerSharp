// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Export.Pdf.Attachments;

/// <summary>The media type and the file extension of embedded OLE data by its ProgID (spec 27 section 6.14).</summary>
internal static class OleMediaTypes
{
    /// <summary>The media type of data of an unknown kind.</summary>
    public const string Default = "application/octet-stream";

    private const string OfficeOpenXml = "application/vnd.openxmlformats-officedocument.";

    /// <summary>Gets the type of the data of an OLE object.</summary>
    /// <param name="progId">The ProgID of the object, for example <c>Excel.Sheet.12</c>, or <see langword="null"/>.</param>
    /// <param name="packagedFileName">The name of the file in an OLE package, or <see langword="null"/>.</param>
    /// <returns>The media type and the extension with its period.</returns>
    public static (string MediaType, string Extension) Get(string? progId, string? packagedFileName = null)
    {
        if (string.Equals(progId, "Package", StringComparison.OrdinalIgnoreCase))
        {
            string extension = Path.GetExtension(packagedFileName) ?? "";
            return extension.Length > 1 ? (FromExtension(extension), extension.ToLowerInvariant()) : (Default, ".bin");
        }

        string? known = progId?.ToUpperInvariant() switch
        {
            "EXCEL.SHEET.12" => ".xlsx",
            "WORD.DOCUMENT.12" => ".docx",
            "POWERPOINT.SHOW.12" => ".pptx",
            _ => null,
        };
        return known is null ? (Default, ".bin") : (FromExtension(known), known);
    }

    // The registrations of the IANA for the kinds of files that packages usually hold.
    private static string FromExtension(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            ".xlsx" => OfficeOpenXml + "spreadsheetml.sheet",
            ".docx" => OfficeOpenXml + "wordprocessingml.document",
            ".pptx" => OfficeOpenXml + "presentationml.presentation",
            ".pdf" => "application/pdf",
            ".zip" => "application/zip",
            ".json" => "application/json",
            ".xml" => "application/xml",
            ".txt" => "text/plain",
            ".csv" => "text/csv",
            ".htm" or ".html" => "text/html",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => Default,
        };
    }
}
