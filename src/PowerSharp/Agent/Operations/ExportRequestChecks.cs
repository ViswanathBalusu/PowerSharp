// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Collects what is outside its range in the options of an export request (spec 27 FR-PDF-493). A text that was given is never repeated: it may be a secret in the wrong place.
/// </summary>
/// <param name="errors">Gets the errors.</param>
internal sealed class ExportRequestChecks(ICollection<OpError> errors)
{
    /// <summary>Checks a number.</summary>
    public void Range(double? value, double min, double max, string pointer)
    {
        // Written so that NaN fails.
        if (value is { } number && !(number >= min && number <= max))
        {
            errors.Add(ExportRequestJson.Error(
                PsaCodes.ValueOutOfRange, pointer, "The value is outside its range.",
                [string.Create(CultureInfo.InvariantCulture, $"{min} to {max}")], number.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>Checks the length of a text.</summary>
    public void Text(string? value, int max, string pointer)
    {
        if (value?.Length > max)
        {
            errors.Add(ExportRequestJson.Error(
                PsaCodes.ValueOutOfRange, pointer, "The text is too long.",
                [string.Create(CultureInfo.InvariantCulture, $"at most {max} characters")], string.Create(CultureInfo.InvariantCulture, $"{value.Length} characters")));
        }
    }

    /// <summary>Checks the length of a text whose limit is in bytes of UTF-8.</summary>
    public void Text(string value, int maxBytes, string pointer, string expected)
    {
        int bytes = Encoding.UTF8.GetByteCount(value);
        if (bytes > maxBytes)
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.ValueOutOfRange, pointer, "The text is too long.", [expected], string.Create(CultureInfo.InvariantCulture, $"{bytes} bytes")));
        }
    }

    /// <summary>Checks the number of items of a list.</summary>
    public void Count(int count, int max, string pointer)
    {
        if (count > max)
        {
            errors.Add(ExportRequestJson.Error(
                PsaCodes.ValueOutOfRange, pointer, "The list is too long.",
                [string.Create(CultureInfo.InvariantCulture, $"at most {max} items")], string.Create(CultureInfo.InvariantCulture, $"{count} items")));
        }
    }

    /// <summary>Checks that a text is one of the names.</summary>
    public void Name(string? value, string[] names, string pointer)
    {
        if (value is not null && Array.IndexOf(names, value) < 0)
        {
            Refuse(pointer, "The value is not one of the names.", names);
        }
    }

    /// <summary>Gets the value that a name stands for.</summary>
    /// <param name="value">The name, or <see langword="null"/> when the member is missing.</param>
    /// <param name="names">The names.</param>
    /// <param name="standard">What a missing member means.</param>
    /// <param name="pointer">The place in the request.</param>
    public T Choice<T>(string? value, (string Name, T Value)[] names, T standard, string pointer)
    {
        if (value is null)
        {
            return standard;
        }

        int index = Array.FindIndex(names, item => item.Name == value);
        if (index >= 0)
        {
            return names[index].Value;
        }

        Refuse(pointer, "The value is not one of the names.", [.. names.Select(static item => item.Name)]);
        return standard;
    }

    /// <summary>Adds an error of a value that is not allowed.</summary>
    public void Refuse(string pointer, string detail, IReadOnlyList<string> expected)
    {
        errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, pointer, detail, expected));
    }
}
