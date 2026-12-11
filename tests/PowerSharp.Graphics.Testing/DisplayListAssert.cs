// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Commands;

namespace PowerSharp.Graphics.Testing;

/// <summary>Assertions over the command stream of a <see cref="DisplayList"/>, with failure messages that show the whole opcode sequence.</summary>
public static class DisplayListAssert
{
    /// <summary>Gets the opcodes of a display list's commands in order.</summary>
    /// <param name="list">The display list.</param>
    /// <returns>A new array with one opcode per command.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    public static Opcode[] Opcodes(DisplayList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        ReadOnlySpan<Command> commands = list.Commands;
        var opcodes = new Opcode[commands.Length];
        for (int i = 0; i < commands.Length; i++)
        {
            opcodes[i] = commands[i].Opcode;
        }

        return opcodes;
    }

    /// <summary>Fails the test unless the display list's commands have exactly the expected opcodes, in order.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="expected">The expected opcodes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    /// <exception cref="AssertFailedException">The sequences differ; the message names the first difference and shows both sequences.</exception>
    public static void HasOpcodes(DisplayList list, params ReadOnlySpan<Opcode> expected)
    {
        Opcode[] actual = Opcodes(list);
        int common = Math.Min(actual.Length, expected.Length);
        int first = 0;
        while (first < common && actual[first] == expected[first])
        {
            first++;
        }

        if (first == common && actual.Length == expected.Length)
        {
            return;
        }

        Assert.Fail(
            $"The opcodes differ at index {first}.{Environment.NewLine}" +
            $"Expected ({expected.Length}): {string.Join(", ", expected.ToArray())}{Environment.NewLine}" +
            $"Actual   ({actual.Length}): {string.Join(", ", actual)}");
    }
}
