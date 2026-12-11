// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>What the parser does with a command of the command table.</summary>
internal enum LatexCommandRole : byte
{
    /// <summary>A command that reads the arguments of its signature.</summary>
    Ordinary,

    /// <summary><c>\begin</c>: opens an environment.</summary>
    Begin,

    /// <summary><c>\end</c>: closes an environment.</summary>
    End,

    /// <summary><c>\left</c>: opens a delimited group.</summary>
    Left,

    /// <summary><c>\middle</c>: separates the parts of a delimited group.</summary>
    Middle,

    /// <summary><c>\right</c>: closes a delimited group.</summary>
    Right,

    /// <summary><c>\limits</c>, <c>\nolimits</c> or <c>\displaylimits</c> after an operator (FR-MTH-119).</summary>
    LimitsModifier,

    /// <summary>A macro definition, which is always refused with PSA1902 (FR-MTH-231).</summary>
    MacroDefinition,
}

/// <summary>A command of the command table.</summary>
/// <param name="Name">The name without the backslash.</param>
/// <param name="Signature">
/// The arguments, one character each: <c>m</c> a math argument (<c>{…}</c> or one token), <c>o</c> an optional math argument <c>[…]</c>,
/// <c>O</c> an optional raw argument <c>[…]</c>, <c>r</c> a raw argument <c>{…}</c>, <c>t</c> a text argument (<c>{…}</c> or one character),
/// <c>d</c> one delimiter token.
/// </param>
/// <param name="Role">What the parser does with the command.</param>
/// <param name="AllowsStar">Whether a <c>*</c> right after the name belongs to the command (<c>\operatorname*</c>, <c>\tag*</c>).</param>
internal sealed record LatexCommandInfo(string Name, string Signature, LatexCommandRole Role = LatexCommandRole.Ordinary, bool AllowsStar = false);

/// <summary>An environment of chapter 19 section 6.3 (FR-MTH-113).</summary>
/// <param name="Name">The name, with its star.</param>
/// <param name="HasColumns">Whether a column specification <c>{lcr…}</c> follows <c>\begin{name}</c> (<c>array</c>).</param>
/// <param name="AllowsPosition">Whether an optional position argument <c>[t]</c>, <c>[c]</c> or <c>[b]</c> may follow <c>\begin{name}</c>.</param>
internal sealed record LatexEnvironmentInfo(string Name, bool HasColumns = false, bool AllowsPosition = false);

/// <summary>
/// The commands and environments the LaTeX parser knows besides the symbols of <see cref="LatexSymbols"/> (spec 19 section 6.3): their argument
/// signatures and roles. The mappers of chapter 19 section 6.3 decide what each command becomes; the parser only needs to know how much input
/// belongs to it.
/// </summary>
/// <remarks>
/// The names are those of the constructs of chapter 19 section 6.3 and FR-MTH-113 to FR-MTH-120, plus the names the canonical writer of section
/// 6.4 emits (<c>\genfrac</c>, <c>\sfrac</c>) and the macro definitions that FR-MTH-231 refuses. A name that is in neither this table nor the symbol
/// table is an unknown command (FR-MTH-112).
/// </remarks>
internal static class LatexCommands
{
    private static readonly FrozenDictionary<string, LatexCommandInfo> s_commands = BuildCommands();

    private static readonly FrozenDictionary<string, LatexCommandInfo>.AlternateLookup<ReadOnlySpan<char>> s_commandLookup =
        s_commands.GetAlternateLookup<ReadOnlySpan<char>>();

    private static readonly FrozenDictionary<string, LatexEnvironmentInfo> s_environments = BuildEnvironments();

    private static readonly FrozenDictionary<string, LatexEnvironmentInfo>.AlternateLookup<ReadOnlySpan<char>> s_environmentLookup =
        s_environments.GetAlternateLookup<ReadOnlySpan<char>>();

