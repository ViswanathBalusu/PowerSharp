// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Equations;

/// <summary>
/// Writes math content as canonical LaTeX (chapter 19 section 6.4, FR-MTH-122, T19.07.01): the table of section 6.3 in reverse, on
/// one line, deterministically, so that the reader builds the same structure again (FR-MTH-123). What has no LaTeX form is written as
/// closely as possible and listed in the losses (FR-MTH-124).
/// </summary>
internal sealed class LatexWriter
{
    // The model allows 64 levels; the margin covers trees that a reader repaired.
    private const int MaxDepth = 512;

    private readonly LatexOutput _out = new();
    private readonly LatexLosses _losses = new();
    private readonly bool _brace;
    private readonly bool _unicode;
    private readonly bool _colors;
    private int _depth;

    private LatexWriter(LatexWriteOptions? options, bool colors = true)
    {
        _colors = colors;
        _brace = options?.AlwaysBrace ?? true;
        _unicode = options?.UseUnicodeSymbols ?? false;
    }

    /// <summary>Writes a zone or a paragraph. Never fails for content that the model can hold.</summary>
    public static string Write(MathContent content, LatexWriteOptions? options = null)
    {
        return Write(content, options, out _);
    }

    /// <summary>Writes a zone or a paragraph without the colours of its runs, as text that is read aloud (FR-MTH-163).</summary>
    public static string WriteWithoutColors(MathContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var writer = new LatexWriter(null, colors: false);
        writer.Content(content);
        return writer._out.ToString();
    }

    /// <summary>Writes a zone or a paragraph and reports what was lossy.</summary>
    public static string Write(MathContent content, LatexWriteOptions? options, out LatexLosses losses)
    {
        ArgumentNullException.ThrowIfNull(content);
        var writer = new LatexWriter(options);
        writer.Content(content);
        losses = writer._losses;
        return writer._out.ToString();
    }

    private void Content(MathContent content)
    {
        switch (content)
        {
            case MathZone zone:
                Nodes(zone.Nodes);
                break;
            case MathParagraph paragraph:
                if (paragraph.Justification is not null)
                {
                    _losses.Add("justification", "the justification of the display equation is not part of the LaTeX");
                }

                if (paragraph.Zones.Count == 1)
                {
                    Nodes(paragraph.Zones[0].Nodes);
                    break;
                }

                _losses.Add("several equations", "the equations of one display paragraph were written as a gathered environment");
                Begin("gathered");
                for (int i = 0; i < paragraph.Zones.Count; i++)
                {
                    if (i > 0)
                    {
                        _out.RowBreak();
                    }

                    Nodes(paragraph.Zones[i].Nodes);
                }

                End("gathered");
                break;
            default:
                break;
        }
    }

    private void Nodes(IReadOnlyList<MathNode> nodes)
    {
        foreach (MathNode node in nodes)
        {
            Node(node);
        }
    }

    private void Node(MathNode node)
    {
        if (++_depth > MaxDepth)
        {
            _losses.Add("nesting", "content nested too deeply was left out");
            _depth--;
            return;
        }

        switch (node)
        {
            case MathRun run:
                if (run.DeclaredProperties.AlignmentPoint == true)
                {
                    _losses.Add("alignment point", "an alignment point outside an equation array was dropped");
                }

                LatexRunWriter.Write(run, _out, _unicode, _losses, _colors);
                break;
            case MathFraction fraction:
                Fraction(fraction);
                break;
            case MathRadical radical:
                Radical(radical);
                break;
            case MathSubscript subscript:
                Base(subscript.Base);
                Script('_', subscript.Subscript);
                break;
            case MathSuperscript superscript:
                Base(superscript.Base);
                Script('^', superscript.Superscript);
                break;
            case MathSubSuperscript both:
                if (both.AlignScripts == true)
                {
                    _losses.Add("aligned scripts", "the alignment of the scripts was dropped");
                }

                Base(both.Base);
                Script('_', both.Subscript);
                Script('^', both.Superscript);
                break;
            case MathPreSubSuperscript pre:
                _out.Append("{}");
                Script('_', pre.Subscript);
                Script('^', pre.Superscript);
                Braced(pre.Base);
                break;
            case MathNary nary:
                Nary(nary);
                break;
            case MathDelimiter delimiter:
                Delimiter(delimiter);
                break;
            case MathFunction function:
                Function(function);
                break;
            case MathAccent accent:
                Accent(accent);
                break;
            case MathBar bar:
                _out.Command(bar.EffectivePosition == MathVerticalPosition.Top ? "overline" : "underline");
                Braced(bar.Base);
                break;
            case MathGroupCharacter group:
                Group(group);
                break;
            case MathLowerLimit lower:
                LowerLimit(lower);
                break;
            case MathUpperLimit upper:
                UpperLimit(upper);
                break;
            case MathMatrix matrix:
                Matrix(matrix);
                break;
            case MathEquationArray array:
                EquationArray(array);
                break;
            case MathBox box:
                _losses.Add("box", "a box was written as its content");
                Braced(box.Base);
                break;
            case MathBorderBox borderBox:
                BorderBox(borderBox);
                break;
            case MathPhantom phantom:
                Phantom(phantom);
                break;
            default:
                _losses.Add("preserved content", "content that the model does not know has no LaTeX form and was left out");
                break;
        }

        _depth--;
    }

