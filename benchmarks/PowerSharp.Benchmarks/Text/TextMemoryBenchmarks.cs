// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Benchmarks.Text;

/// <summary>Measures the managed bytes of a run and of its declared properties against NFR-TXT-003 (T11.26.02).</summary>
public static class TextMemoryBenchmarks
{
    /// <summary>The budget of one run with its properties, without the text, in bytes.</summary>
    public const double RunBudgetBytes = 160;

    /// <summary>The budget of a run-properties object with up to four declared values, in bytes.</summary>
    public const double PropertiesBudgetBytes = 120;

    /// <summary>Keeps <paramref name="count"/> objects of each kind and divides the bytes that the heap grew by.</summary>
    /// <param name="count">The number of objects.</param>
    /// <returns>The bytes per object.</returns>
    public static TextMemoryResult Measure(int count = 10_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var font = new TextFont("Arial");
        return new TextMemoryResult(
            Size(count, static () => new Run("text")),
            Size(count, static () => new RunProperties()),
            Size(count, static () => new RunProperties { Size = Length.FromPoints(12), Bold = true, Italic = true, Underline = TextUnderline.Single }),
            Size(count, () => new RunProperties { Size = Length.FromPoints(12), Bold = true, Language = "en-US", Latin = font }),
            Size(count, () => new RunProperties { Language = "en-US", AlternateLanguage = "de-DE", Latin = font, EastAsian = font }));
    }

    private static double Size(int count, Func<object> create)
    {
        object[] keep = new object[count];
        long before = GC.GetTotalMemory(forceFullCollection: true);
        for (int i = 0; i < count; i++)
        {
            keep[i] = create();
        }

        long after = GC.GetTotalMemory(forceFullCollection: true);
        GC.KeepAlive(keep);
        return (after - before) / (double)count;
    }
}

/// <summary>The result of <see cref="TextMemoryBenchmarks.Measure"/>, all in bytes per object.</summary>
/// <param name="Run">A run without declared properties, its properties object included, its text not.</param>
/// <param name="Empty">Properties that declare nothing.</param>
/// <param name="FourPacked">Properties with four values that are packed: size, bold, italic, underline.</param>
/// <param name="FourMixed">Properties with size, bold, language and Latin font, without the language string and the font.</param>
/// <param name="FourReferences">Properties with four values that are objects, without those objects.</param>
public readonly record struct TextMemoryResult(double Run, double Empty, double FourPacked, double FourMixed, double FourReferences)
{
    /// <summary>Gets a value indicating whether every size is within its budget.</summary>
    public bool WithinBudget => Run < TextMemoryBenchmarks.RunBudgetBytes && Math.Max(FourPacked, Math.Max(FourMixed, FourReferences)) < TextMemoryBenchmarks.PropertiesBudgetBytes;
}
