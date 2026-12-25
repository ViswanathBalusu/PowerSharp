// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;

namespace PowerSharp;

/// <summary>What the readers of the JSON chunk of a binary glTF 2.0 model share. Nothing here trusts the kind or the range of a value.</summary>
internal static class GltfJson
{
    /// <summary>The matrix of a node that states none.</summary>
    internal static readonly double[] Identity = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];

    // An array is copied once, because an element of a JSON array is found by walking to it.
    internal static JsonElement[] Items(JsonElement owner, string name)
    {
        return owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out JsonElement items) && items.ValueKind == JsonValueKind.Array ? [.. items.EnumerateArray()] : [];
    }

    internal static bool TryGetIndex(JsonElement owner, string name, int count, out int index)
    {
        index = -1;
        return owner.ValueKind == JsonValueKind.Object
            && owner.TryGetProperty(name, out JsonElement value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out index)
            && index >= 0
            && index < count;
    }

    internal static bool TryGetNumbers(JsonElement owner, string name, Span<double> numbers)
    {
        if (owner.ValueKind != JsonValueKind.Object || !owner.TryGetProperty(name, out JsonElement values) || values.ValueKind != JsonValueKind.Array || values.GetArrayLength() != numbers.Length)
        {
            return false;
        }

        int index = 0;
        foreach (JsonElement value in values.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double number) || !double.IsFinite(number))
            {
                return false;
            }

            numbers[index++] = number;
        }

        return true;
    }

    // glTF 2.0 section 3.5.3: a matrix in column-major order, or translation, rotation (a quaternion x, y, z, w) and scale.
    internal static double[] LocalMatrix(JsonElement node)
    {
        double[] matrix = new double[16];
        if (TryGetNumbers(node, "matrix", matrix))
        {
            return matrix;
        }

        Span<double> move = [0, 0, 0];
        Span<double> turn = [0, 0, 0, 1];
        Span<double> scale = [1, 1, 1];
        if (!TryGetNumbers(node, "translation", move))
        {
            move.Clear();
        }

        if (!TryGetNumbers(node, "rotation", turn))
        {
            turn.Clear();
            turn[3] = 1;
        }

        if (!TryGetNumbers(node, "scale", scale))
        {
            scale.Fill(1);
        }

        (double x, double y, double z, double w) = (turn[0], turn[1], turn[2], turn[3]);
        return
        [
            (1 - (2 * ((y * y) + (z * z)))) * scale[0], 2 * ((x * y) + (z * w)) * scale[0], 2 * ((x * z) - (y * w)) * scale[0], 0,
            2 * ((x * y) - (z * w)) * scale[1], (1 - (2 * ((x * x) + (z * z)))) * scale[1], 2 * ((y * z) + (x * w)) * scale[1], 0,
            2 * ((x * z) + (y * w)) * scale[2], 2 * ((y * z) - (x * w)) * scale[2], (1 - (2 * ((x * x) + (y * y)))) * scale[2], 0,
            move[0], move[1], move[2], 1,
        ];
    }

    internal static double[] Multiply(double[] left, double[] right)
    {
        double[] product = new double[16];
        for (int column = 0; column < 4; column++)
        {
            for (int row = 0; row < 4; row++)
            {
                for (int i = 0; i < 4; i++)
                {
                    product[(column * 4) + row] += left[(i * 4) + row] * right[(column * 4) + i];
                }
            }
        }

        return product;
    }
}