    // ------------------------------------------------------------------ arguments

    private void CheckSize(MathArgument argument)
    {
        if (argument.EffectiveArgumentSize != 0)
        {
            _losses.Add("argument size", "the size of an argument was dropped");
        }
    }

    private void Braced(MathArgument argument)
    {
        CheckSize(argument);
        _out.Append('{');
        Nodes(argument.Nodes);
        _out.Append('}');
    }

    // An argument that may stand without braces when the caller does not ask for braces everywhere: one letter, digit or symbol command.
    private void Argument(MathArgument argument)
    {
        if (!_brace && argument.Nodes is [MathRun run] && IsToken(run))
        {
            CheckSize(argument);
            LatexRunWriter.Write(run, _out, _unicode, _losses, _colors);
            return;
        }

        Braced(argument);
    }

    private bool IsToken(MathRun run)
    {
        if (run.Text.Length != 1 || run.DeclaredProperties.NormalText == true || run.DeclaredProperties.Style is not null || run.DeclaredProperties.Script is not null
            || run.DeclaredProperties.AlignmentPoint == true || HasColor(run))
        {
            return false;
        }

        char c = run.Text[0];
        return char.IsAsciiLetterOrDigit(c) || (!_unicode && c >= 0x80 && !char.IsSurrogate(c) && LatexRunWriter.TryGetCommand(c, out _));
    }

    private bool HasColor(MathRun run)
    {
        return _colors && LatexRunMapper.HasFill(run);
    }

    private void Script(char marker, MathArgument argument)
    {
        _out.Append(marker);
        Argument(argument);
    }

    // The base of a script: bare when it is one atom, so that the script attaches to all of it.
    private void Base(MathArgument argument)
    {
        CheckSize(argument);
        IReadOnlyList<MathNode> nodes = argument.Nodes;
        if (nodes is [MathRun run] && LatexRunWriter.IsAtom(run) && !IsLargeOperatorText(run.Text))
        {
            Node(run);
            return;
        }

        if (nodes.Count == 0 || nodes is [MathRun { Text.Length: 0 }])
        {
            // "{}" alone before a script reads as prescripts of what follows.
            _out.Append("{{}}");
            return;
        }

        _out.Append('{');
        Nodes(nodes);
        _out.Append('}');
    }

    private static bool IsLargeOperatorText(string text)
    {
        return Rune.DecodeFromUtf16(text, out Rune rune, out _) == System.Buffers.OperationStatus.Done
            && LatexSymbols.TryGetCommand(rune.Value, out ReadOnlySpan<char> name)
            && LatexSymbols.TryGetSymbol(name, out LatexSymbol symbol)
            && symbol.Kind == LatexSymbolKind.LargeOperator
            && rune.Value < 0x80;
    }

    // ------------------------------------------------------------------ structures

    private void Fraction(MathFraction fraction)
    {
        switch (fraction.EffectiveKind)
        {
            case MathFractionKind.Skewed:
                _losses.Add("skewed fraction", "a skewed fraction was written as \\sfrac");
                _out.Command("sfrac");
                break;
            case MathFractionKind.NoBar:
                _out.Command("genfrac");
                _out.Append("{}{}{0pt}{}");
                break;
            case MathFractionKind.Linear:
                _losses.Add("linear fraction", "a linear fraction was written with a slash, which reads back as text");
                Braced(fraction.Numerator);
                _out.Append('/');
                Braced(fraction.Denominator);
                return;
            default:
                _out.Command("frac");
                break;
        }

        Argument(fraction.Numerator);
        Argument(fraction.Denominator);
    }

