// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.Tests.RichText.Numbering;

/// <summary>Compares the labels of a scheme with goldens written by hand: the counting text of each value, then the punctuation.</summary>
internal static class NumberingGoldens
{
    public static void Check(AutoNumberScheme scheme, string prefix, string suffix, int[] values, string[] counts)
    {
        Assert.HasCount(values.Length, counts);
        for (int i = 0; i < values.Length; i++)
        {
            Assert.AreEqual(prefix + counts[i] + suffix, AutoNumberFormatter.Format(scheme, values[i]), scheme + " " + values[i]);
        }
    }
}