    private static readonly FrozenDictionary<string, LatexCommandInfo> s_textCommands = BuildTextCommands();

    private static readonly FrozenDictionary<string, LatexCommandInfo>.AlternateLookup<ReadOnlySpan<char>> s_textLookup =
        s_textCommands.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Gets the names of the math-mode commands, without the backslash.</summary>
    internal static IEnumerable<string> CommandNames => s_commands.Keys;

    /// <summary>Gets the names of the environments.</summary>
    internal static IEnumerable<string> EnvironmentNames => s_environments.Keys;

    /// <summary>Gets the math-mode commands that a caller can use, which are those of the table except the macro definitions that are always refused; for suggestions.</summary>
    internal static IEnumerable<LatexCommandInfo> SupportedCommands
    {
        get
        {
            foreach (LatexCommandInfo command in s_commands.Values)
            {
                if (command.Role != LatexCommandRole.MacroDefinition)
                {
                    yield return command;
                }
            }
        }
    }

    /// <summary>Gets the names of the text-mode commands, without the backslash; for suggestions inside <c>\text{…}</c>.</summary>
    internal static IEnumerable<string> TextCommandNames => s_textCommands.Keys;

    /// <summary>Finds out whether a name is a macro definition, which is refused in math and in text (FR-MTH-231).</summary>
    /// <param name="name">The name without the backslash.</param>
    /// <returns><see langword="true"/> for <c>def</c>, <c>newcommand</c>, <c>let</c> and their relatives.</returns>
    internal static bool IsMacroDefinition(ReadOnlySpan<char> name)
    {
        return s_commandLookup.TryGetValue(name, out LatexCommandInfo? info) && info.Role == LatexCommandRole.MacroDefinition;
    }

    /// <summary>Finds a math-mode command.</summary>
    /// <param name="name">The name without the backslash.</param>
    /// <param name="info">The command.</param>
    /// <returns><see langword="true"/> when the command is in the table.</returns>
    internal static bool TryGet(ReadOnlySpan<char> name, out LatexCommandInfo info)
    {
        return s_commandLookup.TryGetValue(name, out info!);
    }

    /// <summary>Finds a text-mode command (inside <c>\text{…}</c>): an escape such as <c>\textbackslash</c> or a nested text command.</summary>
    /// <param name="name">The name without the backslash.</param>
    /// <param name="info">The command; its signature is empty for an escape and <c>t</c> for a nested text command.</param>
    /// <returns><see langword="true"/> when the command is known in text mode.</returns>
    internal static bool TryGetText(ReadOnlySpan<char> name, out LatexCommandInfo info)
    {
        return s_textLookup.TryGetValue(name, out info!);
    }

    /// <summary>Finds an environment.</summary>
    /// <param name="name">The name, with its star.</param>
    /// <param name="info">The environment.</param>
    /// <returns><see langword="true"/> when the environment is supported.</returns>
    internal static bool TryGetEnvironment(ReadOnlySpan<char> name, out LatexEnvironmentInfo info)
    {
        return s_environmentLookup.TryGetValue(name, out info!);
    }

