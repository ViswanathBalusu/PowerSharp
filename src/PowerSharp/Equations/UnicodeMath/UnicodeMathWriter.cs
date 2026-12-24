// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Equations;

/// <summary>
/// Writes math content as UnicodeMath, the linear format of Unicode Technical Note #28 (version 3.3), for every structure of the model
/// (spec 19 section 6.5.3, FR-MTH-160).
/// </summary>
/// <remarks>
/// <para>
/// The forms are those of the note and of the spec: fractions <c>a/b</c> (stack U+00A6, skewed U+2044, linear U+2215), scripts
/// <c>_</c> and <c>^</c>, pre-scripts <c>(_a^b)c</c>, n-ary operators with their limits and U+2592 before the body, radicals
/// U+221A, U+221B, U+221C and <c>√(n&amp;a)</c>, delimiters with U+2502 separators, matrices <c>■(a&amp;b@c&amp;d)</c>, equation
/// arrays <c>█(…@…)</c>, accents as combining marks after the base, over and under bars and group characters as operators applied to
/// the operand, limits with U+252C (below) and U+2534 (above), boxes U+25A1, border boxes U+25AD, phantoms U+27E1 and its smash
/// variants, and function application U+2061.
/// </para>
/// <para>
/// Operands: an operand that is a simple token (letters, digits and combining marks, numbers with a decimal separator) is written bare.
/// The operands of fractions, scripts, radicals, bars and boxes are parenthesized otherwise; the reader removes those outermost
/// parentheses, so an operand that is itself a delimiter gets a second pair that stays. The operands that must keep their parentheses
/// (a linear fraction, an n-ary body, a function argument) and the base of a script are grouped with the invisible brackets U+3016
/// and U+3017 instead. A space, which the reader removes, separates a structure that ends with an operand from a following operand
/// character and a structure that starts with a base from a preceding operand character.
/// </para>
/// <para>
/// Letters of runs with a declared style or alphabet are written as mathematical alphanumeric symbols; runs of ordinary text are
/// enclosed in double quotes; the characters that have a role in UnicodeMath are preceded by the backslash. Preserved nodes have no
/// UnicodeMath form: they are left out and counted. Not written because UnicodeMath has no form for them: the growth and shape of
/// delimiters, the column alignment and spacing of matrices, the vertical justification of group characters, the break properties and
/// the control properties. Limits of an n-ary operator that are shown but empty are left out too.
/// </para>
/// <para>
/// The walk is iterative: the nodes and arguments wait on an explicit stack, so the depth of a tree costs heap, not call stack.
/// Output depends only on the tree; no culture is consulted.
/// </para>
/// </remarks>
internal static class UnicodeMathWriter
{
    /// <summary>Writes a zone or a paragraph as UnicodeMath.</summary>
    /// <param name="content">The content. A paragraph with several zones becomes an equation array with one row per zone.</param>
    /// <returns>The linear text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    internal static string Write(MathContent content)
    {
        return Write(content, out _);
    }

    /// <summary>Writes a zone or a paragraph as UnicodeMath and reports the preserved nodes that were left out.</summary>
    /// <param name="content">The content.</param>
    /// <param name="preservedNodesDropped">The number of preserved nodes that have no UnicodeMath form.</param>
    /// <returns>The linear text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    internal static string Write(MathContent content, out int preservedNodesDropped)
    {
        ArgumentNullException.ThrowIfNull(content);
        var engine = new Engine();
        string text;
        if (content is MathParagraph paragraph)
        {
            text = engine.WriteParagraph(paragraph);
        }
        else
        {
            text = engine.WriteNodes(((MathZone)content).Nodes, alignment: false).Text;
        }

        preservedNodesDropped = engine.PreservedDropped;
        return text;
    }

