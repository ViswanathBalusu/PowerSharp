// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>What a defined name stands for, by the shape of its formula (spec 16 section 6.11, FR-CHM-302).</summary>
internal enum DefinedNameKind : byte
{
    /// <summary>
    /// A reference or a combination of references: cells, ranges, whole columns and rows, unions, intersections, spill references and other names
    /// that are references. A reference-valued formula is resolved by the <see cref="ReferenceResolver"/>.
    /// </summary>
    Reference = 0,

    /// <summary>A constant: a number, a string, a Boolean, an error or an array constant, possibly with a sign or a <c>%</c>. The evaluation reads <see cref="DefinedNameDefinition.Expression"/>.</summary>
    Constant,

    /// <summary>Any other formula, such as <c>SUM(Sheet1!A1:A3)*Rate</c>, which the evaluation evaluates in the context of the formula cell.</summary>
    Formula,

    /// <summary>
    /// A macro name (<c>function</c> or <c>xlm</c> set), or a formula that does not parse. It is never evaluated and gives <c>#NAME?</c>
    /// (FR-CHM-313); <see cref="DefinedNameDefinition.Expression"/> is <see langword="null"/>.
    /// </summary>
    Unsupported,
}

/// <summary>
/// A defined name as it applies to one formula cell: the name that scope rules picked, what it stands for, its parsed formula and the resolver
/// that reads the references of that formula relative to the cell (spec 16 FR-CHM-302).
/// </summary>
internal sealed class DefinedNameDefinition
{
    internal DefinedNameDefinition(DefinedName name, DefinedNameKind kind, FormulaExpression? expression, Worksheet? scope, ReferenceResolver resolver)
    {
        Name = name;
        Kind = kind;
        Expression = expression;
        Scope = scope;
        Resolver = resolver;
    }

    /// <summary>Gets the defined name.</summary>
    internal DefinedName Name { get; }

    /// <summary>Gets what the name stands for.</summary>
    internal DefinedNameKind Kind { get; }

    /// <summary>Gets the tree of the formula of the name, or <see langword="null"/> for <see cref="DefinedNameKind.Unsupported"/>.</summary>
    internal FormulaExpression? Expression { get; }

    /// <summary>Gets the worksheet that the name is scoped to, or <see langword="null"/> for a workbook-scoped name.</summary>
    internal Worksheet? Scope { get; }

    /// <summary>
    /// Gets the resolver for the references of <see cref="Expression"/>: relative references are offsets from <c>A1</c> moved to the formula cell,
    /// and a reference without a worksheet addresses the worksheet of the name's scope, or the worksheet of the formula.
    /// </summary>
    internal ReferenceResolver Resolver { get; }
}

/// <summary>
/// Resolves the defined names of a formula cell (spec 16 section 6.11, FR-CHM-302): the <see cref="IReferenceNameResolver"/> hook of the
/// <see cref="ReferenceResolver"/>, and the lookup that the evaluation uses for names that hold constants and formulas.
/// </summary>
/// <remarks>
/// <para>
/// Scope. An unqualified name is looked up among the names of the worksheet of the formula, then among the workbook-scoped names; <c>Sheet1!Name</c>
/// looks at the names of <c>Sheet1</c> and then at the workbook-scoped ones, and <c>[0]!Name</c> at the workbook-scoped ones only. Names compare
/// without regard to case. A name that is not found gives <c>#NAME?</c>, and a worksheet prefix that names no worksheet gives <c>#REF!</c>.
/// </para>
/// <para>
/// Context. A name is evaluated in the context of the formula cell: its relative references are offsets from <c>A1</c> that are applied to the
/// cell, so <c>Sheet1!B2</c> used in <c>C5</c> is <c>D6</c>, and one cell can use the name in two places with two meanings
/// (<see cref="ReferenceResolver.ForName"/>). A chart reference has no cell and uses <c>A1</c>, which moves nothing.
/// </para>
/// <para>
/// What the hook returns. A name of kind <see cref="DefinedNameKind.Reference"/> gives the references it resolves to. A name that holds a
/// constant or another formula is not a reference, so the hook gives <c>#VALUE!</c> (as <c>A1:Rate</c> does); the evaluation asks
/// <see cref="Find"/> first and evaluates such names itself. A macro name gives <c>#NAME?</c> and PS1610 once per name; a formula that does not
/// parse gives <c>#NAME?</c>. A name that is an alias of another name, such as <c>Total</c> defined as <c>Rate</c>, has the kind of the name at the end of
/// the chain.
/// </para>
/// <para>
/// Cycles. Names that reach themselves are not followed. <see cref="TryEnter"/> returns <see langword="false"/> for a name that is being
/// resolved, hands the chain of names to the cycle callback, and the hook gives <c>#REF!</c>, so resolution always ends. The cycle detector of the
/// recalculation (spec 16 section 6.12.5) finds the cycle itself, statically, before any evaluation; this guard only keeps the other callers
/// finite. The parsed formula of a name is cached per <see cref="DefinedName"/> object.
/// </para>
/// <para>
/// Choice beyond the text of the spec: a relative coordinate that the offset takes past the grid wraps around, because Excel stores a name that
/// refers to a cell above or to the left of the cell it was defined in as an offset from <c>A1</c> modulo the grid (<c>Sheet1!XFD1048576</c> is
/// the cell up and to the left).
/// </para>
/// </remarks>
internal sealed class DefinedNameResolver : IReferenceNameResolver
{
    private static readonly ConditionalWeakTable<DefinedName, ParsedDefinition> s_parsed = new();

