// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Graphics.Debug;

namespace PowerSharp.Graphics.Testing.Parity;

/// <summary>A command that two backends draw differently.</summary>
/// <param name="Index">The index of the command in the list.</param>
/// <param name="Text">The command and the resources that it uses for the first time, in the text form of <see cref="DisplayListTextWriter"/>.</param>
/// <param name="Comparison">The metrics of the page up to and with this command.</param>
public sealed record DifferingCommand(int Index, string Text, string Comparison)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"The outputs differ from command {Index} on ({Comparison}):{Environment.NewLine}{Text}");
    }
}

/// <summary>Finds the command that makes the output of two backends differ, by rendering prefixes of the list (T36.07.02, FR-TST-262).</summary>
public static class CommandBisector
{
    // Up to this many commands every prefix is rendered, which finds the first command for certain.
    private const int LinearLimit = 32;

    /// <summary>Finds the first command after which the outputs exceed the tolerance.</summary>
    /// <param name="page">A page whose outputs differ.</param>
    /// <param name="dpi">The resolution.</param>
    /// <param name="reference">The reference.</param>
    /// <param name="candidate">The other backend.</param>
    /// <returns>
    /// The command, or <see langword="null"/> when the page has no difference or already the empty page has one, as with another background or size. In a list of more
    /// than 32 commands a later command can cover an earlier difference; then the result is a command where the outputs change from equal to different, not always the first.
    /// </returns>
    public static DifferingCommand? FindFirst(DisplayList page, float dpi, IParityBackend reference, IParityBackend candidate)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(candidate);
        ParityResult Compare(int count)
        {
            DisplayList prefix = DisplayListSlice.Prefix(page, count);
            return ParityHarness.CompareImages("prefix", 1, reference.Render(prefix, dpi), candidate.Render(prefix, dpi));
        }

        int count = page.CommandCount;
        if (!Compare(0).Passed || Compare(count).Passed)
        {
            return null;
        }

        int same = 0;
        int different = count;
        if (count <= LinearLimit)
        {
            different = Enumerable.Range(1, count).First(length => !Compare(length).Passed);
        }
        else
        {
            while (different - same > 1)
            {
                int middle = (same + different) / 2;
                if (Compare(middle).Passed)
                {
                    same = middle;
                }
                else
                {
                    different = middle;
                }
            }
        }

        return new DifferingCommand(different - 1, Describe(page, different - 1), Compare(different).Message!);
    }

    // The lines that the command adds to the text of the prefix before it.
    private static string Describe(DisplayList page, int index)
    {
        string[] before = Lines(DisplayListSlice.Prefix(page, index));
        string[] after = Lines(DisplayListSlice.Prefix(page, index + 1));
        int start = 0;
        while (start < before.Length && start < after.Length && before[start] == after[start])
        {
            start++;
        }

        int end = 0;
        while (end < before.Length - start && end < after.Length - start && before[^(end + 1)] == after[^(end + 1)])
        {
            end++;
        }

        string text = string.Join(Environment.NewLine, after[start..^end]);
        return text.Length > 0 ? text : page.Commands[index].Opcode.ToString();
    }

    private static string[] Lines(DisplayList list)
    {
        return DisplayListTextWriter.ToText(list).TrimEnd('\n').Split('\n');
    }
}
