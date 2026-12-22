// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace GateCulture;

internal static class Probe
{
    internal static string Upper(string value)
    {
        return value.ToUpper(); // CA1304
    }

    internal static int Number(string value)
    {
        return int.Parse(value); // CA1305
    }

    internal static bool HasDash(string value)
    {
        return value.Contains('-'); // CA1307
    }

    internal static bool Same(string left, string right)
    {
        return string.Equals(left, right, StringComparison.InvariantCulture); // CA1309
    }

    internal static bool IsNegative(string value)
    {
        return value.StartsWith("-"); // CA1310
    }
}