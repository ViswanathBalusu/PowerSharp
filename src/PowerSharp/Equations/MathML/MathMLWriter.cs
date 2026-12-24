// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace PowerSharp.Equations;

/// <summary>
/// Writes a math zone or a math paragraph as MathML Core (chapter 19 section 6.5.1, FR-MTH-140, FR-MTH-143, T19.09.01): the structure
/// mapping, the MathML namespace and <c>display</c> from the kind of content.
/// </summary>
/// <remarks>
/// <para>
/// The output is deterministic and culture-invariant: attributes are written in a fixed order, nothing is indented and no number is
/// formatted with a culture. The walk is iterative: pending work lies on an explicit stack, so a tree nested as deep as the model allows
/// (and deeper, for a tree that a reader repaired) cannot overflow the call stack. A slot that needs exactly one MathML child (a
/// numerator, a base, a script) receives the node itself when the argument holds exactly one node that writes one element, otherwise an
/// <c>mrow</c>; a position that accepts any number of children (a matrix cell, a radicand, a box) receives the nodes themselves.
/// </para>
/// <para>
/// The text of a run is split into <c>mn</c>, <c>mi</c>, <c>mo</c>, <c>mtext</c> and <c>mspace</c> by <see cref="MathMLTokens"/>
/// (section 6.5.2, T19.09.02). Preserved nodes are not MathML: they are left out and reported as one PS1909 warning. The full profile,
/// <c>menclose</c> and the LaTeX annotation belong to T19.09.03.
/// </para>
/// </remarks>
internal sealed partial class MathMLWriter
{
    /// <summary>The MathML namespace (FR-MTH-143).</summary>
    internal const string Namespace = "http://www.w3.org/1998/Math/MathML";

    private const string ApplyFunction = "\u2061";
    private const string OverBar = "\u203E";
    private const string UnderBar = "_";
    private const string RuleThickness = "0.05em";
    private const string Rule = "currentcolor";
    private const string HalfRule = "0.025em";

    // The bare math element, without annotation.
    private static readonly MathMLWriteOptions s_bare = new(IncludeLatexAnnotation: false);

    private readonly XmlWriter _xml;
    private readonly ICollection<MathMLWarning>? _warnings;
    private readonly Stack<WorkItem> _stack = new();
    private readonly List<WorkItem> _sequence = [];
    private readonly List<MathMLToken> _tokens = [];
    private readonly MathMLWriteOptions _options;
    private int _preservedSkipped;

    private MathMLWriter(XmlWriter xml, ICollection<MathMLWarning>? warnings, MathMLWriteOptions options)
    {
        _options = options;
        _xml = xml;
        _warnings = warnings;
    }

    private enum Step : byte
    {
        Node,
        Argument,
        Start,
        End,
        Operator,
        Empty,
    }

    private enum ArgumentForm : byte
    {
        // Exactly one MathML child: the node itself when the argument has exactly one node that writes one element, otherwise an mrow.
        Single,

        // The nodes of the argument as the children of the element that is open, which may take any number of children.
        Inline,

        // Always an mrow, even for one node.
        Wrapped,
    }

    private enum OperatorKind : byte
    {
        Plain,
        Stretchy,
        Fence,
        Separator,
        LargeOperator,
    }

    /// <summary>Writes the content as a <c>math</c> element and returns it as a string.</summary>
    /// <param name="content">The zone (<c>display="inline"</c>) or paragraph (<c>display="block"</c>).</param>
    /// <param name="warnings">Receives what was left out, or <see langword="null"/> to ignore it.</param>
    /// <returns>The MathML, without an XML declaration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    internal static string Write(MathContent content, ICollection<MathMLWarning>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        using (var xml = XmlWriter.Create(text, CreateSettings()))
        {
            Write(content, xml, warnings);
        }

