// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Order-sensitive and order-insensitive comparison of name lists for the diagnostics tests.</summary>
internal static class NameAssert
{
    public static void InOrder(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    public static void AnyOrder(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEquivalent(expected, actual.ToArray());
    }
}