    private void Radical(MathRadical radical)
    {
        _out.Command("sqrt");
        bool empty = radical.Degree.Nodes.Count == 0;
        if (radical.HideDegree == true)
        {
            if (!empty)
            {
                _losses.Add("hidden degree", "the hidden degree of a radical was dropped");
            }
        }
        else
        {
            CheckSize(radical.Degree);
            _out.Append('[');

            // A "]" in the degree would end the optional argument; braces around it hide it, and an empty degree stays a degree.
            bool wrap = empty || HasCharacter(radical.Degree, ']');
            if (wrap)
            {
                _out.Append('{');
            }

            Nodes(radical.Degree.Nodes);
            if (wrap)
            {
                _out.Append('}');
            }

            _out.Append(']');
        }

        Argument(radical.Base);
    }

    private static bool HasCharacter(MathArgument argument, char c)
    {
        foreach (MathNode node in argument.Nodes)
        {
            if (node is not MathRun run || run.Text.Contains(c, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void Nary(MathNary nary)
    {
        string op = nary.EffectiveOperator;
        if (Rune.DecodeFromUtf16(op, out Rune rune, out int length) == System.Buffers.OperationStatus.Done && length == op.Length
            && LatexSymbols.TryGetCommand(rune.Value, out ReadOnlySpan<char> name)
            && LatexSymbols.TryGetSymbol(name, out LatexSymbol symbol) && symbol.Kind == LatexSymbolKind.LargeOperator)
        {
            _out.Command(name);
        }
        else
        {
            _losses.Add("operator", "an operator without a large-operator command was written as its character");
            foreach (Rune part in op.EnumerateRunes())
            {
                LatexRunWriter.WriteCharacter(part.Value, _out, _unicode, _losses);
            }
        }

        if (nary.Grow == true)
        {
            _losses.Add("growing operator", "the growth of the operator was dropped");
        }

        if (nary.EffectiveLimitLocation != MathNary.DefaultLimitLocation(op))
        {
            _out.Command(nary.EffectiveLimitLocation == MathLimitLocation.UnderOver ? "limits" : "nolimits");
        }

        NaryScript('_', nary.Subscript, nary.EffectiveHideSubscript);
        NaryScript('^', nary.Superscript, nary.EffectiveHideSuperscript);
        Braced(nary.Base);
    }

    private void NaryScript(char marker, MathArgument argument, bool hidden)
    {
        if (!hidden)
        {
            Script(marker, argument);
        }
        else if (argument.Nodes.Count > 0)
        {
            _losses.Add("hidden limit", "the content of a hidden limit was dropped");
        }
    }

    private void Delimiter(MathDelimiter delimiter)
    {
        if (delimiter.EffectiveShape != MathDelimiterShape.Centered)
        {
            _losses.Add("delimiter shape", "the shape of the delimiters was dropped");
        }

        string begin = delimiter.EffectiveBeginCharacter;
        string end = delimiter.EffectiveEndCharacter;
        IReadOnlyList<MathArgument> arguments = delimiter.Arguments;
        if (!delimiter.EffectiveGrow)
        {
            _losses.Add("fixed-size delimiters", "delimiters that do not grow were written as plain characters");
            PlainText(begin);
            for (int i = 0; i < arguments.Count; i++)
            {
                if (i > 0)
                {
                    PlainText(delimiter.EffectiveSeparatorCharacter);
                }

                Nodes(arguments[i].Nodes);
            }

            PlainText(end);
            return;
        }

        if (begin == "(" && end == ")" && arguments.Count == 1 && arguments[0].Nodes is [MathFraction { EffectiveKind: MathFractionKind.NoBar } choose])
        {
            CheckSize(arguments[0]);
            _out.Command("binom");
            Argument(choose.Numerator);
            Argument(choose.Denominator);
            return;
        }

        _out.Command("left");
        DelimiterToken(begin);
        for (int i = 0; i < arguments.Count; i++)
        {
            if (i > 0)
            {
                string separator = delimiter.EffectiveSeparatorCharacter;
                if (separator.Length == 0 || (Rune.DecodeFromUtf16(separator, out Rune rune, out int length) == System.Buffers.OperationStatus.Done
                    && length == separator.Length && DelimiterForms.TryGetLatexName(rune.Value, out _)))
                {
                    _out.Command("middle");
                    DelimiterToken(separator);
                }
                else
                {
                    // \middle takes only a delimiter; any other separator stays visible as text.
                    _losses.Add("separator", "a separator that is no LaTeX delimiter was written as text");
                    PlainText(separator);
                }
            }

            CheckSize(arguments[i]);
            Nodes(arguments[i].Nodes);
        }

        _out.Command("right");
        DelimiterToken(end);
    }

    private void PlainText(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            LatexRunWriter.WriteCharacter(rune.Value, _out, _unicode, _losses);
        }
    }

    // The token after \left, \middle and \right: "." for none, else a character of the delimiter table.
    private void DelimiterToken(string text)
    {
        if (text.Length == 0)
        {
            _out.Append('.');
            return;
        }

        if (Rune.DecodeFromUtf16(text, out Rune rune, out int length) != System.Buffers.OperationStatus.Done || length != text.Length
            || !DelimiterForms.TryGetLatexName(rune.Value, out string name))
        {
            _losses.Add("delimiter", "a delimiter character without a LaTeX form was left out");
            _out.Append('.');
            return;
        }

        if (name.Length > 1 && name[0] == '\\' && LatexSymbols.TryGetSymbol(name.AsSpan(1), out LatexSymbol symbol) && symbol.CodePoint == rune.Value
            && !(_unicode && rune.Value >= 0x80))
        {
            _out.Command(name.AsSpan(1));
        }
        else if (rune.Value is '{' or '}' or '\\')
        {
            LatexRunWriter.WriteCharacter(rune.Value, _out, _unicode, _losses);
        }
        else
        {
            _out.Append(text);
        }
    }

    // ------------------------------------------------------------------ functions

    private bool IsFunctionRun(MathArgument argument, out string name)
    {
        if (argument.Nodes is [MathRun run] && run.DeclaredProperties.NormalText is null && run.DeclaredProperties.Style is null && run.DeclaredProperties.Script is null
            && !HasColor(run) && run.DeclaredProperties.AlignmentPoint != true && LatexStructureMapper.IsFunctionName(run.Text))
        {
            name = run.Text;
            return true;
        }

        name = string.Empty;
        return false;
    }

    private void Function(MathFunction function)
    {
        CheckSize(function.Name);
        if (!TryFunctionCommand(function.Name))
        {
            IReadOnlyList<MathNode> nodes = function.Name.Nodes;
            (MathArgument? @base, MathArgument? lower, MathArgument? upper) = nodes switch
            {
                [MathUpperLimit { Base.Nodes: [MathLowerLimit inner] } both] => (inner.Base, inner.Limit, both.Limit),
                [MathLowerLimit low] => (low.Base, low.Limit, null),
                [MathUpperLimit up] => (up.Base, (MathArgument?)null, up.Limit),
                _ => (null, null, null),
            };
            _out.Command("operatorname");
            if (@base is not null && @base.Nodes is [MathRun])
            {
                _out.Append('*');
                Braced(@base);
                if (lower is not null)
                {
                    Script('_', lower);
                }

                if (upper is not null)
                {
                    Script('^', upper);
                }
            }
            else
            {
                Braced(function.Name);
            }
        }

        Braced(function.Base);
    }

    // \sin, \sin^{2}, \lim_{x}: a known name, plain, with scripts or with limits.
    private bool TryFunctionCommand(MathArgument name)
    {
        MathArgument? subscript = null;
        MathArgument? superscript = null;
        bool limits = false;
        string command;
        if (!IsFunctionRun(name, out command))
        {
            switch (name.Nodes)
            {
                case [MathSubscript sub] when IsFunctionRun(sub.Base, out command):
                    subscript = sub.Subscript;
                    break;
                case [MathSuperscript sup] when IsFunctionRun(sup.Base, out command):
                    superscript = sup.Superscript;
                    break;
                case [MathSubSuperscript both] when IsFunctionRun(both.Base, out command):
                    subscript = both.Subscript;
                    superscript = both.Superscript;
                    break;
                case [MathLowerLimit low] when IsFunctionRun(low.Base, out command):
                    subscript = low.Limit;
                    limits = true;
                    break;
                case [MathUpperLimit { Base.Nodes: [MathLowerLimit inner] } up] when IsFunctionRun(inner.Base, out command):
                    subscript = inner.Limit;
                    superscript = up.Limit;
                    limits = true;
                    break;
                case [MathUpperLimit up] when IsFunctionRun(up.Base, out command):
                    superscript = up.Limit;
                    limits = true;
                    break;
                default:
                    return false;
            }
        }

        _out.Command(command);
        if (subscript is null && superscript is null)
        {
            return true;
        }

        if (limits != LatexStructureMapper.TakesLimits(command))
        {
            _out.Command(limits ? "limits" : "nolimits");
        }

        if (subscript is not null)
        {
            Script('_', subscript);
        }

        if (superscript is not null)
        {
            Script('^', superscript);
        }

        return true;
    }

    // ------------------------------------------------------------------ accents, groups and limits

    private void Accent(MathAccent accent)
    {
        string character = accent.EffectiveCharacter;
        if (character.Length == 0)
        {
            _losses.Add("accent", "an accent without a character was dropped");
            Braced(accent.Base);
            return;
        }

        int codePoint = char.ConvertToUtf32(character, 0);
        if (AccentForms.TryGet(codePoint, out AccentForm form) && form.Position == AccentPosition.Over
            && (form.Command ?? form.WideCommand) is { } command && LatexCommands.TryGet(command, out _))
        {
            if (form.Combining != codePoint)
            {
                _losses.Add("accent", "a spacing accent character was written as the accent command");
            }

            _out.Command(command);
            Braced(accent.Base);
            return;
        }

        _losses.Add("accent", "an accent without a command was written as a character set over or under the base");
        bool under = AccentForms.TryGet(codePoint, out form) && form.Position == AccentPosition.Under;
        Stacked(under ? "underset" : "overset", character, accent.Base);
    }

    private void Stacked(string command, string character, MathArgument @base)
    {
        _out.Command(command);
        _out.Append('{');
        PlainText(character);
        _out.Append('}');
        Braced(@base);
    }

    private static string? BraceCommand(MathGroupCharacter group)
    {
        return (group.EffectiveCharacter, group.EffectivePosition) switch
        {
            ("\u23DE", MathVerticalPosition.Top) => "overbrace",
            ("\u23DF", MathVerticalPosition.Bottom) => "underbrace",
            ("\u23B4", MathVerticalPosition.Top) => "overbracket",
            ("\u23B5", MathVerticalPosition.Bottom) => "underbracket",
            ("\u23DC", MathVerticalPosition.Top) => "overparen",
            ("\u23DD", MathVerticalPosition.Bottom) => "underparen",
            _ => null,
        };
    }

    private static string? ArrowCommand(MathGroupCharacter group)
    {
        return (group.EffectiveCharacter, group.EffectivePosition) switch
        {
            ("\u2192", MathVerticalPosition.Top) => "xrightarrow",
            ("\u2190", MathVerticalPosition.Top) => "xleftarrow",
            _ => null,
        };
    }

    private void Group(MathGroupCharacter group)
    {
        if (BraceCommand(group) is { } brace)
        {
            _out.Command(brace);
            Braced(group.Base);
        }
        else if (ArrowCommand(group) is { } arrow)
        {
            Arrow(arrow, group.Base, null);
        }
        else
        {
            _losses.Add("grouping character", "a grouping character without a command was written as a character set over or under the base");
            Stacked(group.EffectivePosition == MathVerticalPosition.Top ? "overset" : "underset", group.EffectiveCharacter, group.Base);
        }
    }

    // \xrightarrow[below]{above}.
    private void Arrow(string command, MathArgument below, MathArgument? above)
    {
        _out.Command(command);
        if (below.Nodes.Count > 0)
        {
            CheckSize(below);
            _out.Append('[');
            bool wrap = HasCharacter(below, ']');
            if (wrap)
            {
                _out.Append('{');
            }

            Nodes(below.Nodes);
            if (wrap)
            {
                _out.Append('}');
            }

            _out.Append(']');
        }

        if (above is null)
        {
            _out.Append("{}");
        }
        else
        {
            Braced(above);
        }
    }

    private void LowerLimit(MathLowerLimit lower)
    {
        // \underbrace{a}_{t}, also with the other limit of an \overbrace.
        switch (lower.Base.Nodes)
        {
            case [MathGroupCharacter { EffectivePosition: MathVerticalPosition.Bottom } group] when BraceCommand(group) is { } brace:
                _out.Command(brace);
                Braced(group.Base);
                Script('_', lower.Limit);
                return;
            case [MathUpperLimit { Base.Nodes: [MathGroupCharacter { EffectivePosition: MathVerticalPosition.Top } over] } upper] when BraceCommand(over) is { } brace:
                _out.Command(brace);
                Braced(over.Base);
                Script('^', upper.Limit);
                Script('_', lower.Limit);
                return;
            default:
                _out.Command("underset");
                Braced(lower.Limit);
                Braced(lower.Base);
                return;
        }
    }

    private void UpperLimit(MathUpperLimit upper)
    {
        switch (upper.Base.Nodes)
        {
            case [MathGroupCharacter { EffectivePosition: MathVerticalPosition.Top } group] when BraceCommand(group) is { } brace:
                _out.Command(brace);
                Braced(group.Base);
                Script('^', upper.Limit);
                return;
            case [MathGroupCharacter group] when ArrowCommand(group) is { } arrow && upper.Limit.Nodes.Count > 0:
                Arrow(arrow, group.Base, upper.Limit);
                return;
            case [MathLowerLimit { Base.Nodes: [MathGroupCharacter { EffectivePosition: MathVerticalPosition.Bottom } under] } lower] when BraceCommand(under) is { } brace:
                _out.Command(brace);
                Braced(under.Base);
                Script('_', lower.Limit);
                Script('^', upper.Limit);
                return;
            default:
                _out.Command("overset");
                Braced(upper.Limit);
                Braced(upper.Base);
                return;
        }
    }

    // ------------------------------------------------------------------ environments

    private void Begin(string name)
    {
        _out.Command("begin");
        _out.Append('{');
        _out.Append(name);
        _out.Append('}');
    }

    private void End(string name)
    {
        _out.Command("end");
        _out.Append('{');
        _out.Append(name);
        _out.Append('}');
    }

    private void Position(MathVerticalAlignment alignment)
    {
        if (alignment == MathVerticalAlignment.Top)
        {
            _out.Append("[t]");
        }
        else if (alignment == MathVerticalAlignment.Bottom)
        {
            _out.Append("[b]");
        }
    }

    private void Matrix(MathMatrix matrix)
    {
        if (matrix.RowSpacingRule is not null || matrix.RowSpacing is not null || matrix.ColumnGapRule is not null || matrix.ColumnGap is not null
            || matrix.MinColumnWidth is not null || matrix.HidePlaceholders is not null)
        {
            _losses.Add("matrix spacing", "the spacing settings of a matrix were dropped");
        }

        MathVerticalAlignment alignment = matrix.BaseJustification is { } declared && declared != MathVerticalAlignment.Center ? declared : MathVerticalAlignment.Center;
        char[] columns = new char[matrix.ColumnCount];
        bool aligned = false;
        for (int c = 0; c < columns.Length; c++)
        {
            columns[c] = matrix.GetColumnAlignment(c) switch
            {
                MathHorizontalAlignment.Left => 'l',
                MathHorizontalAlignment.Right => 'r',
                _ => 'c',
            };
            aligned |= columns[c] != 'c';
        }

        bool small = !aligned && alignment == MathVerticalAlignment.Center;
        for (int r = 0; r < matrix.RowCount && small; r++)
        {
            for (int c = 0; c < matrix.ColumnCount && small; c++)
            {
                small = matrix[r, c].EffectiveArgumentSize == -1;
            }
        }

        bool array = !small && (aligned || alignment != MathVerticalAlignment.Center);
        string name = small ? "smallmatrix" : array ? "array" : "matrix";
        Begin(name);
        if (array)
        {
            Position(alignment);
            _out.Append('{');
            _out.Append(columns);
            _out.Append('}');
        }

        for (int r = 0; r < matrix.RowCount; r++)
        {
            if (r > 0)
            {
                _out.RowBreak();
            }

            for (int c = 0; c < matrix.ColumnCount; c++)
            {
                if (c > 0)
                {
                    _out.Append('&');
                }

                MathArgument cell = matrix[r, c];
                if (!small)
                {
                    CheckSize(cell);
                }

                // A last row of one empty cell would be read as no row.
                if (cell.Nodes.Count == 0 && matrix.ColumnCount == 1 && r == matrix.RowCount - 1)
                {
                    _out.Append("{}");
                }

                Nodes(cell.Nodes);
            }
        }

        End(name);
    }

    private void EquationArray(MathEquationArray array)
    {
        if (array.MaximumDistribution == true || array.ObjectDistribution == true)
        {
            _losses.Add("distribution flags", "the distribution flags of an equation array were dropped");
        }

        if (array.RowSpacingRule is not null || array.RowSpacing is not null)
        {
            _losses.Add("row spacing", "the row spacing of an equation array was dropped");
        }

        bool alignment = false;
        foreach (MathArgument row in array.Rows)
        {
            foreach (MathNode node in row.Nodes)
            {
                alignment |= node is MathRun { Properties.AlignmentPoint: true };
            }
        }

        string name = alignment ? "aligned" : "gathered";
        Begin(name);
        Position(array.EffectiveBaseJustification);
        for (int r = 0; r < array.Rows.Count; r++)
        {
            if (r > 0)
            {
                _out.RowBreak();
            }

            MathArgument row = array.Rows[r];
            CheckSize(row);
            int start = _out.Length;

            if (r == 0)
            {
                _out.NoBracketNext();
            }

            foreach (MathNode node in row.Nodes)
            {
                if (node is MathRun { Properties.AlignmentPoint: true } run)
                {
                    _out.Append('&');
                    LatexRunWriter.Write(run, _out, _unicode, _losses, _colors);
                }
                else
                {
                    Node(node);
                }
            }

            if (_out.Length == start && r == array.Rows.Count - 1)
            {
                _out.Append("{}");
            }
        }

        End(name);
    }

    // ------------------------------------------------------------------ boxes and phantoms

    private void BorderBox(MathBorderBox box)
    {
        bool sides = !box.EffectiveHideTop && !box.EffectiveHideBottom && !box.EffectiveHideLeft && !box.EffectiveHideRight;
        bool none = box.EffectiveHideTop && box.EffectiveHideBottom && box.EffectiveHideLeft && box.EffectiveHideRight;
        bool up = box.EffectiveStrikeBottomLeftToTopRight;
        bool down = box.EffectiveStrikeTopLeftToBottomRight;
        bool straight = box.EffectiveStrikeHorizontal || box.EffectiveStrikeVertical;
        if (none && !straight && (up || down))
        {
            _out.Command(up && down ? "xcancel" : up ? "cancel" : "bcancel");
        }
        else
        {
            if (!sides || straight || up || down)
            {
                _losses.Add("partial border", "a partial border or a strike of a border box was written as a full box");
            }

            _out.Command("boxed");
        }

        Braced(box.Base);
    }

    private void Phantom(MathPhantom phantom)
    {
        if (phantom.Transparent == true)
        {
            _losses.Add("transparent phantom", "the transparency of a phantom was dropped");
        }

        bool width = phantom.EffectiveZeroWidth;
        bool ascent = phantom.EffectiveZeroAscent;
        bool descent = phantom.EffectiveZeroDescent;
        if (!phantom.EffectiveShow)
        {
            string name = (width, ascent, descent) switch
            {
                (false, true, true) => "hphantom",
                (true, false, false) => "vphantom",
                _ => "phantom",
            };
            if (name == "phantom" && (width || ascent || descent))
            {
                _losses.Add("phantom", "the dimensions of a phantom were approximated");
            }

            _out.Command(name);
        }
        else
        {
            if (width || !(ascent || descent))
            {
                _losses.Add("phantom", "a shown phantom without a LaTeX form was approximated");
            }

            if (!ascent && !descent && !width)
            {
                Braced(phantom.Base);
                return;
            }

            _out.Command("smash");
            if (ascent != descent)
            {
                _out.Append(ascent ? "[t]" : "[b]");
            }
        }

        Braced(phantom.Base);
    }
}
