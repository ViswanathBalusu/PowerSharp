// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.AgentInterface;

/// <summary>
/// Writes messages from the <c>{name}</c> templates of the code registry: operation errors (FR-AIX-141) and lint findings (spec 38
/// section 7).
/// </summary>
internal static class CodeMessage
{
    /// <summary>
    /// Replaces each <c>{name}</c> placeholder of a template by the value given for it. The values go in as they are: the caller has
    /// sanitized them (FR-DIA-007).
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="arguments">The values by name; a placeholder without a value stays as it is, and the first value of a name wins.</param>
    /// <returns>The text.</returns>
    internal static string Fill(string template, params ReadOnlySpan<(string Name, string Value)> arguments)
    {
        var builder = new StringBuilder(template.Length);
        int i = 0;
        while (i < template.Length)
        {
            int open = template.IndexOf('{', i);
            int close = open < 0 ? -1 : template.IndexOf('}', open + 1);
            if (close < 0)
            {
                _ = builder.Append(template, i, template.Length - i);
                break;
            }

            _ = builder.Append(template, i, open - i);
            ReadOnlySpan<char> name = template.AsSpan(open + 1, close - open - 1);
            string? value = null;
            foreach ((string Name, string Value) argument in arguments)
            {
                if (name.SequenceEqual(argument.Name))
                {
                    value = argument.Value;
                    break;
                }
            }

            _ = value is null ? builder.Append(template, open, close - open + 1) : builder.Append(value);
            i = close + 1;
        }

        return builder.ToString();
    }
}
