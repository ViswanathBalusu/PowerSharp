// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The quoting of worksheet names in reference text (spec 16 section 6.11.1, FR-CHM-275): a name is written unquoted only when it consists of
/// letters, digits, <c>_</c> and <c>.</c>, does not start with a digit, and does not look like an A1 or R1C1 reference; every other name is
/// quoted with <c>'</c>, and a <c>'</c> inside it is doubled.
/// </summary>
/// <remarks>
/// <para>
/// Two choices go beyond the text of the spec. A name that starts with <c>.</c> is quoted (the spec rules out a digit as the first character and
/// the name token of section 6.11.1 starts with a letter, <c>_</c> or <c>\</c>). A letters-then-digits name outside the grid, such as
/// <c>XFE1</c> or <c>ABCD1</c>, is a name and not an A1 reference (FR-CHM-301), so it is written unquoted.
/// </para>
/// </remarks>
internal static class SheetNameQuoting
{
    /// <summary>Tells whether a worksheet name must be quoted in reference text.</summary>
    /// <param name="name">The worksheet name.</param>
    /// <returns><see langword="true"/> when the name is empty, starts with a character other than a letter or <c>_</c>, holds a character other than a letter, a digit, <c>_</c> or <c>.</c>, or looks like an A1 or R1C1 reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal static bool RequiresQuotes(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0)
        {
            return true;
        }

        char first = name[0];
        if (!char.IsLetter(first) && first != '_')
        {
            return true;
        }

        foreach (char c in name)
        {
            if (!char.IsLetter(c) && !char.IsAsciiDigit(c) && c != '_' && c != '.')
            {
                return true;
            }
        }

        return CellReferenceReader.IsA1Cell(name) || CellReferenceReader.IsR1C1Reference(name);
    }

    /// <summary>Quotes a worksheet name unconditionally: it is put between <c>'</c> characters, and each <c>'</c> in it is doubled.</summary>
    /// <param name="name">The worksheet name.</param>
    /// <returns>The quoted name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal static string Quote(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var builder = new StringBuilder(name.Length + 2);
        AppendQuoted(builder, name);
        return builder.ToString();
    }

    /// <summary>Writes a worksheet name as reference text needs it: quoted exactly when <see cref="RequiresQuotes(string)"/> says so.</summary>
    /// <param name="name">The worksheet name.</param>
    /// <returns>The name, quoted or not.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal static string Format(string name)
    {
        return RequiresQuotes(name) ? Quote(name) : name;
    }

    /// <summary>Appends a worksheet name as <see cref="Format(string)"/> writes it.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="name">The worksheet name.</param>
    internal static void Append(StringBuilder builder, string name)
    {
        if (RequiresQuotes(name))
        {
            AppendQuoted(builder, name);
        }
        else
        {
            builder.Append(name);
        }
    }

    private static void AppendQuoted(StringBuilder builder, string name)
    {
        builder.Append('\'');
        foreach (char c in name)
        {
            if (c == '\'')
            {
                builder.Append('\'');
            }

            builder.Append(c);
        }

        builder.Append('\'');
    }
}
