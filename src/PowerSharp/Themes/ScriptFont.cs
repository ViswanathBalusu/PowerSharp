// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Themes;

/// <summary>
/// The typeface that a theme font collection uses for one script (<c>a:font@script@typeface</c>; spec 08 section 3.3, FR-THM-042).
/// </summary>
/// <remarks>
/// The script is an ISO 15924 code of four letters, such as <c>Jpan</c> or <c>Arab</c>, or one of the pseudo-scripts that Office
/// writes, <c>Viet</c> and <c>Uigh</c>. Codes are compared ignoring case and are kept in the spelling that was first written. A value
/// that is not four letters is kept too (<see cref="HasValidCode"/> is then <see langword="false"/>), and reading a file that holds
/// one reports <c>PS0808</c>.
/// </remarks>
/// <param name="Script">The script code as written.</param>
/// <param name="Typeface">The typeface name; may be empty.</param>
public readonly record struct ScriptFont(string Script, string Typeface)
{
    /// <summary>Gets a value indicating whether <see cref="Script"/> is a four-letter code (ASCII letters only).</summary>
    public bool HasValidCode => IsValidCode(Script);

    /// <summary>Returns whether <paramref name="script"/> has the form of an ISO 15924 code: exactly four ASCII letters.</summary>
    /// <param name="script">The code to test.</param>
    /// <returns><see langword="true"/> for four ASCII letters; <see langword="false"/> otherwise, also for <see langword="null"/>.</returns>
    public static bool IsValidCode(string? script)
    {
        if (script is null || script.Length != 4)
        {
            return false;
        }

        foreach (char c in script)
        {
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }
}
