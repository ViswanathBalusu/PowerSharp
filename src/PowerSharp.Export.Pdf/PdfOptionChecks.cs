// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Export.Pdf;

/// <summary>The checks that the option records of the PDF export share (IR-PDF-002). Every failure names the property.</summary>
internal static class PdfOptionChecks
{
    internal static void Defined<T>(T value, string property)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(property, value, "The value is not a member of the enumeration.");
        }
    }

    internal static void NotNull(object? value, string property)
    {
        if (value is null)
        {
            throw new ArgumentException("The value must not be null.", property);
        }
    }

    internal static void Range(int value, int minimum, int maximum, string property)
    {
        if (value < minimum || value > maximum)
        {
            throw new ArgumentOutOfRangeException(property, value, string.Create(CultureInfo.InvariantCulture, $"The value must be from {minimum} to {maximum}."));
        }
    }

    // Written so that NaN fails.
    internal static void Range(float value, float minimum, float maximum, string property)
    {
        if (!(value >= minimum && value <= maximum))
        {
            throw new ArgumentOutOfRangeException(property, value, string.Create(CultureInfo.InvariantCulture, $"The value must be from {minimum} to {maximum}."));
        }
    }
}
