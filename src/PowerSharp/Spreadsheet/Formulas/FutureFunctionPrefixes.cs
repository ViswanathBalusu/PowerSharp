// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// The future-function prefixes of spec 16 sections 6.11.1 and 6.11.8 (FR-CHM-300): the API shows formulas without <c>_xlfn.</c>,
/// <c>_xlfn._xlws.</c> and <c>_xlpm.</c> (<see cref="ToApiText"/>), and the writer stores the prefix that each function and each <c>LET</c>
/// parameter needs, whether or not the caller typed it (<see cref="ToStoredText"/>).
/// </summary>
/// <remarks>
/// <para>
/// The table holds every function of the future-function list of [MS-XLSX] (the Functions page and the future-function-list rule of the Formulas
/// grammar, revision 31.0 of 2026-11-18) and not only the functions that the engine evaluates, so that the formula of a function that the engine
/// does not know survives a round trip through <c>Cell.Formula</c> and back. A function of the list that is not prefixed in the list
/// (<c>ECMA.CEILING</c>, <c>ISO.CEILING</c>, <c>NETWORKDAYS.INTL</c>, <c>WORKDAY.INTL</c>) is not in the table. <c>XMATCH</c> is not in [MS-XLSX]
/// at all, but Excel writes <c>_xlfn.XMATCH</c> and section 6.11.8 says so. The grammar lists the <c>FORECAST.*</c> functions without a prefix and
/// the Functions page lists them with <c>_xlfn.</c>; the table follows the page, which is what Excel writes.
/// </para>
/// <para>
/// Both conversions work on the tokens of the text and change nothing else, so a formula that needs no change is returned as the same instance
/// and every other character is kept as written. Text that does not tokenize is returned as it is. A prefix that is already right keeps its case.
/// A function that is not in the table keeps the prefix that was written, which the API does not show. <c>_xlfn.ANCHORARRAY</c> and
/// <c>_xlfn.SINGLE</c>, the stored forms of the spill operator <c>#</c> and of <c>@</c>, keep their prefix in the API too, because the API does
/// not convert them to the operators; the stored form of <c>#</c> and <c>@</c> typed as operators is not converted either.
/// </para>
/// </remarks>
internal static class FutureFunctionPrefixes
{
    private const string FutureText = "_xlfn.";
    private const string FutureWorksheetText = "_xlfn._xlws.";
    private const string ParameterText = "_xlpm.";
    private const string LetName = "LET";

    // The functions that are stored with "_xlfn." in the [MS-XLSX] Functions table, plus COPILOT and LONGTEXT of its Formulas grammar, plus
    // XMATCH (observed Excel behaviour, spec 16 section 6.11.8).
    private static readonly string[] s_future =
    [
        "ACOT", "ACOTH", "AGGREGATE", "ARABIC", "BASE", "BETA.DIST", "BETA.INV", "BINOM.DIST", "BINOM.DIST.RANGE", "BINOM.INV", "BITAND",
        "BITLSHIFT", "BITOR", "BITRSHIFT", "BITXOR", "BYCOL", "BYROW", "CEILING.MATH", "CEILING.PRECISE", "CHISQ.DIST", "CHISQ.DIST.RT",
        "CHISQ.INV", "CHISQ.INV.RT", "CHISQ.TEST", "CHOOSECOLS", "CHOOSEROWS", "COMBINA", "CONCAT", "CONFIDENCE.NORM", "CONFIDENCE.T", "COPILOT",
        "COT", "COTH", "COVARIANCE.P", "COVARIANCE.S", "CSC", "CSCH", "DAYS", "DECIMAL", "DROP", "ERF.PRECISE", "ERFC.PRECISE", "EXPAND",
        "EXPON.DIST", "F.DIST", "F.DIST.RT", "F.INV", "F.INV.RT", "F.TEST", "FIELDVALUE", "FILTERXML", "FLOOR.MATH", "FLOOR.PRECISE",
        "FORECAST.ETS", "FORECAST.ETS.CONFINT", "FORECAST.ETS.SEASONALITY", "FORECAST.ETS.STAT", "FORECAST.LINEAR", "FORMULATEXT", "GAMMA",
        "GAMMA.DIST", "GAMMA.INV", "GAMMALN.PRECISE", "GAUSS", "HSTACK", "HYPGEOM.DIST", "IFNA", "IFS", "IMCOSH", "IMCOT", "IMCSC", "IMCSCH",
        "IMSEC", "IMSECH", "IMSINH", "IMTAN", "ISFORMULA", "ISOMITTED", "ISOWEEKNUM", "LAMBDA", "LET", "LOGNORM.DIST", "LOGNORM.INV", "LONGTEXT",
        "MAKEARRAY", "MAP", "MAXIFS", "MINIFS", "MODE.MULT", "MODE.SNGL", "MUNIT", "NEGBINOM.DIST", "NORM.DIST", "NORM.INV", "NORM.S.DIST",
        "NORM.S.INV", "NUMBERVALUE", "PDURATION", "PERCENTILE.EXC", "PERCENTILE.INC", "PERCENTRANK.EXC", "PERCENTRANK.INC", "PERMUTATIONA",
        "PHI", "POISSON.DIST", "PQSOURCE", "PYTHON_STR", "PYTHON_TYPE", "PYTHON_TYPENAME", "QUARTILE.EXC", "QUARTILE.INC", "QUERYSTRING",
        "RANDARRAY", "RANK.AVG", "RANK.EQ", "REDUCE", "RRI", "SCAN", "SEC", "SECH", "SEQUENCE", "SHEET", "SHEETS", "SKEW.P", "SORTBY", "STDEV.P",
        "STDEV.S", "SWITCH", "T.DIST", "T.DIST.2T", "T.DIST.RT", "T.INV", "T.INV.2T", "T.TEST", "TAKE", "TEXTAFTER", "TEXTBEFORE", "TEXTJOIN",
        "TEXTSPLIT", "TOCOL", "TOROW", "UNICHAR", "UNICODE", "UNIQUE", "VAR.P", "VAR.S", "VSTACK", "WEBSERVICE", "WEIBULL.DIST", "WRAPCOLS",
        "WRAPROWS", "XLOOKUP", "XMATCH", "XOR", "Z.TEST",
    ];