    private readonly ChartWorkbook _workbook;
    private readonly Worksheet? _sheet;
    private readonly int _row;
    private readonly int _column;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly Action<IReadOnlyList<DefinedName>>? _onCycle;
    private readonly List<DefinedName> _active = [];

    /// <summary>Initializes the resolver for the names of one formula cell.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="sheet">The worksheet of the formula cell, which decides the scope of an unqualified name, or <see langword="null"/> for the first worksheet (a chart reference).</param>
    /// <param name="row">The zero-based row of the formula cell; 0 for a chart reference.</param>
    /// <param name="column">The zero-based column of the formula cell; 0 for a chart reference.</param>
    /// <param name="diagnostics">Receives PS1610 for a macro name and PS1620 for a name whose formula does not parse, or <see langword="null"/> to report nothing.</param>
    /// <param name="onCycle">Receives the chain of names when a name reaches itself, from the first name of the cycle, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid.</exception>
    internal DefinedNameResolver(
        ChartWorkbook workbook,
        Worksheet? sheet = null,
        int row = 0,
        int column = 0,
        DiagnosticsReporter? diagnostics = null,
        Action<IReadOnlyList<DefinedName>>? onCycle = null)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        SpreadsheetGrid.CheckRow(row, nameof(row));
        SpreadsheetGrid.CheckColumn(column, nameof(column));
        _workbook = workbook;
        _sheet = sheet;
        _row = row;
        _column = column;
        _diagnostics = diagnostics;
        _onCycle = onCycle;
    }

    private Worksheet? FormulaSheet => _sheet ?? (_workbook.Worksheets.Count > 0 ? _workbook.Worksheets[0] : null);

    /// <summary>Makes a resolver for the references of a formula of the cell that reads its names through this resolver.</summary>
    /// <param name="externalLinks">Resolves references into other workbooks, or <see langword="null"/>.</param>
    /// <returns>The resolver.</returns>
    internal ReferenceResolver CreateReferenceResolver(IExternalReferenceResolver? externalLinks = null)
    {
        return new ReferenceResolver(_workbook, _sheet, this, externalLinks);
    }

    /// <summary>Finds the name that a name in a formula stands for, with what it stands for.</summary>
    /// <param name="name">The name as written, with its prefix.</param>
    /// <param name="resolver">The resolver that reads the references of the formula; its hooks are those of the definition's resolver.</param>
    /// <param name="error"><c>#NAME?</c> when there is no such name, <c>#REF!</c> when the worksheet prefix names no worksheet.</param>
    /// <returns>The definition, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="resolver"/> is <see langword="null"/>.</exception>
    internal DefinedNameDefinition? Find(FormulaNameExpression name, ReferenceResolver resolver, out CellError error)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(resolver);
        DefinedName? found = Lookup(name, out Worksheet? scope, out error);
        if (found is null)
        {
            return null;
        }

        ParsedDefinition parsed = GetParsed(found);
        DefinedNameKind kind = parsed.Kind;
        if (kind == DefinedNameKind.Reference && parsed.Tree is { } tree && AliasTarget(tree) is { } alias)
        {
            kind = FollowAlias(found, alias);
        }

        if (kind == DefinedNameKind.Unsupported)
        {
            ReportUnsupported(found, parsed);
        }

        return new DefinedNameDefinition(found, kind, parsed.Tree, scope, resolver.ForName(scope ?? FormulaSheet, _row, _column));
    }

    /// <summary>
    /// Marks a name as being resolved. A name that is already being resolved is a cycle: the chain of names, from the first name of the cycle, goes
    /// to the cycle callback and the name is not entered.
    /// </summary>
    /// <param name="definition">The definition that is about to be resolved or evaluated.</param>
    /// <returns><see langword="true"/> when the name was entered, and <see cref="Leave"/> is to follow; <see langword="false"/> for a cycle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
    internal bool TryEnter(DefinedNameDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        for (int i = 0; i < _active.Count; i++)
        {
            if (ReferenceEquals(_active[i], definition.Name))
            {
                _onCycle?.Invoke(_active.GetRange(i, _active.Count - i));
                return false;
            }
        }

        _active.Add(definition.Name);
        return true;
    }

    /// <summary>Ends what <see cref="TryEnter"/> began.</summary>
    /// <param name="definition">The definition that was entered.</param>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
    internal void Leave(DefinedNameDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        int last = _active.Count - 1;
        if (last >= 0 && ReferenceEquals(_active[last], definition.Name))
        {
            _active.RemoveAt(last);
        }
    }

    /// <inheritdoc/>
    public ReferenceValue? Resolve(FormulaNameExpression name, ReferenceResolver resolver)
    {
        DefinedNameDefinition? definition = Find(name, resolver, out CellError error);
        if (definition is null)
        {
            // The reference resolver turns null into #NAME?.
            return error == CellError.Name ? null : ReferenceValue.ForError(error);
        }

        switch (definition.Kind)
        {
            case DefinedNameKind.Unsupported:
                return null;

            case DefinedNameKind.Reference:
                if (!TryEnter(definition))
                {
                    return ReferenceValue.ForError(CellError.Ref);
                }

                try
                {
                    return definition.Resolver.TryResolve(definition.Expression!, out ReferenceValue? value) ? value : ReferenceValue.ForError(CellError.Value);
                }
                finally
                {
                    Leave(definition);
                }

            default:
                return ReferenceValue.ForError(CellError.Value);
        }
    }

    /// <summary>
    /// Evaluates a name used in a formula, in the context of the formula cell (FR-CHM-302): a name of references gives the references, a constant
    /// or a formula is evaluated by a <see cref="FormulaEvaluator"/> over the resolver of the definition, so that its relative references are read
    /// from the cell. The evaluator calls this for the names of a formula, in place of resolving them as references.
    /// </summary>
    /// <param name="name">The name as written, with its prefix.</param>
    /// <param name="resolver">The resolver that reads the references of the formula.</param>
    /// <param name="functions">Evaluates function calls of the name's formula, or <see langword="null"/> when every call is <c>#NAME?</c>.</param>
    /// <param name="cells">Reads the values of cells, or <see langword="null"/> to read the values the worksheets hold.</param>
    /// <returns>The value; <c>#NAME?</c> for an undefined, macro or unparsable name, <c>#REF!</c> for a worksheet prefix that names no worksheet and for a cycle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="resolver"/> is <see langword="null"/>.</exception>
    internal FormulaValue EvaluateName(FormulaNameExpression name, ReferenceResolver resolver, IFormulaFunctions? functions = null, IFormulaCellValues? cells = null)
    {
        DefinedNameDefinition? definition = Find(name, resolver, out CellError error);
        if (definition is null)
        {
            return FormulaValue.FromError(error);
        }

        if (definition.Kind == DefinedNameKind.Unsupported)
        {
            return FormulaValue.FromError(CellError.Name);
        }

        if (!TryEnter(definition))
        {
            return FormulaValue.FromError(CellError.Ref);
        }

        try
        {
            if (definition.Kind == DefinedNameKind.Reference)
            {
                return definition.Resolver.TryResolve(definition.Expression!, out ReferenceValue? value, cells)
                    ? FormulaValue.FromReference(value)
                    : FormulaValue.FromError(CellError.Value);
            }

            return new FormulaEvaluator(definition.Resolver, (_row, _column), functions, cells).Evaluate(definition.Expression!);
        }
        finally
        {
            Leave(definition);
        }
    }
    // The name that a name in a formula picks, by scope; the worksheet it is scoped to is null for a workbook-scoped name.
    private DefinedName? Lookup(FormulaNameExpression name, out Worksheet? scope, out CellError error)
    {
        scope = null;
        error = CellError.Name;
        FormulaSheetPrefix? prefix = name.Sheet;
        Worksheet? sheet;
        if (prefix is null)
        {
            sheet = FormulaSheet;
        }
        else if (prefix.FirstSheet is null)
        {
            // [0]! is the workbook itself; a name of another workbook was handed on before the lookup.
            if (prefix.WorkbookIndex is not 0)
            {
                return null;
            }

            sheet = null;
        }
        else
        {
            sheet = prefix.LastSheet is null ? FindSheet(prefix.FirstSheet) : null;
            if (sheet is null)
            {
                error = CellError.Ref;
                return null;
            }
        }

        if (sheet is not null && FindInScope(name.Name, sheet.Index) is { } local)
        {
            scope = sheet;
            return local;
        }

        return FindInScope(name.Name, null);
    }

    private DefinedName? FindInScope(string name, int? scope)
    {
        foreach (DefinedName candidate in _workbook.DefinedNames)
        {
            if (candidate.LocalSheetIndex == scope && string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    private Worksheet? FindSheet(string name)
    {
        foreach (Worksheet sheet in _workbook.Worksheets)
        {
            if (string.Equals(sheet.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return sheet;
            }
        }

        return null;
    }

    private ParsedDefinition GetParsed(DefinedName name)
    {
        if (s_parsed.TryGetValue(name, out ParsedDefinition? cached))
        {
            return cached;
        }

        ChartWorkbookOptions options = _workbook.Options;
        return s_parsed.GetValue(name, key => ParseDefinition(key, options));
    }

    private static ParsedDefinition ParseDefinition(DefinedName name, ChartWorkbookOptions options)
    {
        if (name.IsMacro)
        {
            return new ParsedDefinition(null, DefinedNameKind.Unsupported, 0, null);
        }

        string text = name.Formula.Length > 0 && name.Formula[0] == '=' ? name.Formula[1..] : name.Formula;
        if (!FormulaParser.TryParse(text, FormulaParseContext.DefinedName, options, null, out FormulaExpression? tree, out int position, out string? reason))
        {
            return new ParsedDefinition(null, DefinedNameKind.Unsupported, position, reason);
        }

        return new ParsedDefinition(tree, Classify(tree), 0, null);
    }

    // The kind of a formula by its nodes: only references and the operators of references, only constants and their signs, or anything else.
    private static DefinedNameKind Classify(FormulaExpression tree)
    {
        bool onlyReferences = true;
        bool onlyConstants = true;
        var pending = new Stack<FormulaExpression>();
        pending.Push(tree);
        while (pending.Count > 0)
        {
            FormulaExpression node = pending.Pop();
            switch (node)
            {
                case FormulaParenthesesExpression group:
                    pending.Push(group.Inner);
                    continue;
                case FormulaCellExpression or FormulaAreaExpression or FormulaLineRangeExpression or FormulaNameExpression { Prefix: not FormulaPrefix.Parameter }:
                    onlyConstants = false;
                    continue;
                case FormulaErrorExpression { Error: CellError.Ref }:
                    continue;
                case FormulaErrorExpression or FormulaNumberExpression or FormulaTextExpression or FormulaBooleanExpression or FormulaArrayExpression:
                    onlyReferences = false;
                    continue;
                case FormulaUnaryExpression { Operator: FormulaUnaryOperator.Spill } spill:
                    onlyConstants = false;
                    pending.Push(spill.Operand);
                    continue;
                case FormulaUnaryExpression { Operator: FormulaUnaryOperator.Negate or FormulaUnaryOperator.Plus or FormulaUnaryOperator.Percent } sign:
                    onlyReferences = false;
                    pending.Push(sign.Operand);
                    continue;
                case FormulaBinaryExpression { Operator: FormulaBinaryOperator.Range or FormulaBinaryOperator.Intersection or FormulaBinaryOperator.Union } binary:
                    onlyConstants = false;
                    pending.Push(binary.Right);
                    pending.Push(binary.Left);
                    continue;
                default:
                    return DefinedNameKind.Formula;
            }
        }

        if (onlyReferences)
        {
            return DefinedNameKind.Reference;
        }

        return onlyConstants ? DefinedNameKind.Constant : DefinedNameKind.Formula;
    }

    // The name of a formula that is nothing but one name, in parentheses or not; null for any other formula.
    private static FormulaNameExpression? AliasTarget(FormulaExpression tree)
    {
        FormulaExpression node = tree;
        while (node is FormulaParenthesesExpression group)
        {
            node = group.Inner;
        }

        return node is FormulaNameExpression { Prefix: not FormulaPrefix.Parameter } name && name.Sheet is not { WorkbookIndex: > 0 } ? name : null;
    }

    // The kind of the name at the end of a chain of aliases. A chain that returns to a name, an undefined name and a chain of references stay
    // references: the guard of TryEnter or #NAME? answers when the name is used.
    private DefinedNameKind FollowAlias(DefinedName start, FormulaNameExpression first)
    {
        var visited = new List<DefinedName> { start };
        FormulaNameExpression current = first;
        while (true)
        {
            DefinedName? next = Lookup(current, out _, out _);
            if (next is null)
            {
                return DefinedNameKind.Reference;
            }

            foreach (DefinedName seen in visited)
            {
                if (ReferenceEquals(seen, next))
                {
                    return DefinedNameKind.Reference;
                }
            }

            visited.Add(next);
            ParsedDefinition parsed = GetParsed(next);
            if (parsed.Kind != DefinedNameKind.Reference || parsed.Tree is null)
            {
                return parsed.Kind;
            }

            if (AliasTarget(parsed.Tree) is not { } further)
            {
                return DefinedNameKind.Reference;
            }

            current = further;
        }
    }

    private void ReportUnsupported(DefinedName name, ParsedDefinition parsed)
    {
        if (_diagnostics is null)
        {
            return;
        }

        string text = MessageText.Sanitize(name.Name);
        DiagnosticLocation? location = _workbook.LocateInWorkbook("x:definedNames/x:definedName[@name='" + text + "']");
        if (name.IsMacro)
        {
            // A reference to a macro name is an unsupported function (FR-CHM-313): once per name and workbook.
            _diagnostics.Report(
                SpreadsheetDiagnostics.UnsupportedFunction,
                location,
                [new KeyValuePair<string, string>("function", text)],
                deduplicationKey: "name:" + name.Name.ToUpperInvariant());
            return;
        }

        _diagnostics.Report(
            SpreadsheetDiagnostics.FormulaParseFailedOnLoad,
            location,
            [
                new KeyValuePair<string, string>("cell", "name " + text),
                new KeyValuePair<string, string>("position", parsed.ErrorPosition.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("reason", parsed.ErrorReason ?? "the formula is not valid"),
            ],
            deduplicationKey: "name:" + name.Name.ToUpperInvariant());
    }

    /// <summary>The parse of the formula of one name: its tree and kind, or why it is unsupported.</summary>
    private sealed class ParsedDefinition(FormulaExpression? tree, DefinedNameKind kind, int errorPosition, string? errorReason)
    {
        internal FormulaExpression? Tree { get; } = tree;

        internal DefinedNameKind Kind { get; } = kind;

        internal int ErrorPosition { get; } = errorPosition;

        internal string? ErrorReason { get; } = errorReason;
    }
}
