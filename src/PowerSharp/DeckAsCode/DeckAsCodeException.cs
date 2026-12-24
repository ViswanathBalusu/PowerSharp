// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.DeckAsCode;

/// <summary>The files of a deck as code are not what the format allows (<c>PSA4012</c>, spec 40 FR-ENH-023, FR-ENH-406). No deck has been made.</summary>
public sealed class DeckAsCodeException : PowerSharpException
{
    private DeckAsCodeException(string? file, string pointer, string reason, Exception? innerException)
        : base(DiagnosticCode.Parse("PSA4012", CultureInfo.InvariantCulture), (file is null ? "The deck as code" : MessageText.Sanitize(file)) + (pointer.Length == 0 ? string.Empty : " at " + MessageText.Sanitize(pointer)) + ": " + MessageText.Sanitize(reason), null, innerException)
    {
        File = file;
        JsonPointer = pointer;
    }

    /// <summary>Gets the file with its path in the folder, such as <c>slides/0001-256.json</c>, or <see langword="null"/> for the document of a single-file deck.</summary>
    public string? File { get; }

    /// <summary>Gets the JSON Pointer of the place in the file; empty for the whole of it.</summary>
    public string JsonPointer { get; }

    /// <summary>Makes the exception. An import has no diagnostics sink, so this is the only report of the problem.</summary>
    internal static DeckAsCodeException Create(string? file, string pointer, string reason, Exception? innerException = null)
    {
        return new DeckAsCodeException(file, pointer, reason, innerException);
    }
}
