// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Conversion;

/// <summary>Gives the name of the file of a slide (spec 34 section 3.2, IR-LOW-003).</summary>
/// <param name="context">The slide and the parts of its name.</param>
/// <returns>The name of the file, without a folder.</returns>
public delegate string OutputNamer(SlideOutputContext context);

/// <summary>What an <see cref="OutputNamer"/> makes a name of.</summary>
/// <param name="Slide">The slide.</param>
/// <param name="Index">The position of the slide in the presentation, from 0.</param>
/// <param name="Number">The position of the slide in the presentation, from 1.</param>
/// <param name="Format">The format of the file.</param>
/// <param name="BaseName">The name of the input without its extension.</param>
/// <param name="Extension">The extension of the format, without a dot.</param>
public readonly record struct SlideOutputContext(Slide Slide, int Index, int Number, ExportFormat Format, string BaseName, string Extension);

/// <summary>Makes the names of the files of a format with one file for each slide, and refuses those that are more than the name of a file (spec 34 sections 4.2 and 8.3, FR-LOW-024).</summary>
internal static class OutputNaming
{
    /// <summary>Checks a pattern.</summary>
    /// <exception cref="ArgumentException">The pattern has a token that does not exist, a brace without its partner or a format that a number cannot have.</exception>
    public static void Validate(string pattern)
    {
        _ = Expand(pattern, index: 0, number: 1, id: 256, "name", "ext");
    }

    /// <summary>Makes the name for a slide.</summary>
    /// <exception cref="ArgumentException">The name is not one of a file in the folder of the output.</exception>
    public static string NameOf(SlideOutputContext context, string pattern, OutputNamer? namer)
    {
        string name = namer is null
            ? Expand(pattern, context.Index, context.Number, context.Slide.Id, context.BaseName, context.Extension)
            : namer(context) ?? throw new ArgumentException("The namer gave no name for a slide.", nameof(namer));
        Check(name);
        return name;
    }

    /// <summary>Refuses a name that is not one of a file in the folder of the output on every platform.</summary>
    public static void Check(string name)
    {
        if (name.Contains('/', StringComparison.Ordinal))
        {
            throw new ArgumentException("The name of an output has a directory separator; it is the name of a file in the folder of the output.", nameof(name));
        }

        if (!ExportPathValidator.TryValidate(name, out string? problem))
        {
            throw new ArgumentException("The name of an output cannot be used. " + problem, nameof(name));
        }
    }

    private static string Expand(string pattern, int index, int number, uint id, string baseName, string extension)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        var name = new StringBuilder();
        for (int at = 0; at < pattern.Length; at++)
        {
            if (pattern[at] == '}')
            {
                throw Invalid("it has a closing brace without an opening one");
            }

            if (pattern[at] != '{')
            {
                _ = name.Append(pattern[at]);
                continue;
            }

            int end = pattern.IndexOf('}', at);
            if (end < 0)
            {
                throw Invalid("it has an opening brace without a closing one");
            }

            string token = pattern[(at + 1)..end];
            int colon = token.IndexOf(':', StringComparison.Ordinal);
            string? format = colon < 0 ? null : token[(colon + 1)..];
            string value = (colon < 0 ? token : token[..colon]) switch
            {
                "index" => Number(index, format),
                "number" => Number(number, format),
                "id" => Number(id, format),
                "name" when format is null => baseName,
                "ext" when format is null => extension,
                _ => throw Invalid("a token is {name}, {index}, {number}, {id} or {ext}, and the numbers alone have a format"),
            };
            _ = name.Append(value);
            at = end;
        }

        return name.ToString();
    }

    private static string Number(IFormattable value, string? format)
    {
        // A format such as D999999999 would make a name of that many digits.
        if (format is { Length: > 20 } || (format is { Length: > 3 } && char.IsAsciiLetter(format[0])))
        {
            throw Invalid("the format of a number is too long");
        }

        try
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            throw Invalid("a number does not have the format");
        }
    }

    private static ArgumentException Invalid(string reason)
    {
        return new ArgumentException("The name pattern of the outputs is not valid: " + reason + ".");
    }
}
