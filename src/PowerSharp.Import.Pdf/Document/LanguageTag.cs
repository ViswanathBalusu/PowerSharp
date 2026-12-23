// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>Checks the values of <c>/Lang</c> (ISO 32000-2 section 14.9.2).</summary>
internal static class LanguageTag
{
    /// <summary>The value for text whose language is not known. It hides the languages around it.</summary>
    public const string Unknown = "";

    private const int MaxLength = 35;
    private const int MaxPart = 8;

    /// <summary>Checks the form of a language tag of BCP 47; files can hold anything here.</summary>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The tag, <see cref="Unknown"/>, or <see langword="null"/> when there is none or it is not valid.</returns>
    public static string? Check(string? value)
    {
        string? tag = value?.Trim();
        if (tag is null or Unknown)
        {
            return tag;
        }

        if (tag.Length is < 2 or > MaxLength)
        {
            return null;
        }

        string[] parts = tag.Split('-');
        return parts[0].Length is >= 2 and <= MaxPart && parts[0].All(char.IsAsciiLetter) && parts.All(static part => part.Length is >= 1 and <= MaxPart && part.All(char.IsAsciiLetterOrDigit)) ? tag : null;
    }
}
