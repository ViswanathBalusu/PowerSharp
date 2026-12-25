// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PowerSharp.Ai.Embeddings;

/// <summary>Checks and scales vectors (FR-AIS-060, T39.13.03).</summary>
internal static class VectorChecks
{
    /// <summary>Finds what is wrong with vectors that have to be comparable.</summary>
    /// <param name="vectors">The vectors.</param>
    /// <param name="dimensions">How many dimensions they have to have, or <see langword="null"/> for as many as the first one.</param>
    /// <returns>The first error, or <see langword="null"/>.</returns>
    internal static string? FindError(IReadOnlyList<ReadOnlyMemory<float>> vectors, int? dimensions)
    {
        for (int i = 0; i < vectors.Count; i++)
        {
            int expected = dimensions ?? vectors[0].Length;
            if (vectors[i].Length != expected || expected == 0)
            {
                return string.Create(CultureInfo.InvariantCulture, $"Vector {i} has {vectors[i].Length} dimensions. Expected: {Math.Max(expected, 1)}{(dimensions is null && expected > 0 ? ", as the first one" : string.Empty)}.");
            }

            if (vectors[i].Span.ContainsAnyExceptInRange(float.MinValue, float.MaxValue))
            {
                return string.Create(CultureInfo.InvariantCulture, $"Vector {i} has a number that is not finite.");
            }
        }

        return null;
    }

    /// <summary>Scales a vector to the length 1. One that has only zeros stays as it is.</summary>
    internal static ReadOnlyMemory<float> Normalize(ReadOnlyMemory<float> vector)
    {
        double length = Math.Sqrt(Dot(vector.Span, vector.Span));
        if (length == 0)
        {
            return vector;
        }

        float[] scaled = new float[vector.Length];
        for (int i = 0; i < scaled.Length; i++)
        {
            scaled[i] = (float)(vector.Span[i] / length);
        }

        return scaled;
    }

    /// <summary>Compares two vectors of the same length by their angle: 1 for the same direction, 0 when one has only zeros.</summary>
    internal static double Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double lengths = Math.Sqrt(Dot(a, a)) * Math.Sqrt(Dot(b, b));
        return lengths == 0 ? 0 : Math.Clamp(Dot(a, b) / lengths, -1, 1);
    }

    // One after the other in double, so that every machine gets the same sum.
    private static double Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            sum += (double)a[i] * b[i];
        }

        return sum;
    }
}