    private static FrozenDictionary<string, LatexCommandInfo> BuildCommands()
    {
        var commands = new List<LatexCommandInfo>
        {
            // Structure of the grammar.
            new("begin", "r", LatexCommandRole.Begin),
            new("end", "r", LatexCommandRole.End),
            new("left", "d", LatexCommandRole.Left),
            new("middle", "d", LatexCommandRole.Middle),
            new("right", "d", LatexCommandRole.Right),
            new("limits", string.Empty, LatexCommandRole.LimitsModifier),
            new("nolimits", string.Empty, LatexCommandRole.LimitsModifier),
            new("displaylimits", string.Empty, LatexCommandRole.LimitsModifier),

            // Macro definitions (FR-MTH-231).
            new("def", string.Empty, LatexCommandRole.MacroDefinition),
            new("gdef", string.Empty, LatexCommandRole.MacroDefinition),
            new("edef", string.Empty, LatexCommandRole.MacroDefinition),
            new("xdef", string.Empty, LatexCommandRole.MacroDefinition),
            new("let", string.Empty, LatexCommandRole.MacroDefinition),
            new("futurelet", string.Empty, LatexCommandRole.MacroDefinition),
            new("newcommand", string.Empty, LatexCommandRole.MacroDefinition),
            new("renewcommand", string.Empty, LatexCommandRole.MacroDefinition),
            new("providecommand", string.Empty, LatexCommandRole.MacroDefinition),
            new("DeclareRobustCommand", string.Empty, LatexCommandRole.MacroDefinition),
            new("DeclareMathOperator", string.Empty, LatexCommandRole.MacroDefinition),
            new("newenvironment", string.Empty, LatexCommandRole.MacroDefinition),
            new("renewenvironment", string.Empty, LatexCommandRole.MacroDefinition),
            new("NewDocumentCommand", string.Empty, LatexCommandRole.MacroDefinition),
            new("RenewDocumentCommand", string.Empty, LatexCommandRole.MacroDefinition),
            new("ProvideDocumentCommand", string.Empty, LatexCommandRole.MacroDefinition),
            new("DeclareDocumentCommand", string.Empty, LatexCommandRole.MacroDefinition),
            new("DeclarePairedDelimiter", string.Empty, LatexCommandRole.MacroDefinition),

            // Fractions and binomials; \genfrac and \sfrac are what the canonical writer emits for other fractions (section 6.4).
            new("frac", "mm"),
            new("dfrac", "mm"),
            new("tfrac", "mm"),
            new("cfrac", "Omm"),
            new("binom", "mm"),
            new("dbinom", "mm"),
            new("tbinom", "mm"),
            new("genfrac", "mmrrmm"),
            new("sfrac", "mm"),

            // Radicals and prescripts.
            new("sqrt", "om"),
            new("prescript", "mmm"),

            // Functions (FR-MTH-094) and \operatorname.
            new("operatorname", "m", AllowsStar: true),

            // Bars, braces, stacked limits and extensible arrows.
            new("overline", "m"),
            new("underline", "m"),
            new("overbrace", "m"),
            new("underbrace", "m"),
            new("overbracket", "m"),
            new("underbracket", "m"),
            new("overparen", "m"),
            new("underparen", "m"),
            new("overset", "mm"),
            new("underset", "mm"),
            new("stackrel", "mm"),
            new("xrightarrow", "om"),
            new("xleftarrow", "om"),

            // Boxes, cancels and phantoms.
            new("boxed", "m"),
            new("fbox", "t"),
            new("cancel", "m"),
            new("bcancel", "m"),
            new("xcancel", "m"),
            new("phantom", "m"),
            new("hphantom", "m"),
            new("vphantom", "m"),
            new("smash", "Om"),

            // Text (FR-MTH-116) and fonts (FR-MTH-115).
            new("text", "t"),
            new("textrm", "t"),
            new("textbf", "t"),
            new("textit", "t"),
            new("mbox", "t"),
            new("mathrm", "m"),
            new("mathbf", "m"),
            new("mathit", "m"),
            new("boldsymbol", "m"),
            new("bm", "m"),
            new("mathsf", "m"),
            new("mathtt", "m"),
            new("mathcal", "m"),
            new("mathscr", "m"),
            new("mathfrak", "m"),
            new("mathbb", "m"),

            // Colour (FR-MTH-120): an optional colour model, the colour, and for \textcolor the content.
            new("color", "Or"),
            new("textcolor", "Orm"),

            // Spacing that the symbol table does not hold (FR-MTH-117); \, \: \; \quad and \enspace are symbols.
            new(">", string.Empty),
            new("!", string.Empty),
            new(" ", string.Empty),
            new("qquad", string.Empty),

            // Style switches, numbering, rules and delimiter sizes, which the mappers drop with a warning (section 6.3).
            new("displaystyle", string.Empty),
            new("textstyle", string.Empty),
            new("scriptstyle", string.Empty),
            new("scriptscriptstyle", string.Empty),
            new("label", "r"),
            new("tag", "r", AllowsStar: true),
            new("nonumber", string.Empty),
            new("notag", string.Empty),
            new("hline", string.Empty),
            new("not", "d"),
        };

        // Accents of chapter 19 section 6.3, as the accent table names them.
        foreach (string accent in (string[])
        [
            "hat", "widehat", "check", "widecheck", "tilde", "widetilde", "acute", "grave", "dot", "ddot", "dddot", "ddddot", "breve", "bar", "vec",
            "mathring", "overleftarrow", "overrightarrow", "overleftrightarrow",
        ])
        {
            commands.Add(new LatexCommandInfo(accent, "m"));
        }

        // The function names of FR-MTH-094, with the limit-taking \limsup and \liminf of section 6.3.
        foreach (string function in (string[])
        [
            "sin", "cos", "tan", "csc", "sec", "cot", "sinh", "cosh", "tanh", "csch", "sech", "coth",
            "arcsin", "arccos", "arctan", "arccsc", "arcsec", "arccot",
            "arsinh", "arcosh", "artanh", "arcsch", "arsech", "arcoth", "arcsinh", "arccosh", "arctanh", "arccsch", "arcsech", "arccoth",
            "lg", "ln", "exp", "det", "dim", "ker", "arg", "deg", "gcd", "hom", "Pr",
            "log", "lim", "min", "max", "sup", "inf", "limsup", "liminf",
        ])
        {
            commands.Add(new LatexCommandInfo(function, string.Empty));
        }

        // Delimiter sizes: \big( … \Biggr), each followed by one delimiter.
        foreach (string size in (string[])["big", "Big", "bigg", "Bigg"])
        {
            commands.Add(new LatexCommandInfo(size, "d"));
            commands.Add(new LatexCommandInfo(size + "l", "d"));
            commands.Add(new LatexCommandInfo(size + "r", "d"));
            commands.Add(new LatexCommandInfo(size + "m", "d"));
        }

        var map = new Dictionary<string, LatexCommandInfo>(StringComparer.Ordinal);
        foreach (LatexCommandInfo command in commands)
        {
            map.Add(command.Name, command);
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static FrozenDictionary<string, LatexEnvironmentInfo> BuildEnvironments()
    {
        LatexEnvironmentInfo[] environments =
        [
            new("matrix"),
            new("pmatrix"),
            new("bmatrix"),
            new("Bmatrix"),
            new("vmatrix"),
            new("Vmatrix"),
            new("smallmatrix"),
            new("array", HasColumns: true, AllowsPosition: true),
            new("cases"),
            new("dcases"),
            new("aligned", AllowsPosition: true),
            new("align"),
            new("align*"),
            new("gathered", AllowsPosition: true),
            new("gather"),
            new("split"),
            new("equation"),
            new("equation*"),
        ];

        var map = new Dictionary<string, LatexEnvironmentInfo>(StringComparer.Ordinal);
        foreach (LatexEnvironmentInfo environment in environments)
        {
            map.Add(environment.Name, environment);
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static FrozenDictionary<string, LatexCommandInfo> BuildTextCommands()
    {
        LatexCommandInfo[] commands =
        [
            new("text", "t"),
            new("textrm", "t"),
            new("textbf", "t"),
            new("textit", "t"),
            new("mbox", "t"),
            new("textbackslash", string.Empty),
            new("textasciicircum", string.Empty),
            new("textasciitilde", string.Empty),
        ];

        var map = new Dictionary<string, LatexCommandInfo>(StringComparer.Ordinal);
        foreach (LatexCommandInfo command in commands)
        {
            map.Add(command.Name, command);
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