    // The functions that are stored with "_xlfn._xlws." (the worksheet-only-function-list rule of [MS-XLSX]).
    private static readonly string[] s_futureWorksheet = ["FILTER", "PY", "SORT"];

    // The spill and implicit-intersection functions, which keep their prefix in the API.
    private static readonly string[] s_kept = ["ANCHORARRAY", "SINGLE"];

    private static readonly Dictionary<string, FormulaPrefix> s_prefixes = BuildTable();

    /// <summary>Gets the prefix that a function is stored with.</summary>
    /// <param name="functionName">The name without a prefix, in any case.</param>
    /// <param name="prefix">The prefix, which is <see cref="FormulaPrefix.Future"/> or <see cref="FormulaPrefix.FutureWorksheet"/>.</param>
    /// <returns><see langword="true"/> when the function is a future function; <see langword="false"/> when it is stored as named or is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="functionName"/> is <see langword="null"/>.</exception>
    internal static bool TryGetStoredPrefix(string functionName, out FormulaPrefix prefix)
    {
        ArgumentNullException.ThrowIfNull(functionName);
        return s_prefixes.TryGetValue(functionName, out prefix);
    }

    /// <summary>Gets the text of a prefix.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <returns><c>_xlfn.</c>, <c>_xlfn._xlws.</c>, <c>_xlpm.</c> or the empty string.</returns>
    internal static string TextOf(FormulaPrefix prefix)
    {
        return prefix switch
        {
            FormulaPrefix.Future => FutureText,
            FormulaPrefix.FutureWorksheet => FutureWorksheetText,
            FormulaPrefix.Parameter => ParameterText,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// Takes the prefixes off the stored text of a formula, as <c>Cell.Formula</c> shows it: <c>_xlfn.</c> and <c>_xlfn._xlws.</c> off every
    /// function call except <c>ANCHORARRAY</c> and <c>SINGLE</c>, and <c>_xlpm.</c> off every name or call.
    /// </summary>
    /// <param name="stored">The formula as stored, without <c>=</c>.</param>
    /// <returns>The formula without the prefixes; <paramref name="stored"/> itself when there is nothing to take off or the text does not tokenize.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stored"/> is <see langword="null"/>.</exception>
    internal static string ToApiText(string stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        if (stored.Contains("_xl", StringComparison.OrdinalIgnoreCase)
            && FormulaTokenizer.TryTokenize(stored, null, null, out FormulaToken[]? tokens, out _, out _))
        {
            StringBuilder? builder = null;
            int copied = 0;
            foreach (FormulaToken token in tokens)
            {
                if (!TakesOffPrefix(token))
                {
                    continue;
                }

                builder ??= new StringBuilder(stored.Length);
                builder.Append(stored, copied, token.Start - copied);
                copied = token.Start + TextOf(token.Prefix).Length;
            }

            if (builder is not null)
            {
                return builder.Append(stored, copied, stored.Length - copied).ToString();
            }
        }

        return stored;
    }

    /// <summary>
    /// Puts the prefixes on the text of a formula for the file: each function of the future-function list gets the prefix of the list (a different
    /// prefix that was typed is replaced), and each name that a <c>LET</c> call declares and each use of it inside the call gets <c>_xlpm.</c>.
    /// </summary>
    /// <param name="text">The formula as the API has it, without <c>=</c>; a prefix that was typed may be there.</param>
    /// <returns>The formula as stored; <paramref name="text"/> itself when nothing is to be added or the text does not tokenize or parse.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal static string ToStoredText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.Contains('(', StringComparison.Ordinal)
            || !FormulaTokenizer.TryTokenize(text, null, null, out FormulaToken[]? tokens, out _, out _))
        {
            return text;
        }

        List<Edit>? edits = null;
        bool hasLet = false;
        foreach (FormulaToken token in tokens)
        {
            if (token.Kind != FormulaTokenKind.Function)
            {
                continue;
            }

            string name = token.Text!;
            if (!s_prefixes.TryGetValue(name, out FormulaPrefix wanted))
            {
                continue;
            }

            hasLet |= string.Equals(name, LetName, StringComparison.OrdinalIgnoreCase);
            if (wanted != token.Prefix)
            {
                (edits ??= []).Add(new Edit(token.Start, TextOf(token.Prefix).Length, TextOf(wanted)));
            }
        }

        if (hasLet && FormulaParser.TryParse(text, FormulaParseContext.CellFormula, null, null, out FormulaExpression? root, out _, out _))
        {
            AddParameterEdits(root, ref edits);
        }

        if (edits is null)
        {
            return text;
        }

        edits.Sort(static (a, b) => a.Position.CompareTo(b.Position));
        var builder = new StringBuilder(text.Length + (edits.Count * ParameterText.Length));
        int copied = 0;
        foreach (Edit edit in edits)
        {
            builder.Append(text, copied, edit.Position - copied).Append(edit.Insert);
            copied = edit.Position + edit.Remove;
        }

        return builder.Append(text, copied, text.Length - copied).ToString();
    }

