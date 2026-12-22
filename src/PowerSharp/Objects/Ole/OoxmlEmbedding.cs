// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Objects;

/// <summary>The OOXML documents that are embedded as package parts, with the programmatic identifiers of SR-MED-028 (FR-MED-095).</summary>
internal static class OoxmlEmbedding
{
    private const string OpenXml = "application/vnd.openxmlformats-officedocument.";

    private static readonly (string ProgId, string ContentType, string Extension)[] s_types =
    [
        ("Word.Document.12", OpenXml + "wordprocessingml.document", "docx"),
        ("Word.DocumentMacroEnabled.12", "application/vnd.ms-word.document.macroEnabled.12", "docm"),
        ("Excel.Sheet.12", OpenXml + "spreadsheetml.sheet", "xlsx"),
        ("Excel.SheetMacroEnabled.12", "application/vnd.ms-excel.sheet.macroEnabled.12", "xlsm"),
        ("PowerPoint.Show.12", OpenXml + "presentationml.presentation", "pptx"),
        ("PowerPoint.ShowMacroEnabled.12", "application/vnd.ms-powerpoint.presentation.macroEnabled.12", "pptm"),
    ];

    /// <summary>Gets the type of a file that is a ZIP package and is named one of the document types by its content type or, without one that is known, by its extension.</summary>
    /// <param name="data">The file.</param>
    /// <param name="fileName">Its name.</param>
    /// <param name="contentType">Its content type, or <see langword="null"/>.</param>
    /// <returns>The type, or <see langword="null"/> for a file that becomes a <c>Package</c> object.</returns>
    internal static (string ProgId, string ContentType, string Extension)? Detect(ReadOnlySpan<byte> data, string fileName, string? contentType)
    {
        if (!data.StartsWith("PK\u0003\u0004"u8))
        {
            return null;
        }

        foreach ((string ProgId, string ContentType, string Extension) type in s_types)
        {
            if (string.Equals(type.ContentType, contentType, StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        string extension = Path.GetExtension(fileName).TrimStart('.');
        foreach ((string ProgId, string ContentType, string Extension) type in s_types)
        {
            if (string.Equals(type.Extension, extension, StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>Gets the extension of a document content type.</summary>
    /// <param name="contentType">The content type.</param>
    /// <returns>The extension without a dot, or <see langword="null"/>.</returns>
    internal static string? ExtensionOf(string? contentType)
    {
        foreach ((_, string type, string extension) in s_types)
        {
            if (string.Equals(type, contentType, StringComparison.OrdinalIgnoreCase))
            {
                return extension;
            }
        }

        return null;
    }
}
