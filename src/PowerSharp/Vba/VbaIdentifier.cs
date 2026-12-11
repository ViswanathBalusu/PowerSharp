// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;

namespace PowerSharp.Vba;

/// <summary>Validation of VBA identifiers used as module and project names (FR-VBA-081, [MS-OVBA] 2.1.1.9).</summary>
internal static class VbaIdentifier
{
    /// <summary>The longest module name, in characters ([MS-OVBA] 2.1.1.9).</summary>
    internal const int MaxLength = 31;

    // Words that VBA reserves as statement keywords, operators, literals and built-in type names. Spec 33
    // does not enumerate the reserved words; this list follows the reserved identifiers of [MS-VBAL] 3.3.5.2.
    private static readonly FrozenSet<string> s_reservedWords = FrozenSet.ToFrozenSet(
        [
            "Alias", "And", "Any", "As", "Boolean", "ByRef", "Byte", "ByVal", "Call", "Case", "Close", "Const",
            "Currency", "Date", "Declare", "DefBool", "DefByte", "DefCur", "DefDate", "DefDbl", "DefDec", "DefInt",
            "DefLng", "DefLngLng", "DefLngPtr", "DefObj", "DefSng", "DefStr", "DefVar", "Dim", "Do", "Double", "Each",
            "Else", "ElseIf", "Empty", "End", "EndIf", "Enum", "Eqv", "Erase", "Error", "Event", "Exit", "False",
            "For", "Friend", "Function", "Get", "Global", "GoSub", "GoTo", "If", "Imp", "Implements", "In", "Input",
            "Integer", "Is", "Let", "Like", "Lock", "Long", "LongLong", "LongPtr", "Loop", "LSet", "Me", "Mod", "New",
            "Next", "Not", "Nothing", "Null", "Object", "On", "Open", "Option", "Optional", "Or", "ParamArray",
            "Preserve", "Print", "Private", "Public", "Put", "RaiseEvent", "ReDim", "Rem", "Resume", "Return", "RSet",
            "Seek", "Select", "Set", "Single", "Spc", "Static", "Step", "Stop", "String", "Sub", "Tab", "Then", "To",
            "True", "Type", "TypeOf", "Unlock", "Until", "Variant", "Wend", "While", "With", "WithEvents", "Write",
            "Xor",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets whether <paramref name="name"/> is a reserved word (compared case-insensitively).</summary>
    /// <param name="name">The candidate name.</param>
    /// <returns><see langword="true"/> for a reserved word.</returns>
    internal static bool IsReservedWord(string name)
    {
        return s_reservedWords.Contains(name);
    }

    /// <summary>
    /// Checks that <paramref name="name"/> is a VBA identifier of at most 31 characters that is not a reserved
    /// word: a letter, then letters, digits or underscores.
    /// </summary>
    /// <param name="name">The candidate name.</param>
    /// <param name="problem">The reason the name is rejected, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the name is valid.</returns>
    internal static bool TryValidate(string name, out string? problem)
    {
        if (name.Length == 0)
        {
            problem = "The name is empty.";
            return false;
        }

        if (name.Length > MaxLength)
        {
            problem = "The name is longer than 31 characters.";
            return false;
        }

        if (!char.IsLetter(name[0]))
        {
            problem = "The name must start with a letter.";
            return false;
        }

        for (int i = 1; i < name.Length; i++)
        {
            char c = name[i];
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                problem = "The name may contain only letters, digits and underscores.";
                return false;
            }
        }

        if (IsReservedWord(name))
        {
            problem = "The name is a reserved word.";
            return false;
        }

        problem = null;
        return true;
    }

    /// <summary>Throws <see cref="ArgumentException"/> unless <paramref name="name"/> is a valid identifier.</summary>
    /// <param name="name">The candidate name.</param>
    /// <param name="parameterName">The parameter name for the exception.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid VBA identifier.</exception>
    internal static void ThrowIfInvalid(string name, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(name, parameterName);
        if (!TryValidate(name, out string? problem))
        {
            throw new ArgumentException(problem + " Use a VBA identifier of at most 31 characters.", parameterName);
        }
    }
}
