// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>Reads arrays of numbers.</summary>
internal static class PdfNumbers
{
    /// <summary>Reads an array.</summary>
    /// <param name="value">The array or a reference to it.</param>
    /// <param name="resolve">Resolves references.</param>
    /// <returns>The numbers, or <see langword="null"/> when the value is not an array of finite numbers.</returns>
    public static double[]? Read(PdfObject? value, Func<PdfObject?, PdfObject> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        if (resolve(value) is not PdfArray array)
        {
            return null;
        }

        double[] numbers = new double[array.Count];
        for (int i = 0; i < numbers.Length; i++)
        {
            if (resolve(array[i]).AsNumber() is not { } number || !double.IsFinite(number))
            {
                return null;
            }

            numbers[i] = number;
        }

        return numbers;
    }
}