    /// <summary>Writes one node as UnicodeMath.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The linear text of the node; empty for a preserved node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    internal static string Write(MathNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new Engine().WriteNodes([node], alignment: false).Text;
    }

    /// <summary>Writes the content of an argument as UnicodeMath, without the grouping that a structure would add around it.</summary>
    /// <param name="argument">The argument.</param>
    /// <returns>The linear text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="argument"/> is <see langword="null"/>.</exception>
    internal static string Write(MathArgument argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        return new Engine().WriteNodes(argument.Nodes, alignment: false).Text;
    }

    private enum FragmentKind : byte
    {
        /// <summary>No text.</summary>
        Empty,

        /// <summary>A simple operand: letters, digits, marks, numbers.</summary>
        Atom,

        /// <summary>One construct that a larger construct takes as its operand without grouping.</summary>
        Operand,

        /// <summary>One delimiter whose brackets are real characters.</summary>
        Bracketed,

        /// <summary>Anything else: it needs grouping wherever an operand is expected.</summary>
        Other,
    }

    [Flags]
    private enum FragmentFlags : byte
    {
        None = 0,

        /// <summary>The text ends with an operand that a following operand character would extend.</summary>
        EndsOpen = 1,

        /// <summary>The text starts with an operand that a preceding operand character would join.</summary>
        BindsLeft = 2,

        /// <summary>The text starts with the base of a script, which joins a preceding word or number of ASCII characters.</summary>
        ScriptBase = 4,

        /// <summary>The text is a horizontal bracket operator applied to its operand.</summary>
        HorizontalBracket = 8,
    }

    private readonly struct Fragment
    {
        private readonly string? _text;

        internal Fragment(string text, FragmentKind kind, FragmentFlags flags = FragmentFlags.None)
        {
            _text = text;
            Kind = kind;
            Flags = flags;
        }

        internal static Fragment Empty => new(string.Empty, FragmentKind.Empty);

        internal string Text => _text ?? string.Empty;

        internal FragmentKind Kind { get; }

        internal FragmentFlags Flags { get; }

        internal bool Has(FragmentFlags flag)
        {
            return (Flags & flag) != 0;
        }
    }

    // One entry of the explicit stack: either an argument that is being written (Node is null) or a structure that waits for its
    // arguments.
    private sealed class Frame
    {
        internal Frame(IReadOnlyList<MathNode> nodes, bool alignment, Frame? parent, int slot)
        {
            Nodes = nodes;
            Alignment = alignment;
            Parent = parent;
            Slot = slot;
        }

        internal Frame(MathNode node, MathArgument[] arguments)
        {
            Node = node;
            Arguments = arguments;
            Results = new Fragment[arguments.Length];
        }

        internal MathNode? Node { get; }

        internal MathArgument[] Arguments { get; } = [];

        internal Fragment[] Results { get; } = [];

        internal int Next { get; set; }

        internal IReadOnlyList<MathNode> Nodes { get; } = [];

        internal int Index { get; set; }

        internal List<Fragment> Children { get; } = [];

        internal bool Alignment { get; }

        internal int AlignmentPoints { get; set; }

        internal Frame? Parent { get; }

        internal int Slot { get; }
    }

    private sealed class Engine
    {
        internal int PreservedDropped { get; private set; }

        internal string WriteParagraph(MathParagraph paragraph)
        {
            IReadOnlyList<MathZone> zones = paragraph.Zones;
            if (zones.Count == 0)
            {
                return string.Empty;
            }

            if (zones.Count == 1)
            {
                return WriteNodes(zones[0].Nodes, alignment: false).Text;
            }

            var builder = new StringBuilder();
            builder.Append(UnicodeMathCharacters.EquationArray).Append('(');
            for (int i = 0; i < zones.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append('@');
                }

                builder.Append(WriteNodes(zones[i].Nodes, alignment: true).Text);
            }

            return builder.Append(')').ToString();
        }

        internal Fragment WriteNodes(IReadOnlyList<MathNode> nodes, bool alignment)
        {
            var stack = new Stack<Frame>();
            stack.Push(new Frame(nodes, alignment, parent: null, slot: 0));
            Fragment result = Fragment.Empty;
            while (stack.Count > 0)
            {
                Frame top = stack.Peek();
                if (top.Node is null)
                {
                    if (top.Index < top.Nodes.Count)
                    {
                        MathNode node = top.Nodes[top.Index];
                        top.Index++;
                        switch (node)
                        {
                            case MathRun run:
                                AddChild(top, WriteRun(run), run.DeclaredProperties.EffectiveAlignmentPoint);
                                break;
                            case PreservedMathNode:
                                PreservedDropped++;
                                break;
                            default:
                                stack.Push(new Frame(node, ArgumentsOf(node)));
                                break;
                        }
                    }
                    else
                    {
                        Fragment finished = Combine(top.Children);
                        stack.Pop();
                        if (top.Parent is null)
                        {
                            result = finished;
                        }
                        else
                        {
                            top.Parent.Results[top.Slot] = finished;
                        }
                    }
                }
                else if (top.Next < top.Arguments.Length)
                {
                    MathArgument argument = top.Arguments[top.Next];
                    bool rowOfArray = top.Node is MathEquationArray;
                    stack.Push(new Frame(argument.Nodes, rowOfArray, top, top.Next));
                    top.Next++;
                }
                else
                {
                    Fragment composed = Compose(top.Node, top.Results);
                    stack.Pop();
                    AddChild(stack.Peek(), composed, top.Node is MathBox { EffectiveAlignmentPoint: true });
                }
            }

            return result;
        }

        private static void AddChild(Frame frame, Fragment fragment, bool alignmentPoint)
        {
            if (alignmentPoint && frame.Alignment)
            {
                // Every odd ampersand of a line is an alignment point and every even one a spacer (UTN #28 section 3.19).
                frame.AlignmentPoints++;
                string prefix = frame.AlignmentPoints == 1 ? "&" : "&&";
                frame.Children.Add(new Fragment(prefix + fragment.Text, FragmentKind.Other, fragment.Flags & FragmentFlags.EndsOpen));
            }
            else if (fragment.Kind != FragmentKind.Empty)
            {
                frame.Children.Add(fragment);
            }
        }

        private static MathArgument[] ArgumentsOf(MathNode node)
        {
            switch (node)
            {
                case MathFraction fraction:
                    return [fraction.Numerator, fraction.Denominator];
                case MathRadical radical:
                    return [radical.Degree, radical.Base];
                case MathSubscript subscript:
                    return [subscript.Base, subscript.Subscript];
                case MathSuperscript superscript:
                    return [superscript.Base, superscript.Superscript];
                case MathSubSuperscript subSuperscript:
                    return [subSuperscript.Base, subSuperscript.Subscript, subSuperscript.Superscript];
                case MathPreSubSuperscript preScripts:
                    return [preScripts.Base, preScripts.Subscript, preScripts.Superscript];
                case MathNary nary:
                    return [nary.Subscript, nary.Superscript, nary.Base];
                case MathDelimiter delimiter:
                    return [.. delimiter.Arguments];
                case MathMatrix matrix:
                    return CellsOf(matrix);
                case MathEquationArray array:
                    return [.. array.Rows];
                case MathAccent accent:
                    return [accent.Base];
                case MathBar bar:
                    return [bar.Base];
                case MathBorderBox borderBox:
                    return [borderBox.Base];
                case MathBox box:
                    return [box.Base];
                case MathPhantom phantom:
                    return [phantom.Base];
                case MathGroupCharacter group:
                    return [group.Base];
                case MathFunction function:
                    return [function.Name, function.Base];
                case MathLowerLimit lower:
                    return [lower.Base, lower.Limit];
                case MathUpperLimit upper:
                    return [upper.Base, upper.Limit];
                default:
                    throw new InvalidOperationException("UnicodeMath has no form for " + node.DiagnosticName + ".");
            }
        }

        private static MathArgument[] CellsOf(MathMatrix matrix)
        {
            var cells = new MathArgument[matrix.RowCount * matrix.ColumnCount];
            int index = 0;
            for (int row = 0; row < matrix.RowCount; row++)
            {
                for (int column = 0; column < matrix.ColumnCount; column++)
                {
                    cells[index++] = matrix[row, column];
                }
            }

            return cells;
        }

        private static Fragment WriteRun(MathRun run)
        {
            string text = run.Text;
            if (text.Length == 0)
            {
                return Fragment.Empty;
            }

            var builder = new StringBuilder(text.Length + 4);
            if (run.DeclaredProperties.EffectiveNormalText)
            {
                UnicodeMathCharacters.AppendQuoted(builder, text);
                return new Fragment(builder.ToString(), FragmentKind.Operand);
            }

            string mapped = UnicodeMathCharacters.MapStyledLetters(text, run.DeclaredProperties.Script, run.DeclaredProperties.Style);
            UnicodeMathCharacters.AppendLiteral(builder, mapped);
            FragmentKind kind = UnicodeMathCharacters.IsAtomText(mapped) ? FragmentKind.Atom : FragmentKind.Other;
            return new Fragment(builder.ToString(), kind);
        }

        // Joins the nodes of one argument. A space is added where the reader would otherwise take a following operand character into
        // the operand of the construct before, or a preceding operand character into the base of the construct after.
        private static Fragment Combine(List<Fragment> children)
        {
            if (children.Count == 0)
            {
                return Fragment.Empty;
            }

            if (children.Count == 1)
            {
                return children[0];
            }

            var builder = new StringBuilder();
            bool allAtoms = true;
            for (int i = 0; i < children.Count; i++)
            {
                Fragment current = children[i];
                if (i > 0 && NeedsSpace(children[i - 1], current))
                {
                    builder.Append(' ');
                }

                builder.Append(current.Text);
                allAtoms &= current.Kind == FragmentKind.Atom;
            }

            FragmentFlags flags = (children[^1].Flags & FragmentFlags.EndsOpen) | (children[0].Flags & (FragmentFlags.BindsLeft | FragmentFlags.ScriptBase));
            return new Fragment(builder.ToString(), allAtoms ? FragmentKind.Atom : FragmentKind.Other, flags);
        }

        private static bool NeedsSpace(Fragment previous, Fragment current)
        {
            string before = previous.Text;
            string after = current.Text;
            if (before.Length == 0 || after.Length == 0)
            {
                return false;
            }

            Rune last = UnicodeMathCharacters.LastRune(before);
            Rune first = UnicodeMathCharacters.FirstRune(after);
            if (!UnicodeMathCharacters.ContinuesOperand(last) || !UnicodeMathCharacters.StartsOperand(first))
            {
                return false;
            }

            if (previous.Has(FragmentFlags.EndsOpen) || current.Has(FragmentFlags.BindsLeft))
            {
                return true;
            }

            return current.Has(FragmentFlags.ScriptBase)
                && UnicodeMathCharacters.IsAsciiAlphanumeric(last)
                && UnicodeMathCharacters.IsAsciiAlphanumeric(first);
        }

        private static Fragment Compose(MathNode node, Fragment[] results)
        {
            switch (node)
            {
                case MathFraction fraction:
                    return ComposeFraction(fraction.EffectiveKind, results[0], results[1]);
                case MathSubscript:
                    return ComposeScripts(results[0], results[1], null);
                case MathSuperscript:
                    return ComposeScripts(results[0], null, results[1]);
                case MathSubSuperscript:
                    return ComposeScripts(results[0], results[1], results[2]);
                case MathPreSubSuperscript:
                    return ComposePreScripts(results[0], results[1], results[2]);
                case MathNary nary:
                    return ComposeNary(nary, results[0], results[1], results[2]);
                case MathRadical radical:
                    return ComposeRadical(radical, results[0], results[1]);
                case MathDelimiter delimiter:
                    return ComposeDelimiter(delimiter, results);
                case MathMatrix matrix:
                    return ComposeMatrix(matrix, results);
                case MathEquationArray:
                    return ComposeEquationArray(results);
                case MathAccent accent:
                    return ComposeAccent(accent, results[0]);
                case MathBar bar:
                    return ComposeBar(bar, results[0]);
                case MathGroupCharacter group:
                    return ComposeGroupCharacter(group, results[0]);
                case MathLowerLimit:
                    return ComposeLimit(UnicodeMathCharacters.Below, results[0], results[1]);
                case MathUpperLimit:
                    return ComposeLimit(UnicodeMathCharacters.Above, results[0], results[1]);
                case MathFunction:
                    return ComposeFunction(results[0], results[1]);
                case MathBox box:
                    return ComposeBox(box, results[0]);
                case MathBorderBox borderBox:
                    return ComposeBorderBox(borderBox, results[0]);
                case MathPhantom phantom:
                    return ComposePhantom(phantom, results[0]);
                default:
                    throw new InvalidOperationException("UnicodeMath has no form for " + node.DiagnosticName + ".");
            }
        }

        // The operand of a construct whose reader removes the outermost parentheses (fractions, scripts, radicals, boxes, bars).
        private static string Parenthesized(Fragment operand, bool allowConstruct)
        {
            switch (operand.Kind)
            {
                case FragmentKind.Empty:
                    return "()";
                case FragmentKind.Atom:
                    return operand.Text;
                case FragmentKind.Operand when allowConstruct:
                    return operand.Text;
                default:
                    return "(" + operand.Text + ")";
            }
        }

        // Like Parenthesized, but an empty operand stays empty (the empty side of a pre-script).
        private static string ParenthesizedOrEmpty(Fragment operand)
        {
            return operand.Kind == FragmentKind.Empty ? string.Empty : Parenthesized(operand, allowConstruct: false);
        }

        // The operand of a construct that keeps its own brackets (n-ary body, function argument, linear fraction): bare when it is one
        // operand, else enclosed in the invisible brackets that disappear on build-up.
        private static string Grouped(Fragment operand)
        {
            switch (operand.Kind)
            {
                case FragmentKind.Atom:
                case FragmentKind.Operand:
                case FragmentKind.Bracketed:
                    return operand.Text;
                case FragmentKind.Empty:
                    return GroupText(string.Empty);
                default:
                    return GroupText(operand.Text);
            }
        }

        // The base of a script, a limit or a pre-script: a single character, a number, a function name or a bracketed expression is
        // bare; anything else is grouped.
        private static string BaseOperand(Fragment operand)
        {
            string text = operand.Text;
            switch (operand.Kind)
            {
                case FragmentKind.Atom
                    when UnicodeMathCharacters.IsSingleCluster(text) || UnicodeMathCharacters.IsNumber(text) || UnicodeMathCharacters.IsFunctionName(text):
                case FragmentKind.Bracketed:
                    return text;
                default:
                    return operand.Has(FragmentFlags.HorizontalBracket) ? text : GroupText(text);
            }
        }

        private static string GroupText(string text)
        {
            return UnicodeMathCharacters.GroupOpen + text + UnicodeMathCharacters.GroupClose;
        }

        private static Fragment ComposeFraction(MathFractionKind kind, Fragment numerator, Fragment denominator)
        {
            char op;
            string top;
            string bottom;
            switch (kind)
            {
                case MathFractionKind.NoBar:
                    op = UnicodeMathCharacters.Stack;
                    top = Parenthesized(numerator, allowConstruct: true);
                    bottom = Parenthesized(denominator, allowConstruct: true);
                    break;
                case MathFractionKind.Skewed:
                    op = UnicodeMathCharacters.SkewedFraction;
                    top = Parenthesized(numerator, allowConstruct: true);
                    bottom = Parenthesized(denominator, allowConstruct: true);
                    break;
                case MathFractionKind.Linear:
                    // The large linear fraction keeps the parentheses of its operands when it is built up (UTN #28 section 2.1).
                    op = UnicodeMathCharacters.LinearFraction;
                    top = Grouped(numerator);
                    bottom = Grouped(denominator);
                    break;
                default:
                    op = UnicodeMathCharacters.Fraction;
                    top = Parenthesized(numerator, allowConstruct: true);
                    bottom = Parenthesized(denominator, allowConstruct: true);
                    break;
            }

            return new Fragment(top + op + bottom, FragmentKind.Other, FragmentFlags.EndsOpen | FragmentFlags.BindsLeft);
        }

        private static Fragment ComposeScripts(Fragment baseFragment, Fragment? subscript, Fragment? superscript)
        {
            string baseText = BaseOperand(baseFragment);
            if (subscript is null && superscript is { } primed && UnicodeMathCharacters.IsPrimes(primed.Text))
            {
                // A prime follows its base directly (UTN #28 section 3.10).
                return new Fragment(baseText + primed.Text, FragmentKind.Operand, FragmentFlags.ScriptBase);
            }

            var builder = new StringBuilder(baseText);
            if (subscript is { } sub)
            {
                builder.Append('_').Append(Parenthesized(sub, allowConstruct: false));
            }

            if (superscript is { } sup)
            {
                builder.Append('^').Append(Parenthesized(sup, allowConstruct: false));
            }

            return new Fragment(builder.ToString(), FragmentKind.Operand, FragmentFlags.EndsOpen | FragmentFlags.ScriptBase);
        }

        private static Fragment ComposePreScripts(Fragment baseFragment, Fragment subscript, Fragment superscript)
        {
            string text = "(_" + ParenthesizedOrEmpty(subscript) + "^" + ParenthesizedOrEmpty(superscript) + ")" + BaseOperand(baseFragment);
            return new Fragment(text, FragmentKind.Other, FragmentFlags.EndsOpen | FragmentFlags.BindsLeft);
        }

        private static Fragment ComposeNary(MathNary nary, Fragment subscript, Fragment superscript, Fragment body)
        {
            string op = nary.EffectiveOperator;
            var builder = new StringBuilder();
            builder.Append(op.Length == 0 ? GroupText(string.Empty) : op);

            // The digit of the operator overrides the placement the reader would choose for it (UTN #28 section 3.4).
            MathLimitLocation location = nary.EffectiveLimitLocation;
            if (location != MathNary.DefaultLimitLocation(op))
            {
                builder.Append(location == MathLimitLocation.UnderOver ? '1' : '2');
            }

            if (!nary.EffectiveHideSubscript && subscript.Kind != FragmentKind.Empty)
            {
                builder.Append('_').Append(Parenthesized(subscript, allowConstruct: false));
            }

            if (!nary.EffectiveHideSuperscript && superscript.Kind != FragmentKind.Empty)
            {
                builder.Append('^').Append(Parenthesized(superscript, allowConstruct: false));
            }

            builder.Append(UnicodeMathCharacters.NaryOperand).Append(Grouped(body));
            return new Fragment(builder.ToString(), FragmentKind.Other, FragmentFlags.EndsOpen);
        }

        private static Fragment ComposeRadical(MathRadical radical, Fragment degree, Fragment radicand)
        {
            if (radical.EffectiveHideDegree || degree.Kind == FragmentKind.Empty)
            {
                return new Fragment(UnicodeMathCharacters.SquareRoot + Parenthesized(radicand, allowConstruct: true), FragmentKind.Operand, FragmentFlags.EndsOpen);
            }

            if (degree.Text is "3" or "4")
            {
                char root = degree.Text == "3" ? UnicodeMathCharacters.CubeRoot : UnicodeMathCharacters.FourthRoot;
                return new Fragment(root + Parenthesized(radicand, allowConstruct: true), FragmentKind.Operand, FragmentFlags.EndsOpen);
            }

            return new Fragment(UnicodeMathCharacters.SquareRoot + "(" + degree.Text + "&" + radicand.Text + ")", FragmentKind.Operand);
        }

        private static Fragment ComposeDelimiter(MathDelimiter delimiter, Fragment[] arguments)
        {
            string begin = delimiter.EffectiveBeginCharacter;
            string end = delimiter.EffectiveEndCharacter;
            string separator = delimiter.EffectiveSeparatorCharacter;
            var builder = new StringBuilder();
            builder.Append(OpenText(begin));
            for (int i = 0; i < arguments.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(SeparatorText(separator));
                }

                // UTN #28 section 3.1: the vertical bar is open or close by the evenness of its count, so an absolute value that holds
                // another vertical bar gets the clarifying parentheses, which the reader discards: |(|x|-|y|)|.
                string text = arguments[i].Text;
                bool clarify = begin == "|" && end == "|" && text.Contains('|', StringComparison.Ordinal);
                builder.Append(clarify ? "(" + text + ")" : text);
            }

            builder.Append(CloseText(end));
            bool bracketed = IsRegularOpen(begin) && IsRegularClose(end);
            return new Fragment(builder.ToString(), bracketed ? FragmentKind.Bracketed : FragmentKind.Other);
        }

        private static string OpenText(string begin)
        {
            if (begin.Length == 0)
            {
                return UnicodeMathCharacters.Open.ToString();
            }

            return IsRegularOpen(begin) ? begin : UnicodeMathCharacters.Open + begin;
        }

        private static string CloseText(string end)
        {
            if (end.Length == 0)
            {
                return UnicodeMathCharacters.Close.ToString();
            }

            return IsRegularClose(end) ? end : UnicodeMathCharacters.Close + end;
        }

        private static string SeparatorText(string separator)
        {
            switch (separator)
            {
                case "|":
                    return UnicodeMathCharacters.Separator.ToString();
                case "\u2223":
                    return separator;
                case "":
                    // No separator character: the arguments only sit next to each other.
                    return " ";
                default:
                    return UnicodeMathCharacters.MiddleSeparator + separator;
            }
        }

        // The characters the reader takes as the opening or closing delimiter without the \open and \close operators.
        private static bool IsRegularOpen(string begin)
        {
            return IsSingleRune(begin, out Rune rune)
                && (rune.Value is '|' or 0x2016 || MathClass.Get(rune.Value) == UnicodeMathClass.Opening);
        }

        private static bool IsRegularClose(string end)
        {
            return IsSingleRune(end, out Rune rune)
                && (rune.Value is '|' or 0x2016 || MathClass.Get(rune.Value) == UnicodeMathClass.Closing);
        }

        private static bool IsSingleRune(string text, out Rune rune)
        {
            if (text.Length == 0 || Rune.DecodeFromUtf16(text, out rune, out int length) != System.Buffers.OperationStatus.Done || length != text.Length)
            {
                rune = default;
                return false;
            }

            return true;
        }

        private static Fragment ComposeMatrix(MathMatrix matrix, Fragment[] cells)
        {
            var builder = new StringBuilder();
            builder.Append(UnicodeMathCharacters.Matrix).Append('(');
            int index = 0;
            for (int row = 0; row < matrix.RowCount; row++)
            {
                if (row > 0)
                {
                    builder.Append('@');
                }

                for (int column = 0; column < matrix.ColumnCount; column++)
                {
                    if (column > 0)
                    {
                        builder.Append('&');
                    }

                    builder.Append(cells[index++].Text);
                }
            }

            return new Fragment(builder.Append(')').ToString(), FragmentKind.Other);
        }

        private static Fragment ComposeEquationArray(Fragment[] rows)
        {
            var builder = new StringBuilder();
            builder.Append(UnicodeMathCharacters.EquationArray).Append('(');
            for (int i = 0; i < rows.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append('@');
                }

                builder.Append(rows[i].Text);
            }

            return new Fragment(builder.Append(')').ToString(), FragmentKind.Other);
        }

        private static Fragment ComposeAccent(MathAccent accent, Fragment baseFragment)
        {
            string mark = accent.EffectiveCharacter;
            if (mark.Length == 0)
            {
                return baseFragment;
            }

            if (IsSingleRune(mark, out Rune rune) && AccentForms.TryGet(rune.Value, out AccentForm form))
            {
                mark = char.ConvertFromUtf32(form.Combining);
            }

            if (baseFragment.Kind == FragmentKind.Atom && UnicodeMathCharacters.IsSingleCluster(baseFragment.Text))
            {
                // A combining mark after one character; the result is again a single character with marks.
                return new Fragment(baseFragment.Text + mark, FragmentKind.Atom);
            }

            return new Fragment("(" + baseFragment.Text + ")" + mark, FragmentKind.Operand);
        }

        private static Fragment ComposeBar(MathBar bar, Fragment baseFragment)
        {
            char op = bar.EffectivePosition == MathVerticalPosition.Top ? UnicodeMathCharacters.Overbar : UnicodeMathCharacters.Underbar;
            return new Fragment(op + Parenthesized(baseFragment, allowConstruct: true), FragmentKind.Operand, FragmentFlags.EndsOpen);
        }

        private static Fragment ComposeGroupCharacter(MathGroupCharacter group, Fragment baseFragment)
        {
            string character = group.EffectiveCharacter;
            MathVerticalPosition position = group.EffectivePosition;
            if (character.Length == 0)
            {
                return baseFragment;
            }

            if (IsSingleRune(character, out Rune rune) && HorizontalBracketPosition(rune.Value) is { } natural && natural == position)
            {
                // The horizontal brackets are operators applied to their operand (UTN #28 section 3.8).
                return new Fragment(
                    character + Parenthesized(baseFragment, allowConstruct: true),
                    FragmentKind.Operand,
                    FragmentFlags.EndsOpen | FragmentFlags.HorizontalBracket);
            }

            var builder = new StringBuilder(BaseOperand(baseFragment));
            builder.Append(position == MathVerticalPosition.Top ? UnicodeMathCharacters.Above : UnicodeMathCharacters.Below);
            UnicodeMathCharacters.AppendOperandCharacter(builder, character);
            return new Fragment(builder.ToString(), FragmentKind.Other, FragmentFlags.BindsLeft);
        }

        // Where the horizontal bracket characters of UTN #28 section 3.8 sit: over or under the text.
        private static MathVerticalPosition? HorizontalBracketPosition(int codePoint)
        {
            return codePoint switch
            {
                0x23B4 or 0x23DC or 0x23DE or 0x23E0 => MathVerticalPosition.Top,
                0x23B5 or 0x23DD or 0x23DF or 0x23E1 => MathVerticalPosition.Bottom,
                _ => null,
            };
        }

        private static Fragment ComposeLimit(char op, Fragment baseFragment, Fragment limit)
        {
            string text = BaseOperand(baseFragment) + op + Parenthesized(limit, allowConstruct: false);
            return new Fragment(text, FragmentKind.Other, FragmentFlags.EndsOpen | FragmentFlags.BindsLeft);
        }

        private static Fragment ComposeFunction(Fragment name, Fragment argument)
        {
            // A function name with a space keeps it as no-break space, so that "lim sup" stays one name (UTN #28 section 3.5).
            string nameText = name.Text.Replace(' ', '\u00A0');
            string text = nameText + UnicodeMathCharacters.FunctionApply + Grouped(argument);
            FragmentFlags flags = nameText.Length == 0 ? FragmentFlags.EndsOpen : FragmentFlags.EndsOpen | FragmentFlags.BindsLeft;
            return new Fragment(text, FragmentKind.Other, flags);
        }

        private static Fragment ComposeBox(MathBox box, Fragment content)
        {
            // The abstract box flags of UTN #28 section 3.7: the spacing category and fBreakable. The alignment and size options and
            // the break properties of the box have no counterpart in the model.
            int flags = box.EffectiveDifferential ? 24 : box.EffectiveOperatorEmulator ? 8 : 0;
            if (!box.EffectiveNoBreak)
            {
                flags |= 128;
            }

            return WithFlags(UnicodeMathCharacters.Box, flags, content);
        }

        private static Fragment ComposeBorderBox(MathBorderBox box, Fragment content)
        {
            int flags = 0;
            flags |= box.EffectiveHideTop ? 1 : 0;
            flags |= box.EffectiveHideBottom ? 2 : 0;
            flags |= box.EffectiveHideLeft ? 4 : 0;
            flags |= box.EffectiveHideRight ? 8 : 0;
            flags |= box.EffectiveStrikeHorizontal ? 16 : 0;
            flags |= box.EffectiveStrikeVertical ? 32 : 0;
            flags |= box.EffectiveStrikeTopLeftToBottomRight ? 64 : 0;
            flags |= box.EffectiveStrikeBottomLeftToTopRight ? 128 : 0;
            return WithFlags(UnicodeMathCharacters.Rectangle, flags, content);
        }

        private static Fragment ComposePhantom(MathPhantom phantom, Fragment content)
        {
            bool show = phantom.EffectiveShow;
            bool width = phantom.EffectiveZeroWidth;
            bool ascent = phantom.EffectiveZeroAscent;
            bool descent = phantom.EffectiveZeroDescent;
            if (!phantom.EffectiveTransparent)
            {
                char? special = (show, width, ascent, descent) switch
                {
                    (false, false, false, false) => UnicodeMathCharacters.Phantom,
                    (false, false, true, true) => UnicodeMathCharacters.HorizontalPhantom,
                    (false, true, false, false) => UnicodeMathCharacters.VerticalPhantom,
                    (true, false, true, true) => UnicodeMathCharacters.Smash,
                    (true, false, true, false) => UnicodeMathCharacters.AscentSmash,
                    (true, false, false, true) => UnicodeMathCharacters.DescentSmash,
                    (true, true, false, false) => UnicodeMathCharacters.HorizontalSmash,
                    _ => null,
                };
                if (special is { } op)
                {
                    return WithFlags(op, 0, content);
                }
            }

            int flags = (show ? 1 : 0) | (width ? 2 : 0) | (ascent ? 4 : 0) | (descent ? 8 : 0) | (phantom.EffectiveTransparent ? 16 : 0);
            return WithFlags(UnicodeMathCharacters.Phantom, flags, content);
        }

        // An operator with an operand, or with the flag number of UTN #28 sections 3.7 and 3.17 when it has flags: op(n&operand).
        private static Fragment WithFlags(char op, int flags, Fragment content)
        {
            if (flags == 0)
            {
                return new Fragment(op + Parenthesized(content, allowConstruct: true), FragmentKind.Operand, FragmentFlags.EndsOpen);
            }

            string text = op + "(" + flags.ToString(CultureInfo.InvariantCulture) + "&" + content.Text + ")";
            return new Fragment(text, FragmentKind.Operand);
        }
    }
}