        return text.ToString();
    }

    /// <summary>Writes the content as a <c>math</c> element into <paramref name="xml"/>, which the caller owns and flushes.</summary>
    /// <param name="content">The zone or paragraph.</param>
    /// <param name="xml">The writer; the element is written in the MathML namespace.</param>
    /// <param name="warnings">Receives what was left out, or <see langword="null"/> to ignore it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> or <paramref name="xml"/> is <see langword="null"/>.</exception>
    internal static void Write(MathContent content, XmlWriter xml, ICollection<MathMLWarning>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(xml);
        new MathMLWriter(xml, warnings, s_bare).WriteContent(content);
    }

    /// <summary>Writes the content as the public conversion does: with the profile, annotation and display of <paramref name="options"/>.</summary>
    internal static string Write(MathContent content, MathMLWriteOptions options, ICollection<MathMLWarning>? warnings)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        using (var xml = XmlWriter.Create(text, CreateSettings()))
        {
            new MathMLWriter(xml, warnings, options).WriteContent(content);
        }

        return text.ToString();
    }

    /// <summary>Removes the characters that XML 1.0 cannot carry: control characters, U+FFFE, U+FFFF and unpaired surrogates.</summary>
    /// <param name="text">The text.</param>
    /// <returns><paramref name="text"/> itself when it is clean, otherwise a copy without the forbidden characters.</returns>
    internal static string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (FirstInvalid(text) < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[i + 1]);
                i++;
            }
            else if (XmlConvert.IsXmlChar(c))
            {
                _ = builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static XmlWriterSettings CreateSettings()
    {
        return new XmlWriterSettings
        {
            OmitXmlDeclaration = true,
            Indent = false,
            NewLineHandling = NewLineHandling.Entitize,
            NewLineChars = "\n",
            NamespaceHandling = NamespaceHandling.OmitDuplicates,
            CheckCharacters = true,
            ConformanceLevel = ConformanceLevel.Document,
            CloseOutput = false,
        };
    }

    private static int FirstInvalid(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (!XmlConvert.IsXmlChar(c))
            {
                return i;
            }
        }

        return -1;
    }

    private static string Bool(bool value)
    {
        return value ? "true" : "false";
    }

    private static string ScriptLevel(int argumentSize)
    {
        // An argument that is set smaller than its context is one script level deeper; a larger one is shallower.
        return argumentSize < 0
            ? "+" + (-argumentSize).ToString(CultureInfo.InvariantCulture)
            : "-" + argumentSize.ToString(CultureInfo.InvariantCulture);
    }

    private static bool HasContent(MathArgument argument)
    {
        foreach (MathNode node in argument.Nodes)
        {
            if (node is not PreservedMathNode)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAlignmentPoint(MathNode node)
    {
        return node is MathRun run && run.DeclaredProperties.EffectiveAlignmentPoint;
    }

    private static int CountSegments(IReadOnlyList<MathNode> nodes)
    {
        int segments = 1;
        foreach (MathNode node in nodes)
        {
            if (IsAlignmentPoint(node))
            {
                segments++;
            }
        }

        return segments;
    }

    private static string BorderBoxStyle(MathBorderBox box)
    {
        var parts = new List<string>(3);
        bool top = !box.EffectiveHideTop;
        bool bottom = !box.EffectiveHideBottom;
        bool left = !box.EffectiveHideLeft;
        bool right = !box.EffectiveHideRight;
        string line = RuleThickness + " solid";
        if (top && bottom && left && right)
        {
            parts.Add("border:" + line);
        }
        else
        {
            if (top)
            {
                parts.Add("border-top:" + line);
            }

            if (bottom)
            {
                parts.Add("border-bottom:" + line);
            }

            if (left)
            {
                parts.Add("border-left:" + line);
            }

            if (right)
            {
                parts.Add("border-right:" + line);
            }
        }

        // Strike lines are background layers: the Core profile has no menclose.
        var layers = new List<string>(4);
        if (box.EffectiveStrikeHorizontal)
        {
            layers.Add("linear-gradient(" + Rule + "," + Rule + ") center/100% " + RuleThickness + " no-repeat");
        }

        if (box.EffectiveStrikeVertical)
        {
            layers.Add("linear-gradient(" + Rule + "," + Rule + ") center/" + RuleThickness + " 100% no-repeat");
        }

        if (box.EffectiveStrikeBottomLeftToTopRight)
        {
            layers.Add(DiagonalRule("to bottom right"));
        }

        if (box.EffectiveStrikeTopLeftToBottomRight)
        {
            layers.Add(DiagonalRule("to top right"));
        }

        if (layers.Count > 0)
        {
            parts.Add("background:" + string.Join(",", layers));
        }

        return string.Join(";", parts);
    }

    private static string DiagonalRule(string direction)
    {
        return "linear-gradient(" + direction + ",transparent calc(50% - " + HalfRule + ")," + Rule + " calc(50% - " + HalfRule + ")," + Rule
            + " calc(50% + " + HalfRule + "),transparent calc(50% + " + HalfRule + "))";
    }

    private static string? RootStyle(MathParagraph paragraph)
    {
        if (paragraph.Zones.Count > 1)
        {
            return null;
        }

        return paragraph.EffectiveJustification switch
        {
            MathJustification.Left => "text-align:left",
            MathJustification.Right => "text-align:right",
            _ => null,
        };
    }

    private static string RowStyle(MathJustification justification)
    {
        return justification switch
        {
            MathJustification.Right => "text-align:right",
            MathJustification.Center => "text-align:center",
            _ => "text-align:left",
        };
    }

    private void WriteContent(MathContent content)
    {
        switch (content)
        {
            case MathParagraph paragraph:
                BeginRoot(_options.Display ? "block" : "inline", RootStyle(paragraph));
                BeginSemantics();
                if (paragraph.Zones.Count == 1)
                {
                    Nodes(paragraph.Zones[0].Nodes, 0, paragraph.Zones[0].Nodes.Count);
                }
                else
                {
                    // One zone is one line of display math: the lines are the rows of a table, aligned as the paragraph says.
                    string rowStyle = RowStyle(paragraph.EffectiveJustification);
                    Start("mtable");
                    foreach (MathZone zone in paragraph.Zones)
                    {
                        Start("mtr");
                        Start("mtd", rowStyle);
                        Nodes(zone.Nodes, 0, zone.Nodes.Count);
                        End();
                        End();
                    }

                    End();
                }

                break;
            case MathZone zone:
                BeginRoot("inline", null);
                BeginSemantics();
                Nodes(zone.Nodes, 0, zone.Nodes.Count);
                break;
            default:
                throw new ArgumentException("Unknown kind of math content: " + content.GetType().Name + ".", nameof(content));
        }

        Run();
        EndSemantics(content);
        _xml.WriteEndElement();
        if (_preservedSkipped > 0)
        {
            _warnings?.Add(new MathMLWarning(
                "PS1909",
                _preservedSkipped.ToString(CultureInfo.InvariantCulture)
                + " preserved math node(s) have no MathML form and were left out of the MathML output."));
        }
    }

    private void BeginRoot(string display, string? style)
    {
        _xml.WriteStartElement("math", Namespace);
        _xml.WriteAttributeString("xmlns", Namespace);
        _xml.WriteAttributeString("display", display);
        if (style is not null)
        {
            _xml.WriteAttributeString("style", style);
        }
    }

    private void Run()
    {
        FlushSequence();
        while (_stack.Count > 0)
        {
            WorkItem item = _stack.Pop();
            switch (item.Step)
            {
                case Step.End:
                    _xml.WriteEndElement();
                    break;
                case Step.Start:
                    BeginElement(item.Text!, item.AttributeName, item.AttributeValue, item.Style);
                    break;
                case Step.Empty:
                    BeginElement(item.Text!, null, null, null);
                    _xml.WriteEndElement();
                    break;
                case Step.Operator:
                    WriteOperator(item);
                    break;
                case Step.Argument:
                    ExpandArgument(item.Argument!, item.Form);
                    break;
                default:
                    ExpandNode(item.Node!);
                    break;
            }
        }
    }

    // ---- The sequence: the work of one expansion in document order, pushed so that it pops in that order ----

    private void FlushSequence()
    {
        for (int i = _sequence.Count - 1; i >= 0; i--)
        {
            _stack.Push(_sequence[i]);
        }

        _sequence.Clear();
    }

    private void Start(string name, string? style = null, string? attributeName = null, string? attributeValue = null)
    {
        _sequence.Add(new WorkItem(Step.Start, text: name, style: style, attributeName: attributeName, attributeValue: attributeValue));
    }

    private void End()
    {
        _sequence.Add(new WorkItem(Step.End));
    }

    private void Empty(string name)
    {
        _sequence.Add(new WorkItem(Step.Empty, text: name));
    }

    private void Arg(MathArgument argument, ArgumentForm form)
    {
        _sequence.Add(new WorkItem(Step.Argument, argument: argument, form: form));
    }

    private void Op(string text, OperatorKind kind, bool stretchy = false, bool symmetric = false)
    {
        _sequence.Add(new WorkItem(Step.Operator, text: text, kind: kind, stretchy: stretchy, symmetric: symmetric));
    }

    private void Nodes(IReadOnlyList<MathNode> nodes, int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            _sequence.Add(new WorkItem(Step.Node, node: nodes[i]));
        }
    }

    // ---- Elements ----

    private void BeginElement(string name, string? attributeName = null, string? attributeValue = null, string? style = null)
    {
        _xml.WriteStartElement(name, Namespace);
        if (attributeName is not null)
        {
            _xml.WriteAttributeString(attributeName, attributeValue);
        }

        if (style is not null)
        {
            _xml.WriteAttributeString("style", style);
        }
    }

    private void WriteOperator(WorkItem item)
    {
        if (item.Kind == OperatorKind.LargeOperator && item.Text!.Length == 0)
        {
            // An operator without a glyph still needs a base for its limits.
            BeginElement("mrow");
            _xml.WriteEndElement();
            return;
        }

        BeginElement("mo");
        switch (item.Kind)
        {
            case OperatorKind.Stretchy:
                _xml.WriteAttributeString("stretchy", "true");
                break;
            case OperatorKind.Fence:
                _xml.WriteAttributeString("fence", "true");
                _xml.WriteAttributeString("stretchy", Bool(item.Stretchy));
                _xml.WriteAttributeString("symmetric", Bool(item.Symmetric));
                break;
            case OperatorKind.Separator:
                _xml.WriteAttributeString("separator", "true");
                _xml.WriteAttributeString("stretchy", Bool(item.Stretchy));
                _xml.WriteAttributeString("symmetric", Bool(item.Symmetric));
                break;
            case OperatorKind.LargeOperator:
                _xml.WriteAttributeString("largeop", "true");
                _xml.WriteAttributeString("movablelimits", "false");
                if (item.Stretchy)
                {
                    _xml.WriteAttributeString("stretchy", "true");
                }

                break;
            default:
                break;
        }

        _xml.WriteString(Clean(item.Text!));
        _xml.WriteEndElement();
    }

    private void WriteRun(MathRun run)
    {
        MathMLTokens.Tokenize(run, _tokens);
        foreach (MathMLToken token in _tokens)
        {
            BeginElement(token.Element, token.AttributeName, token.AttributeValue);
            if (token.Text.Length > 0)
            {
                _xml.WriteString(token.Text);
            }

            _xml.WriteEndElement();
        }
    }

    private bool IsSingleElement(IReadOnlyList<MathNode> nodes)
    {
        MathNode? only = null;
        foreach (MathNode node in nodes)
        {
            if (node is PreservedMathNode)
            {
                continue;
            }

            if (only is not null)
            {
                return false;
            }

            only = node;
        }

        if (only is MathRun run)
        {
            MathMLTokens.Tokenize(run, _tokens);
            return _tokens.Count == 1;
        }

        // Every structure writes exactly one element.
        return only is not null;
    }

    private void ExpandArgument(MathArgument argument, ArgumentForm form)
    {
        IReadOnlyList<MathNode> nodes = argument.Nodes;
        int size = argument.EffectiveArgumentSize;
        bool wrap = size != 0 || form == ArgumentForm.Wrapped || (form == ArgumentForm.Single && !IsSingleElement(nodes));
        if (wrap)
        {
            BeginElement("mrow", size != 0 ? "scriptlevel" : null, size != 0 ? ScriptLevel(size) : null);
        }

        Nodes(nodes, 0, nodes.Count);
        if (wrap)
        {
            End();
        }

        FlushSequence();
    }

    private void ExpandNode(MathNode node)
    {
        switch (node)
        {
            case MathRun run:
                WriteRun(run);
                return;
            case PreservedMathNode:
                _preservedSkipped++;
                return;
            case MathFraction fraction:
                ExpandFraction(fraction);
                break;
            case MathRadical radical:
                ExpandRadical(radical);
                break;
            case MathSubscript subscript:
                BeginElement("msub");
                Arg(subscript.Base, ArgumentForm.Single);
                Arg(subscript.Subscript, ArgumentForm.Single);
                End();
                break;
            case MathSuperscript superscript:
                BeginElement("msup");
                Arg(superscript.Base, ArgumentForm.Single);
                Arg(superscript.Superscript, ArgumentForm.Single);
                End();
                break;
            case MathSubSuperscript both:
                BeginElement("msubsup");
                Arg(both.Base, ArgumentForm.Single);
                Arg(both.Subscript, ArgumentForm.Single);
                Arg(both.Superscript, ArgumentForm.Single);
                End();
                break;
            case MathPreSubSuperscript pre:
                BeginElement("mmultiscripts");
                Arg(pre.Base, ArgumentForm.Single);
                Empty("mprescripts");
                Arg(pre.Subscript, ArgumentForm.Single);
                Arg(pre.Superscript, ArgumentForm.Single);
                End();
                break;
            case MathNary nary:
                ExpandNary(nary);
                break;
            case MathDelimiter delimiter:
                ExpandDelimiter(delimiter);
                break;
            case MathAccent accent:
                ExpandAccent(accent);
                break;
            case MathBar bar:
                if (bar.EffectivePosition == MathVerticalPosition.Top)
                {
                    BeginElement("mover");
                    Arg(bar.Base, ArgumentForm.Single);
                    Op(OverBar, OperatorKind.Plain);
                }
                else
                {
                    BeginElement("munder");
                    Arg(bar.Base, ArgumentForm.Single);
                    Op(UnderBar, OperatorKind.Plain);
                }

                End();
                break;
            case MathGroupCharacter group:
                ExpandGroupCharacter(group);
                break;
            case MathLowerLimit lower:
                BeginElement("munder");
                Arg(lower.Base, ArgumentForm.Single);
                Arg(lower.Limit, ArgumentForm.Single);
                End();
                break;
            case MathUpperLimit upper:
                BeginElement("mover");
                Arg(upper.Base, ArgumentForm.Single);
                Arg(upper.Limit, ArgumentForm.Single);
                End();
                break;
            case MathMatrix matrix:
                ExpandMatrix(matrix);
                break;
            case MathEquationArray array:
                ExpandEquationArray(array);
                break;
            case MathFunction function:
                BeginElement("mrow");
                Arg(function.Name, ArgumentForm.Single);
                Op(ApplyFunction, OperatorKind.Plain);
                Arg(function.Base, ArgumentForm.Single);
                End();
                break;
            case MathBox box:
                BeginElement("mrow");
                Arg(box.Base, ArgumentForm.Inline);
                End();
                break;
            case MathBorderBox borderBox:
                string notation = Full ? Notation(borderBox) : string.Empty;
                if (notation.Length > 0)
                {
                    BeginElement("menclose", "notation", notation);
                }
                else
                {
                    string style = Full ? string.Empty : BorderBoxStyle(borderBox);
                    BeginElement("mrow", null, null, style.Length == 0 ? null : style);
                }

                Arg(borderBox.Base, ArgumentForm.Inline);
                End();
                break;
            case MathPhantom phantom:
                ExpandPhantom(phantom);
                break;
            default:
                throw new InvalidOperationException("Unknown kind of math node: " + node.GetType().Name + ".");
        }

        FlushSequence();
    }

    private void ExpandFraction(MathFraction fraction)
    {
        switch (fraction.EffectiveKind)
        {
            case MathFractionKind.NoBar:
                BeginElement("mfrac", "linethickness", "0");
                Arg(fraction.Numerator, ArgumentForm.Single);
                Arg(fraction.Denominator, ArgumentForm.Single);
                break;
            case MathFractionKind.Skewed or MathFractionKind.Linear when Full:
                BeginElement("mfrac", "bevelled", "true");
                Arg(fraction.Numerator, ArgumentForm.Single);
                Arg(fraction.Denominator, ArgumentForm.Single);
                break;
            case MathFractionKind.Skewed:
            case MathFractionKind.Linear:
                // Core has no bevelled fraction; the full profile adds it.
                BeginElement("mrow");
                Arg(fraction.Numerator, ArgumentForm.Single);
                Op("/", OperatorKind.Plain);
                Arg(fraction.Denominator, ArgumentForm.Single);
                break;
            default:
                BeginElement("mfrac");
                Arg(fraction.Numerator, ArgumentForm.Single);
                Arg(fraction.Denominator, ArgumentForm.Single);
                break;
        }

        End();
    }

    private void ExpandRadical(MathRadical radical)
    {
        if (radical.EffectiveHideDegree || !HasContent(radical.Degree))
        {
            BeginElement("msqrt");
            Arg(radical.Base, ArgumentForm.Inline);
        }
        else
        {
            BeginElement("mroot");
            Arg(radical.Base, ArgumentForm.Single);
            Arg(radical.Degree, ArgumentForm.Single);
        }

        End();
    }

    private void ExpandNary(MathNary nary)
    {
        bool showLower = !nary.EffectiveHideSubscript;
        bool showUpper = !nary.EffectiveHideSuperscript;
        bool underOver = nary.EffectiveLimitLocation == MathLimitLocation.UnderOver;
        string? script = (showLower, showUpper) switch
        {
            (true, true) => underOver ? "munderover" : "msubsup",
            (true, false) => underOver ? "munder" : "msub",
            (false, true) => underOver ? "mover" : "msup",
            _ => null,
        };

        BeginElement("mrow");
        if (script is not null)
        {
            BeginElement(script);
        }

        Op(nary.EffectiveOperator, OperatorKind.LargeOperator, stretchy: nary.EffectiveGrow);
        if (showLower)
        {
            Arg(nary.Subscript, ArgumentForm.Single);
        }

        if (showUpper)
        {
            Arg(nary.Superscript, ArgumentForm.Single);
        }

        if (script is not null)
        {
            End();
        }

        Arg(nary.Base, ArgumentForm.Wrapped);
        End();
    }

    private void ExpandDelimiter(MathDelimiter delimiter)
    {
        bool grow = delimiter.EffectiveGrow;
        bool symmetric = delimiter.EffectiveShape == MathDelimiterShape.Centered;
        string begin = delimiter.EffectiveBeginCharacter;
        string separator = delimiter.EffectiveSeparatorCharacter;
        string end = delimiter.EffectiveEndCharacter;
        IReadOnlyList<MathArgument> arguments = delimiter.Arguments;
        ArgumentForm form = arguments.Count == 1 ? ArgumentForm.Inline : ArgumentForm.Single;

        BeginElement("mrow");
        if (begin.Length > 0)
        {
            Op(begin, OperatorKind.Fence, grow, symmetric);
        }

        for (int i = 0; i < arguments.Count; i++)
        {
            if (i > 0 && separator.Length > 0)
            {
                Op(separator, OperatorKind.Separator, grow, symmetric);
            }

            Arg(arguments[i], form);
        }

        if (end.Length > 0)
        {
            Op(end, OperatorKind.Fence, grow, symmetric);
        }

        End();
    }

    private void ExpandAccent(MathAccent accent)
    {
        string character = accent.EffectiveCharacter;
        if (character.Length == 0)
        {
            BeginElement("mrow");
            Arg(accent.Base, ArgumentForm.Inline);
            End();
            return;
        }

        int codePoint = char.ConvertToUtf32(character, 0);
        bool under = AccentForms.TryGet(codePoint, out AccentForm form) && form.Position == AccentPosition.Under;
        string spacing = char.ConvertFromUtf32(AccentForms.GetSpacingForm(codePoint));
        BeginElement(under ? "munder" : "mover", under ? "accentunder" : "accent", "true");
        Arg(accent.Base, ArgumentForm.Single);
        Op(spacing, OperatorKind.Plain);
        End();
    }

    private void ExpandGroupCharacter(MathGroupCharacter group)
    {
        string character = group.EffectiveCharacter;
        if (character.Length == 0)
        {
            BeginElement("mrow");
            Arg(group.Base, ArgumentForm.Inline);
            End();
            return;
        }

        BeginElement(group.EffectivePosition == MathVerticalPosition.Top ? "mover" : "munder");
        Arg(group.Base, ArgumentForm.Single);
        Op(character, OperatorKind.Stretchy);
        End();
    }

    private void ExpandMatrix(MathMatrix matrix)
    {
        string?[] columnStyles = new string?[matrix.ColumnCount];
        for (int column = 0; column < columnStyles.Length; column++)
        {
            columnStyles[column] = matrix.GetColumnAlignment(column) switch
            {
                MathHorizontalAlignment.Left => "text-align:left",
                MathHorizontalAlignment.Right => "text-align:right",
                _ => null,
            };
        }

        string? columnAlign = Full ? ColumnAlign(matrix) : null;
        BeginElement("mtable", columnAlign is null ? null : "columnalign", columnAlign);
        for (int row = 0; row < matrix.RowCount; row++)
        {
            Start("mtr");
            for (int column = 0; column < matrix.ColumnCount; column++)
            {
                Start("mtd", Full ? null : columnStyles[column]);
                Arg(matrix[row, column], ArgumentForm.Inline);
                End();
            }

            End();
        }

        End();
    }

    private void ExpandEquationArray(MathEquationArray array)
    {
        // A row splits at its alignment points (top-level runs with m:aln) into cells that alternate between right- and left-aligned:
        // the text before a point ends at the point and the text after it starts there.
        int columns = 1;
        foreach (MathArgument row in array.Rows)
        {
            columns = Math.Max(columns, CountSegments(row.Nodes));
        }

        if (Full)
        {
            ExpandAlignedEquationArray(array, columns);
            return;
        }

        BeginElement("mtable");
        foreach (MathArgument row in array.Rows)
        {
            IReadOnlyList<MathNode> nodes = row.Nodes;
            Start("mtr");
            int segments = CountSegments(nodes);
            if (columns == 1)
            {
                Start("mtd");
                Nodes(nodes, 0, nodes.Count);
                End();
            }
            else if (segments == 1)
            {
                Start("mtd", null, "columnspan", columns.ToString(CultureInfo.InvariantCulture));
                Nodes(nodes, 0, nodes.Count);
                End();
            }
            else
            {
                int segment = 0;
                int from = 0;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (IsAlignmentPoint(nodes[i]))
                    {
                        Cell(nodes, from, i, segment++);
                        from = i;
                    }
                }

                Cell(nodes, from, nodes.Count, segment);
            }

            End();
        }

        End();
    }

    private void Cell(IReadOnlyList<MathNode> nodes, int from, int to, int segment)
    {
        Start("mtd", segment % 2 == 0 ? "text-align:right;padding-right:0" : "text-align:left;padding-left:0");
        Nodes(nodes, from, to);
        End();
    }

    private void ExpandPhantom(MathPhantom phantom)
    {
        bool zeroWidth = phantom.EffectiveZeroWidth;
        bool zeroAscent = phantom.EffectiveZeroAscent;
        bool zeroDescent = phantom.EffectiveZeroDescent;
        bool smash = zeroWidth || zeroAscent || zeroDescent;
        bool show = phantom.EffectiveShow;
        int open = 0;
        if (smash)
        {
            open++;
            BeginElement("mpadded");
            if (zeroWidth)
            {
                _xml.WriteAttributeString("width", "0");
            }

            if (zeroAscent)
            {
                _xml.WriteAttributeString("height", "0");
            }

            if (zeroDescent)
            {
                _xml.WriteAttributeString("depth", "0");
            }
        }

        // A hidden phantom is mphantom; a smashed one is wrapped in mpadded; a shown, unsmashed one is a plain group.
        if (!show)
        {
            open++;
            BeginElement("mphantom");
        }
        else if (!smash)
        {
            open++;
            BeginElement("mrow");
        }

        Arg(phantom.Base, ArgumentForm.Inline);
        for (int i = 0; i < open; i++)
        {
            End();
        }
    }

    private readonly struct WorkItem
    {
        internal WorkItem(
            Step step,
            MathNode? node = null,
            MathArgument? argument = null,
            ArgumentForm form = ArgumentForm.Single,
            string? text = null,
            string? style = null,
            string? attributeName = null,
            string? attributeValue = null,
            OperatorKind kind = OperatorKind.Plain,
            bool stretchy = false,
            bool symmetric = false)
        {
            Step = step;
            Node = node;
            Argument = argument;
            Form = form;
            Text = text;
            Style = style;
            AttributeName = attributeName;
            AttributeValue = attributeValue;
            Kind = kind;
            Stretchy = stretchy;
            Symmetric = symmetric;
        }

        internal Step Step { get; }

        internal MathNode? Node { get; }

        internal MathArgument? Argument { get; }

        internal ArgumentForm Form { get; }

        internal string? Text { get; }

        internal string? Style { get; }

        internal string? AttributeName { get; }

        internal string? AttributeValue { get; }

        internal OperatorKind Kind { get; }

        internal bool Stretchy { get; }

        internal bool Symmetric { get; }
    }
}
