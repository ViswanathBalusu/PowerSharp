// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a drawn chart may contain besides paths and text.</summary>
/// <param name="ElementRef">The ref of the frame.</param>
/// <param name="AllowsImages">Whether an element of the chart is filled with a picture, or the stored picture of the chart was drawn.</param>
/// <param name="AllowsEffects">Whether an element of the chart has effects.</param>
internal readonly record struct ChartVectorRule(string ElementRef, bool AllowsImages, bool AllowsEffects);

/// <summary>Checks that charts are drawn as shapes and text (T17.02.05, FR-CHR-215): an image stands only for a picture of the file, and a layer has effects only where the chart declares some.</summary>
internal static class ChartVectorGuard
{
    /// <summary>Checks the charts of a finished page in debug builds.</summary>
    [Conditional("DEBUG")]
    internal static void Verify(DisplayList list, IReadOnlyList<ChartVectorRule> charts)
    {
        ArgumentNullException.ThrowIfNull(charts);
        foreach (ChartVectorRule chart in charts)
        {
            string? violation = Find(list, chart);
            Debug.Assert(violation is null, violation);
        }
    }

    /// <summary>Gets what breaks the rule, or <see langword="null"/>.</summary>
    internal static string? Find(DisplayList list, ChartVectorRule rule)
    {
        ArgumentNullException.ThrowIfNull(list);
        int depth = 0;
        ReadOnlySpan<Command> commands = list.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            switch (commands[i].Opcode)
            {
                case Opcode.BeginElement when depth > 0 || commands[i].AsBeginElement(list.Payloads).ElementRef == rule.ElementRef:
                    depth++;
                    break;
                case Opcode.EndElement when depth > 0:
                    depth--;
                    break;
                default:
                    if (depth > 0 && Check(list, commands[i], list.Payloads, rule) is { } violation)
                    {
                        return violation;
                    }

                    break;
            }
        }

        return null;
    }

    private static string? Check(DisplayList list, Command command, CommandPayloads payloads, ChartVectorRule rule)
    {
        switch (command.Opcode)
        {
            case Opcode.DrawImage when !rule.AllowsImages:
                return "The chart " + rule.ElementRef + " draws an image that is no picture of the file.";
            case Opcode.PushLayer when !rule.AllowsEffects && command.AsPushLayer(payloads).Parameters.Effects is { IsEmpty: false }:
                return "The chart " + rule.ElementRef + " has a layer with effects that no element of it declares.";
            case Opcode.DrawList:
                SubList nested = list.Resources[command.AsDrawList(payloads).SubList];
                foreach (Command inner in nested.Commands)
                {
                    if (Check(list, inner, nested.Payloads, rule) is { } violation)
                    {
                        return violation;
                    }
                }

                return null;
            default:
                return null;
        }
    }
}
