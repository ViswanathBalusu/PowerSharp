// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Vba;

/// <summary>
/// Lists the public procedures of the standard modules of a <see cref="VbaProject"/> by a lightweight, line-based
/// scan of the module source (FR-VBA-142). The scan never compiles, runs or instantiates anything (FR-VBA-182).
/// </summary>
/// <remarks>
/// <para>
/// The scan is a heuristic, not a VBA parser (spec 33 FR-VBA-167 applies the same stance to the risk report). It
/// recognizes a declaration at the start of a logical line: an optional <c>Public</c>, <c>Private</c> or
/// <c>Friend</c>, an optional <c>Static</c>, then <c>Sub</c> or <c>Function</c>. A procedure without a scope keyword is
/// public. A line that ends in whitespace followed by an underscore continues on the next line, comments included.
/// Declarations of <c>Declare</c> statements and <c>Property</c> procedures are not macros. Procedures of class,
/// document and designer modules are not listed. <c>#If</c> branches are not evaluated: when a procedure name is
/// declared more than once in a module (compared case-insensitively), the first declaration is listed.
/// </para>
/// <para>
/// <c>Option Private Module</c> and the <c>MODULEPRIVATE</c> record are not honoured: the procedures stay listed.
/// </para>
/// </remarks>
public static class MacroEnumerator
{
    // FR-VBA-161: the auto-execution names that apply to procedures of standard modules. The event handlers of
    // document and class modules (Document_Open, *_Activate, App_*) cannot occur in a standard module.
    private static readonly FrozenSet<string> s_autoRunNames = FrozenSet.ToFrozenSet(
        ["Auto_Open", "Auto_Close", "Auto_Exec", "AutoExec", "OnSlideShowPageChange", "OnSlideShowTerminate"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Lists the public procedures of the standard modules of <paramref name="project"/>.</summary>
    /// <param name="project">The project to scan.</param>
    /// <returns>
    /// The macros in module order, then in source order within a module. The list is empty when no standard module
    /// declares a public procedure.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<VbaMacro> Enumerate(VbaProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        var macros = new List<VbaMacro>();
        foreach (VbaModule module in project.Modules)
        {
            if (module.Kind == VbaModuleKind.Standard)
            {
                ScanModule(module, macros);
            }
        }

        return macros.ToArray();
    }

    /// <summary>Gets whether a procedure name is one of the host's auto-run names (FR-VBA-161), compared case-insensitively.</summary>
    /// <param name="name">The procedure name.</param>
    /// <returns><see langword="true"/> for an auto-run name.</returns>
    internal static bool IsAutoRunName(string name)
    {
        return s_autoRunNames.Contains(name);
    }

    private static void ScanModule(VbaModule module, List<VbaMacro> macros)
    {
        ReadOnlySpan<char> text = module.SourceCode;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        StringBuilder? joined = null;
        int position = 0;
        int lineNumber = 0;

        while (position < text.Length)
        {
            int startLine = lineNumber + 1;
            ReadOnlySpan<char> line = NextLine(text, ref position);
            lineNumber++;

            if (!EndsWithContinuation(line, out int contentLength))
            {
                TryAddMacro(line, startLine, module.Name, seen, macros);
                continue;
            }

            // A logical line that spans several physical lines: only a possible declaration is worth joining, the
            // rest is skipped so that a continued comment or statement is never mistaken for a declaration.
            bool candidate = IsCandidate(line);
            if (candidate)
            {
                joined ??= new StringBuilder();
                joined.Clear();
                joined.Append(line[..contentLength]);
            }

            while (position < text.Length)
            {
                line = NextLine(text, ref position);
                lineNumber++;
                bool more = EndsWithContinuation(line, out contentLength);
                if (candidate)
                {
                    joined!.Append(more ? line[..contentLength] : line);
                }

                if (!more)
                {
                    break;
                }
            }

            if (candidate)
            {
                TryAddMacro(joined!.ToString(), startLine, module.Name, seen, macros);
            }
        }
    }

    private static ReadOnlySpan<char> NextLine(ReadOnlySpan<char> text, ref int position)
    {
        ReadOnlySpan<char> rest = text[position..];
        int end = rest.IndexOfAny('\r', '\n');
        if (end < 0)
        {
            position = text.Length;
            return rest;
        }

        ReadOnlySpan<char> line = rest[..end];
        position += end + 1;
        if (rest[end] == '\r' && position < text.Length && text[position] == '\n')
        {
            position++;
        }

        return line;
    }

    // A continuation is whitespace followed by an underscore at the end of the line; trailing whitespace after the
    // underscore is tolerated because the editor trims it.
    private static bool EndsWithContinuation(ReadOnlySpan<char> line, out int contentLength)
    {
        ReadOnlySpan<char> trimmed = line.TrimEnd(" \t");
        if (trimmed.Length > 0 && trimmed[^1] == '_' && (trimmed.Length == 1 || trimmed[^2] is ' ' or '\t'))
        {
            contentLength = trimmed.Length - 1;
            return true;
        }

        contentLength = 0;
        return false;
    }

    private static bool IsCandidate(ReadOnlySpan<char> line)
    {
        int index = 0;
        ReadOnlySpan<char> word = ReadWord(line, ref index);
        return word.Equals("Public", StringComparison.OrdinalIgnoreCase)
            || word.Equals("Private", StringComparison.OrdinalIgnoreCase)
            || word.Equals("Friend", StringComparison.OrdinalIgnoreCase)
            || word.Equals("Static", StringComparison.OrdinalIgnoreCase)
            || word.Equals("Sub", StringComparison.OrdinalIgnoreCase)
            || word.Equals("Function", StringComparison.OrdinalIgnoreCase);
    }

    private static void TryAddMacro(
        ReadOnlySpan<char> line,
        int lineNumber,
        string moduleName,
        HashSet<string> seen,
        List<VbaMacro> macros)
    {
        int index = 0;
        ReadOnlySpan<char> word = ReadWord(line, ref index);

        bool isPublic = true;
        if (word.Equals("Public", StringComparison.OrdinalIgnoreCase))
        {
            word = ReadWord(line, ref index);
        }
        else if (word.Equals("Private", StringComparison.OrdinalIgnoreCase)
            || word.Equals("Friend", StringComparison.OrdinalIgnoreCase))
        {
            isPublic = false;
            word = ReadWord(line, ref index);
        }

        if (word.Equals("Static", StringComparison.OrdinalIgnoreCase))
        {
            word = ReadWord(line, ref index);
        }

        bool isFunction;
        if (word.Equals("Sub", StringComparison.OrdinalIgnoreCase))
        {
            isFunction = false;
        }
        else if (word.Equals("Function", StringComparison.OrdinalIgnoreCase))
        {
            isFunction = true;
        }
        else
        {
            return;
        }

        if (!isPublic)
        {
            return;
        }

        SkipWhitespace(line, ref index);
        string? name = ReadName(line, ref index);
        if (name is null)
        {
            return;
        }

        SkipWhitespace(line, ref index);
        int parameterCount = 0;
        if (index < line.Length && line[index] == '(')
        {
            parameterCount = CountParameters(line[(index + 1)..]);
        }

        if (!seen.Add(name))
        {
            return;
        }

        macros.Add(new VbaMacro(name, moduleName, isFunction, parameterCount, IsAutoRunName(name), lineNumber));
    }

    private static void SkipWhitespace(ReadOnlySpan<char> line, ref int index)
    {
        while (index < line.Length && line[index] is ' ' or '\t')
        {
            index++;
        }
    }

    // Reads the next run of letters, digits and underscores after optional whitespace; empty when none follows.
    private static ReadOnlySpan<char> ReadWord(ReadOnlySpan<char> line, ref int index)
    {
        SkipWhitespace(line, ref index);
        int start = index;
        while (index < line.Length && (char.IsLetterOrDigit(line[index]) || line[index] == '_'))
        {
            index++;
        }

        return line[start..index];
    }

    // The procedure name: an identifier that starts with a letter, or a bracketed name; a type-declaration suffix of
    // a function name is skipped. Returns null when no name is present.
    private static string? ReadName(ReadOnlySpan<char> line, ref int index)
    {
        if (index >= line.Length)
        {
            return null;
        }

        if (line[index] == '[')
        {
            int close = line[(index + 1)..].IndexOf(']');
            if (close <= 0)
            {
                return null;
            }

            string bracketed = line.Slice(index + 1, close).ToString();
            index += close + 2;
            return bracketed;
        }

        if (!char.IsLetter(line[index]))
        {
            return null;
        }

        int start = index;
        while (index < line.Length && (char.IsLetterOrDigit(line[index]) || line[index] == '_'))
        {
            index++;
        }

        string name = line[start..index].ToString();
        if (index < line.Length && line[index] is '%' or '&' or '^' or '!' or '#' or '@' or '$')
        {
            index++;
        }

        return name;
    }

    // Counts the top-level commas of the parameter list that starts after the opening parenthesis. Strings (default
    // values), nested parentheses (array parameters) and bracketed names do not split. An unterminated list counts
    // up to the end of the line.
    private static int CountParameters(ReadOnlySpan<char> afterOpen)
    {
        int commas = 0;
        int depth = 1;
        bool any = false;
        bool inString = false;
        bool inBracket = false;

        foreach (char c in afterOpen)
        {
            if (inString)
            {
                inString = c != '"';
                continue;
            }

            if (inBracket)
            {
                inBracket = c != ']';
                continue;
            }

            switch (c)
            {
                case ' ':
                case '\t':
                    break;
                case '"':
                    inString = true;
                    any = true;
                    break;
                case '[':
                    inBracket = true;
                    any = true;
                    break;
                case '(':
                    depth++;
                    any = true;
                    break;
                case ')':
                    depth--;
                    if (depth == 0)
                    {
                        return any ? commas + 1 : 0;
                    }

                    break;
                case ',':
                    if (depth == 1)
                    {
                        commas++;
                    }

                    any = true;
                    break;
                default:
                    any = true;
                    break;
            }
        }

        return any ? commas + 1 : 0;
    }
}
