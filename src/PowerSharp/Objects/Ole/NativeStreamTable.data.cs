// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Objects;

/// <content>The native-stream table of spec 15 section 6.7, and the document types of embedded packages.</content>
internal static partial class NativeDataExtractor
{
    // ProgID (with or without a version behind it) to the stream that holds the file and its extension.
    private static readonly (string ProgId, string Stream, string Extension)[] s_nativeStreams =
    [
        ("AcroExch.Document", "CONTENTS", "pdf"),
    ];

    // Storage-based documents: the compound file is the document.
    private static readonly FrozenDictionary<string, string> s_storageDocuments = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
    {
        ["Excel.Sheet.8"] = "xls",
        ["Word.Document.8"] = "doc",
        ["PowerPoint.Show.8"] = "ppt",
    }.ToFrozenDictionary(System.StringComparer.OrdinalIgnoreCase);
}