    private static bool TakesOffPrefix(in FormulaToken token)
    {
        switch (token.Kind)
        {
            case FormulaTokenKind.Name:
                // "_xlfn.Name" without a call is a name of the workbook and stays as it is; only the parameters of LET are prefixed names.
                return token.Prefix == FormulaPrefix.Parameter;
            case FormulaTokenKind.Function:
                if (token.Prefix == FormulaPrefix.None)
                {
                    return false;
                }

                foreach (string kept in s_kept)
                {
                    if (token.Prefix == FormulaPrefix.Future && string.Equals(token.Text, kept, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return false;
        }
    }

    // Walks the tree without recursion (a chain of operators can be as long as the formula) with the names of the enclosing LET calls in scope.
    private static void AddParameterEdits(FormulaExpression root, ref List<Edit>? edits)
    {
        var pending = new Stack<(FormulaExpression Node, Scope? Scope)>();
        pending.Push((root, null));
        while (pending.Count > 0)
        {
            (FormulaExpression node, Scope? scope) = pending.Pop();
            if (node is FormulaNameExpression { Sheet: null, Prefix: FormulaPrefix.None } use)
            {
                if (scope is not null && scope.Contains(use.Name))
                {
                    (edits ??= []).Add(new Edit(use.Start, 0, ParameterText));
                }

                continue;
            }

            if (node is FormulaFunctionCallExpression { Workbook: null } call
                && call.Prefix is FormulaPrefix.None or FormulaPrefix.Future
                && string.Equals(call.Name, LetName, StringComparison.OrdinalIgnoreCase))
            {
                PushLetParts(call, scope, pending, ref edits);
                continue;
            }

            IReadOnlyList<FormulaExpression> children = node.Children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                pending.Push((children[i], scope));
            }
        }
    }

    // LET(name1, value1, name2, value2, ..., calculation): a value sees the names before its own, and the calculation sees all of them.
    private static void PushLetParts(FormulaFunctionCallExpression call, Scope? outer, Stack<(FormulaExpression Node, Scope? Scope)> pending, ref List<Edit>? edits)
    {
        IReadOnlyList<FormulaExpression> arguments = call.Arguments;
        Scope? scope = outer;
        int i = 0;
        for (; i + 1 < arguments.Count; i += 2)
        {
            if (arguments[i] is FormulaNameExpression { Sheet: null } declared)
            {
                if (declared.Prefix == FormulaPrefix.None)
                {
                    (edits ??= []).Add(new Edit(declared.Start, 0, ParameterText));
                }

                pending.Push((arguments[i + 1], scope));
                scope = new Scope(declared.Name, scope);
            }
            else
            {
                pending.Push((arguments[i], scope));
                pending.Push((arguments[i + 1], scope));
            }
        }

        if (i < arguments.Count)
        {
            pending.Push((arguments[i], scope));
        }
    }

    private static Dictionary<string, FormulaPrefix> BuildTable()
    {
        var table = new Dictionary<string, FormulaPrefix>(s_future.Length + s_futureWorksheet.Length, StringComparer.OrdinalIgnoreCase);
        foreach (string name in s_future)
        {
            table.Add(name, FormulaPrefix.Future);
        }

        foreach (string name in s_futureWorksheet)
        {
            table.Add(name, FormulaPrefix.FutureWorksheet);
        }

        return table;
    }

    private readonly record struct Edit(int Position, int Remove, string Insert);

    /// <summary>The names that the enclosing <c>LET</c> calls declare, innermost first.</summary>
    private sealed class Scope(string name, Scope? parent)
    {
        internal bool Contains(string candidate)
        {
            for (Scope? scope = this; scope is not null; scope = scope._parent)
            {
                if (string.Equals(scope._name, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private readonly string _name = name;
        private readonly Scope? _parent = parent;
    }
}
