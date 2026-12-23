// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>One command of an enhanced path with the parameters of one repetition.</summary>
/// <param name="Command">The letter.</param>
/// <param name="First">The index of the first parameter in <see cref="EnhancedPath.Parameters"/>.</param>
/// <param name="Repetition">How often the letter stands for a command already, 0 for the first: the quadrants of one letter take turns.</param>
internal readonly record struct EnhancedPathCommand(char Command, int First, int Repetition);

/// <summary>A <c>draw:enhanced-path</c> in parts.</summary>
/// <param name="Commands">The commands.</param>
/// <param name="Parameters">The parameters of all commands: numbers, modifiers, equations and constants.</param>
/// <param name="IsComplete">Whether the whole text was understood; what stands before the first mistake is kept.</param>
internal sealed record EnhancedPath(IReadOnlyList<EnhancedPathCommand> Commands, IReadOnlyList<OdfExpression> Parameters, bool IsComplete);

/// <summary>
/// Reads a <c>draw:enhanced-path</c> (FR-ODP-142): the commands <c>M L C Z N F S T U A B W V X Y Q</c>, each with one or more groups of parameters, and
/// lists of parameters as text areas, glue points and handles have them. A parameter is a number, a modifier (<c>$0</c>), an equation (<c>?f0</c>) or a
/// constant (<c>right</c>).
/// </summary>
internal static class EnhancedPathParser
{
    /// <summary>Gets the number of parameters of a command.</summary>
    /// <param name="command">The letter.</param>
    /// <returns>The number, or -1 for a letter that is no command.</returns>
    public static int ParameterCount(char command)
    {
        return command switch
        {
            'M' or 'L' or 'X' or 'Y' => 2,
            'Q' => 4,
            'C' or 'T' or 'U' => 6,
            'A' or 'B' or 'W' or 'V' => 8,
            'Z' or 'N' or 'F' or 'S' => 0,
            _ => -1,
        };
    }

    /// <summary>Reads a path.</summary>
    /// <param name="text">The text.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="reporter">Where an exceeded limit is reported.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <returns>The commands up to the first mistake.</returns>
    /// <exception cref="ResourceLimitExceededException">There are more commands than <see cref="OdpLimits.MaxEnhancedPathCommandsPerShape"/> (PS0511).</exception>
    public static EnhancedPath Parse(string? text, OdpLimits limits, DiagnosticsReporter reporter, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(reporter);
        var commands = new List<EnhancedPathCommand>();
        var parameters = new List<OdfExpression>();
        ReadOnlySpan<char> rest = text;
        while (true)
        {
            rest = SkipSeparators(rest);
            if (rest.IsEmpty)
            {
                return new EnhancedPath(commands, parameters, true);
            }

            char command = rest[0];
            int count = ParameterCount(command);
            if (count < 0)
            {
                return new EnhancedPath(commands, parameters, false);
            }

            rest = SkipSeparators(rest[1..]);
            if (count > 0 && rest.IsEmpty)
            {
                // LibreOffice writes paths that end in a letter without parameters.
                return new EnhancedPath(commands, parameters, true);
            }

            int repetition = 0;
            do
            {
                int first = parameters.Count;
                for (int i = 0; i < count; i++)
                {
                    if (!TryReadParameter(ref rest, out OdfExpression parameter))
                    {
                        parameters.RemoveRange(first, parameters.Count - first);
                        return new EnhancedPath(commands, parameters, false);
                    }

                    parameters.Add(parameter);
                }

                limits.RequireEnhancedPathCommands(reporter, commands.Count + 1L, location);

                // More points after the first of a move are lines to them.
                commands.Add(new EnhancedPathCommand(command == 'M' && repetition > 0 ? 'L' : command, first, repetition));
                repetition++;
                rest = SkipSeparators(rest);
            }
            while (count > 0 && !rest.IsEmpty && ParameterCount(rest[0]) < 0);
        }
    }

    /// <summary>Reads a list of parameters, such as the value of <c>draw:text-areas</c>.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <param name="maxCount">The most parameters that are read.</param>
    /// <returns>The parameters up to the first mistake.</returns>
    public static List<OdfExpression> ParseList(string? text, int maxCount)
    {
        var parameters = new List<OdfExpression>();
        ReadOnlySpan<char> rest = text;
        while (parameters.Count < maxCount && TryReadParameter(ref rest, out OdfExpression parameter))
        {
            parameters.Add(parameter);
        }

        return parameters;
    }

    private static bool TryReadParameter(ref ReadOnlySpan<char> text, out OdfExpression parameter)
    {
        parameter = null!;
        text = SkipSeparators(text);
        if (text.IsEmpty)
        {
            return false;
        }

        if (text[0] is '$' or '?')
        {
            int length = OdfGeometryText.NameLength(text[1..]);
            ReadOnlySpan<char> name = text.Slice(1, length);
            if (length == 0)
            {
                return false;
            }

            if (text[0] == '?')
            {
                parameter = new OdfExpression(OdfExpressionKind.Equation) { Name = name.ToString() };
            }
            else if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                parameter = new OdfExpression(OdfExpressionKind.Modifier) { Index = index };
            }
            else
            {
                return false;
            }

            text = text[(length + 1)..];
            return true;
        }

        if (char.IsAsciiLetterLower(text[0]))
        {
            int length = OdfGeometryText.NameLength(text);
            if (!OdfFormulaParser.TryGetConstant(text[..length], out OdfGeometryConstant constant))
            {
                return false;
            }

            parameter = new OdfExpression(OdfExpressionKind.Constant) { Constant = constant };
            text = text[length..];
            return true;
        }

        int sign = text[0] is '+' or '-' ? 1 : 0;
        int digits = OdfGeometryText.NumberLength(text[sign..]);
        if (digits == 0
            || !double.TryParse(text[..(sign + digits)], NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            || !double.IsFinite(number))
        {
            return false;
        }

        parameter = OdfExpression.Of(number);
        text = text[(sign + digits)..];
        return true;
    }

    private static ReadOnlySpan<char> SkipSeparators(ReadOnlySpan<char> text)
    {
        return text.TrimStart(" \t\r\n,");
    }
}
