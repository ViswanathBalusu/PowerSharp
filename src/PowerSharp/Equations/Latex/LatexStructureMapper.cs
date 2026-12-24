// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Equations;

/// <summary>A construct that the LaTeX mapper converted with a loss: where it is in the input and what was dropped (FR-MTH-124).</summary>
/// <param name="Position">The zero-based UTF-16 offset of the construct in the input.</param>
/// <param name="Length">The number of UTF-16 code units of the construct.</param>
/// <param name="Message">What was dropped, as one sentence without a final period.</param>
internal sealed record LatexMappingWarning(int Position, int Length, string Message);

/// <summary>
/// Maps the <see cref="LatexSyntax"/> tree of the LaTeX parser to math nodes (spec 19 section 6.3): runs for characters and symbols, scripts,
/// primes, prescripts, fractions and binomials, radicals, large operators with their limits and body, functions and <c>\operatorname</c>
/// (T19.06.02, FR-MTH-110, FR-MTH-118, FR-MTH-119).
/// </summary>
/// <remarks>
/// <para>
/// Characters and symbols become math runs; the text of neighbouring characters is gathered into one run (<c>x+1</c> is one run) until a
/// structure or a run with its own properties intervenes. Structures are made by <see cref="MathBuilder"/>, so the mapping declares exactly
/// what the builders declare: the kind of a fraction only when it is not a bar, the hidden degree of a square root, the operator and the hide
/// flags of an n-ary structure. The limit location of an n-ary structure is declared only when <c>\limits</c> or <c>\nolimits</c> asks for a
/// location other than the one the operator takes by itself (spec 19 section 6.1), so that the output of a writer that omits the modifier in
/// the same case reads back to the same model (FR-MTH-123).
/// </para>
/// <para>
/// A large operator is every symbol of the kind <see cref="LatexSymbolKind.LargeOperator"/>. Its body without braces runs to the next
/// relation or binary operator of the same group, or to the end of the group (FR-MTH-118, <c>NaryBodyRule.UntilRelationOrBinary</c>, the only
/// rule so far); a group in braces right after the operator is the body by itself. An operator that can be unary or binary (<c>+</c>, <c>-</c>,
/// <c>\pm</c>) right at the start of the body is a sign and belongs to the body. A function (<c>\sin</c>, <c>\lim</c>, <c>\operatorname{f}</c>)
/// takes the next term as its argument: a group, a command with its arguments, a character with its scripts, a run of digits, or a
/// parenthesis or bracket with everything up to its partner.
/// </para>
/// <para>
/// The mapper builds bottom-up and the model refuses a structure that would nest deeper than <c>MathMaxNestingDepth</c> (FR-MTH-008); the
/// mapper turns that refusal into <see cref="MathParseException"/> with PSA1906, at the position of the construct that did not fit. Its own
/// recursion is bounded as well: the parser limits the groups, and every other level of recursion is a structure of the model.
/// </para>
/// <para>
/// Delimited groups, accents, braces, boxes and phantoms are mapped by <see cref="LatexDecorationMapper"/>. A command that another mapper of chapter
/// 19 section 6.3 owns (environments, fonts, text, spacing, colour) fails with PSA1902 until that mapper is attached at <see cref="MapCommand"/>.
/// </para>
/// </remarks>
internal sealed class LatexStructureMapper
{
    // The parser bounds the groups, and every other level of the mapper is a level of the model, which the model bounds at the same number;
    // the margin covers the levels of a formula that mixes both.
    private static readonly int s_maxMappingDepth = (2 * MathLimits.MaxNestingDepth) + 8;

    private const string Prime = "\u2032";
    private const string DoublePrime = "\u2033";
    private const string TriplePrime = "\u2034";
    private const char QuadruplePrime = '\u2057';

    private static readonly FrozenSet<string> s_functionNames = BuildFunctionNames();

    // The names whose subscript becomes a limit below the name (spec 19 section 6.3); every other name takes a subscript.
    private static readonly FrozenSet<string> s_limitNames = new[] { "lim", "limsup", "liminf", "max", "min", "sup", "inf" }.ToFrozenSet(StringComparer.Ordinal);

    private readonly string _input;
    private readonly DiagnosticsReporter? _reporter;
    private readonly LatexDecorationMapper _decorations;
    private readonly LatexEnvironmentMapper _environments;
    private readonly List<LatexMappingWarning> _warnings = [];
    private readonly Dictionary<IReadOnlyList<LatexSyntax>, int[]> _partners = new(ReferenceEqualityComparer.Instance);
    private int _depth;

    // Whether \displaystyle holds for what is mapped now.
    private bool _isDisplay;

    /// <summary>Initializes a mapper for one parsed input.</summary>
    /// <param name="input">The text that the tree was parsed from; positions of errors refer to it.</param>
    /// <param name="reporter">The reporter of the operation, which receives the diagnostic of a failure before the exception is thrown, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is <see langword="null"/>.</exception>
    internal LatexStructureMapper(string input, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        _input = input;
        _reporter = reporter;
        _decorations = new LatexDecorationMapper(this);
        _environments = new LatexEnvironmentMapper(this, input);
        Runs = new LatexRunMapper(this);
    }

    /// <summary>Gets the mapper of the font, text, spacing and colour commands (T19.06.05).</summary>
    internal LatexRunMapper Runs { get; }

    /// <summary>Gets the constructs that were converted with a loss, in input order.</summary>
    internal IReadOnlyList<LatexMappingWarning> Warnings => _warnings;

    /// <summary>Maps a parsed formula to a detached zone.</summary>
    /// <param name="formula">The tree that <see cref="LatexParser.Parse"/> returned for <paramref name="input"/>.</param>
    /// <param name="input">The text that the tree was parsed from.</param>
    /// <param name="reporter">The reporter of the operation, or <see langword="null"/>.</param>
    /// <returns>The zone with the nodes of the formula.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> or <paramref name="input"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">The formula holds a construct that is not mapped (PSA1902), a character that math text cannot hold (PSA1901), or nests deeper than <c>MathMaxNestingDepth</c> (PSA1906).</exception>
    internal static MathZone Map(LatexGroup formula, string input, DiagnosticsReporter? reporter = null)
    {
        return new LatexStructureMapper(input, reporter).MapFormula(formula);
    }

    /// <summary>Maps a parsed formula to a detached zone.</summary>
    /// <param name="formula">The tree that <see cref="LatexParser.Parse"/> returned for the input of this mapper.</param>
    /// <returns>The zone with the nodes of the formula.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">See <see cref="Map"/>.</exception>
    internal MathZone MapFormula(LatexGroup formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        List<MathNode> nodes = MapRange(formula.Items, 0, formula.Items.Count);
        var zone = new MathZone();
        foreach (MathNode node in nodes)
        {
            zone.Add(node);
        }

        return zone;
    }

    // ------------------------------------------------------------------ sequences and terms

    // Maps items[start..end) to nodes. Every call that recurses into a group or a body passes here, which bounds the recursion.
    internal List<MathNode> MapRange(IReadOnlyList<LatexSyntax> items, int start, int end)
    {
        if (start >= end)
        {
            return [];
        }

        Enter(items[start]);
        bool isDisplay = _isDisplay;
        var sink = new NodeSink();
        int index = start;
        while (index < end)
        {
            index = MapTerm(items, index, end, sink);
        }

        // A style switch holds to the end of its group.
        _isDisplay = isDisplay;
        Leave();
        return sink.Finish();
    }

    internal List<MathNode> MapGroup(LatexGroup group)
    {
        return MapRange(group.Items, 0, group.Items.Count);
    }

    // Maps a script or a part of a fraction, which TeX sets in a smaller style whatever the style around it is.
    private List<MathNode> MapSmaller(LatexGroup group)
    {
        bool isDisplay = _isDisplay;
        _isDisplay = false;
        List<MathNode> nodes = MapGroup(group);
        _isDisplay = isDisplay;
        return nodes;
    }

    // Maps the term at index (an atom with its scripts) and, for a large operator, a function or prescripts, what it takes with it. Returns
    // the index of the first item that the term did not use; items from end on are not available to the term.
    internal int MapTerm(IReadOnlyList<LatexSyntax> items, int index, int end, NodeSink sink)
    {
        LatexSyntax item = items[index];
        if (item is not LatexScripts scripts)
        {
            if (item is LatexCommand command)
            {
                if (command.Kind == LatexCommandKind.Symbol && IsLargeOperator(command))
                {
                    return MapNary(items, index, end, command, null, sink);
                }

                if (command.Kind == LatexCommandKind.Command && IsFunction(command))
                {
                    return MapFunction(items, index, end, command, null, sink);
                }

                if (command is { Kind: LatexCommandKind.Command, Name: "color" })
                {
                    // A colour switch colours the rest of its group, which only the sequence can see.
                    return Runs.MapColorSwitch(items, index, end, command, sink);
                }
            }

            MapAtom(item, sink);
            return index + 1;
        }

        if (scripts is { Primes: 0, Limits: LatexLimitsModifier.None, Base: LatexGroup { Kind: LatexGroupKind.Braced, Items.Count: 0 } } && index + 1 < end)
        {
            return MapPrescripts(items, index, end, scripts, sink);
        }

        switch (scripts.Base)
        {
            case LatexCommand { Kind: LatexCommandKind.Symbol } command when IsLargeOperator(command):
                return MapNary(items, index, end, command, scripts, sink);
            case LatexCommand { Kind: LatexCommandKind.Command } command when IsFunction(command):
                return MapFunction(items, index, end, command, scripts, sink);
            case LatexCommand { Kind: LatexCommandKind.Command } command when LatexDecorationMapper.IsBraceCommand(command):
                sink.Add(_decorations.MapBrace(command, scripts));
                return index + 1;
            default:
                break;
        }

        var baseSink = new NodeSink();
        if (scripts.Base is not null)
        {
            MapAtom(scripts.Base, baseSink);
        }

        List<MathNode> baseNodes = baseSink.Finish();
        if (scripts.Limits != LatexLimitsModifier.None)
        {
            Warn(scripts, "a limits modifier only applies to a large operator and was dropped");
        }

        List<MathNode>? subscript = scripts.Subscript is null ? null : MapSmaller(scripts.Subscript);
        List<MathNode>? superscript = SuperscriptOf(scripts);
        sink.Add(Scripted(scripts, baseNodes, subscript, superscript));
        return index + 1;
    }

    // Wraps the base into the structure of the scripts that are present (spec 19 section 6.3): sSub, sSup or sSubSup.
    private MathNode Scripted(LatexSyntax at, List<MathNode> baseNodes, List<MathNode>? subscript, List<MathNode>? superscript)
    {
        MathSpec scriptedBase = Spec(baseNodes);
        if (subscript is not null && superscript is not null)
        {
            return Build(at, () => MathBuilder.SubSup(scriptedBase, Spec(subscript), Spec(superscript)));
        }

        if (subscript is not null)
        {
            return Build(at, () => MathBuilder.Sub(scriptedBase, Spec(subscript)));
        }

        return Build(at, () => MathBuilder.Sup(scriptedBase, Spec(superscript ?? [])));
    }

    // The nodes of the superscript, with the primes in front of them (x'^2 is x with the superscript "prime 2"); null when there is neither.
    internal List<MathNode>? SuperscriptOf(LatexScripts scripts)
    {
        if (scripts.Primes == 0 && scripts.Superscript is null)
        {
            return null;
        }

        var sink = new NodeSink();
        if (scripts.Primes > 0)
        {
            sink.AddText(PrimeText(scripts.Primes));
        }

        if (scripts.Superscript is not null)
        {
            sink.AddRange(MapSmaller(scripts.Superscript));
        }

        return sink.Finish();
    }

    // n primes as the Unicode prime characters: U+2032, U+2033 and U+2034 for one to three (spec 19 section 6.3), U+2057 for four; more
    // primes are written as groups of four followed by the rest.
    private static string PrimeText(int count)
    {
        var text = new StringBuilder();
        while (count >= 4)
        {
            text.Append(QuadruplePrime);
            count -= 4;
        }

        text.Append(count switch
        {
            3 => TriplePrime,
            2 => DoublePrime,
            1 => Prime,
            _ => string.Empty,
        });
        return text.ToString();
    }

    // {}_a^b x and ^b_a x with an empty group as base: the scripts stand before the next term, which is their base.
    private int MapPrescripts(IReadOnlyList<LatexSyntax> items, int index, int end, LatexScripts scripts, NodeSink sink)
    {
        Enter(scripts);
        var baseSink = new NodeSink();
        int next = MapTerm(items, index + 1, end, baseSink);
        Leave();
        List<MathNode> baseNodes = baseSink.Finish();
        List<MathNode> subscript = scripts.Subscript is null ? [] : MapSmaller(scripts.Subscript);
        List<MathNode> superscript = scripts.Superscript is null ? [] : MapSmaller(scripts.Superscript);
        sink.Add(Build(scripts, () => MathBuilder.PreSubSup(Spec(baseNodes), Spec(subscript), Spec(superscript))));
        return next;
    }

    // ------------------------------------------------------------------ atoms

    private void MapAtom(LatexSyntax atom, NodeSink sink)
    {
        switch (atom)
        {
            case LatexCharacter character:
                AddCharacter(character, character.CodePoint == '~' ? 0xA0 : character.CodePoint, sink);
                break;
            case LatexGroup { Kind: LatexGroupKind.Braced or LatexGroupKind.Implicit } group:
                sink.AddRange(MapGroup(group));
                break;
            case LatexCommand { Kind: LatexCommandKind.Symbol } symbol:
                AddCharacter(symbol, symbol.CodePoint, sink);
                break;
            case LatexCommand { Kind: LatexCommandKind.Unknown } unknown:
                // An unknown command that the caller allowed stays as written, as normal text (FR-MTH-112).
                string written = "\\" + unknown.Name;
                CheckRunText(unknown, written);
                sink.Add(MathBuilder.Normal(written));
                break;
            case LatexDelimited delimited:
                sink.Add(_decorations.MapDelimited(delimited));
                break;
            case LatexCommand command:
                MapCommand(command, sink);
                break;
            default:
                if (!_environments.TryMapAtom(atom, sink))
                {
                    Unsupported(atom);
                }

                break;
        }
    }

    private void AddCharacter(LatexSyntax at, int codePoint, NodeSink sink)
    {
        string text = char.ConvertFromUtf32(codePoint);
        CheckRunText(at, text);
        sink.AddText(text);
    }

    // Math run text excludes what XML 1.0 and the run rules of chapter 11 refuse: the line and paragraph separators and two non-characters.
    internal void CheckRunText(LatexSyntax at, string text)
    {
        foreach (char c in text)
        {
            if (c is '\u2028' or '\u2029' or '\uFFFE' or '\uFFFF' or '\u000B')
            {
                Fail(LatexErrorCodes.Syntax, at, null, "the character cannot be part of math text (U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + ")");
            }
        }
    }

    // The commands of this mapper. Other commands of the command table belong to the mappers of the other tasks of story S19.06.
    private void MapCommand(LatexCommand command, NodeSink sink)
    {
        switch (command.Name)
        {
            case "frac" or "dfrac" or "tfrac":
                sink.Add(Fraction(command, 0, 1, MathFractionKind.Bar));
                break;
            case "cfrac":
                if (command.Arguments[0] is LatexRaw alignment && alignment.Value.Length > 0)
                {
                    Warn(command, "the alignment of a continued fraction has no counterpart and was dropped");
                }

                sink.Add(Fraction(command, 1, 2, MathFractionKind.Bar));
                break;
            case "sfrac":
                sink.Add(Fraction(command, 0, 1, MathFractionKind.Skewed));
                break;
            case "binom" or "dbinom" or "tbinom":
                MathFraction noBar = Fraction(command, 0, 1, MathFractionKind.NoBar);
                sink.Add(Build(command, () => MathBuilder.Delimited("(", ")", noBar)));
                break;
            case "genfrac":
                sink.Add(Genfrac(command));
                break;
            case "sqrt":
                sink.Add(SquareRoot(command));
                break;
            case "displaystyle":
                _isDisplay = true;
                break;
            case "textstyle" or "scriptstyle" or "scriptscriptstyle":
                _isDisplay = false;
                Warn(command, "the style switch \\" + command.Name + " has no counterpart and was dropped");
                break;
            case "not":
                AddNegated(command, sink);
                break;
            case "prescript":
                // \prescript{superscript}{subscript}{base}.
                List<MathNode> superscript = MapSmaller(ArgumentGroup(command, 0));
                List<MathNode> subscript = MapSmaller(ArgumentGroup(command, 1));
                List<MathNode> baseNodes = MapGroup(ArgumentGroup(command, 2));
                sink.Add(Build(command, () => MathBuilder.PreSubSup(Spec(baseNodes), Spec(subscript), Spec(superscript))));
                break;
            default:
                if (!_decorations.TryMapCommand(command, sink) && !Runs.TryMapCommand(command, sink) && !_environments.TryMapCommand(command))
                {
                    Unsupported(command);
                }

                break;
        }
    }

    // \not before a relation: the character that Unicode has for the negated relation, otherwise the relation with a combining stroke (section 6.3).
    private void AddNegated(LatexCommand command, NodeSink sink)
    {
        int relation = NegatedCodePoint(command);
        int negated = GetNegated(relation);
        AddCharacter(command, negated == 0 ? relation : negated, sink);
        if (negated == 0)
        {
            AddCharacter(command, 0x338, sink);
        }
    }

    private static int NegatedCodePoint(LatexCommand command)
    {
        return command.Arguments[0] is LatexCommand symbol ? symbol.CodePoint : ((LatexCharacter)command.Arguments[0]!).CodePoint;
    }

    // The characters whose canonical decomposition is the relation with U+0338, but for U+2ADC, which no normalized text has; 0 for others.
    private static int GetNegated(int relation)
    {
        return relation switch
        {
            0x2190 => 0x219A,
            0x2192 => 0x219B,
            0x2194 => 0x21AE,
            0x21D0 => 0x21CD,
            0x21D4 => 0x21CE,
            0x21D2 => 0x21CF,
            0x2203 => 0x2204,
            0x2208 => 0x2209,
            0x220B => 0x220C,
            0x2223 => 0x2224,
            0x2225 => 0x2226,
            0x223C => 0x2241,
            0x2243 => 0x2244,
            0x2245 => 0x2247,
            0x2248 => 0x2249,
            0x3D => 0x2260,
            0x2261 => 0x2262,
            0x224D => 0x226D,
            0x3C => 0x226E,
            0x3E => 0x226F,
            0x2264 => 0x2270,
            0x2265 => 0x2271,
            0x2272 => 0x2274,
            0x2273 => 0x2275,
            0x2276 => 0x2278,
            0x2277 => 0x2279,
            0x227A => 0x2280,
            0x227B => 0x2281,
            0x2282 => 0x2284,
            0x2283 => 0x2285,
            0x2286 => 0x2288,
            0x2287 => 0x2289,
            0x22A2 => 0x22AC,
            0x22A8 => 0x22AD,
            0x22A9 => 0x22AE,
            0x22AB => 0x22AF,
            0x227C => 0x22E0,
            0x227D => 0x22E1,
            0x2291 => 0x22E2,
            0x2292 => 0x22E3,
            0x22B2 => 0x22EA,
            0x22B3 => 0x22EB,
            0x22B4 => 0x22EC,
            0x22B5 => 0x22ED,
            _ => 0,
        };
    }

    private MathFraction Fraction(LatexCommand command, int numeratorIndex, int denominatorIndex, MathFractionKind kind)
    {
        List<MathNode> numerator = MapSmaller(ArgumentGroup(command, numeratorIndex));
        List<MathNode> denominator = MapSmaller(ArgumentGroup(command, denominatorIndex));
        return Build(command, () => MathBuilder.Fraction(Spec(numerator), Spec(denominator), kind));
    }

    // \genfrac{left}{right}{thickness}{style}{numerator}{denominator}: a zero thickness is a fraction without a bar, delimiters surround it.
    private MathNode Genfrac(LatexCommand command)
    {
        string open = DelimiterText(ArgumentGroup(command, 0));
        string close = DelimiterText(ArgumentGroup(command, 1));
        var thickness = (LatexRaw)command.Arguments[2]!;
        var style = (LatexRaw)command.Arguments[3]!;
        if (style.Value.Trim().Length > 0)
        {
            Warn(command, "the style argument of \\genfrac has no counterpart and was dropped");
        }

        MathFraction fraction = Fraction(command, 4, 5, IsZeroLength(thickness.Value) ? MathFractionKind.NoBar : MathFractionKind.Bar);
        if (open.Length == 0 && close.Length == 0)
        {
            return fraction;
        }

        return Build(command, () => MathBuilder.Delimited(open, close, fraction));
    }

    // True when a TeX dimension such as "0pt" or "0.0em" is zero: the number at its start has digits, and all of them are zeros.
    private static bool IsZeroLength(string dimension)
    {
        bool digit = false;
        foreach (char c in dimension.AsSpan().Trim())
        {
            if (c == '.')
            {
                continue;
            }

            if (c is < '0' or > '9')
            {
                break;
            }

            if (c != '0')
            {
                return false;
            }

            digit = true;
        }

        return digit;
    }

    // The delimiter of \genfrac: empty for none, otherwise one character or one symbol command.
    private string DelimiterText(LatexGroup group)
    {
        if (group.Items.Count == 0)
        {
            return string.Empty;
        }

        if (group.Items.Count == 1)
        {
            switch (group.Items[0])
            {
                case LatexCharacter character:
                    return char.ConvertFromUtf32(character.CodePoint);
                case LatexCommand { Kind: LatexCommandKind.Symbol } symbol:
                    return char.ConvertFromUtf32(symbol.CodePoint);
                default:
                    break;
            }
        }

        Fail(LatexErrorCodes.Syntax, group, "a delimiter character or nothing", null);
        throw new UnreachableException();
    }

    // \sqrt{a} hides the degree; \sqrt[n]{a} shows it. An empty optional argument, \sqrt[]{a}, is no degree.
    private MathRadical SquareRoot(LatexCommand command)
    {
        List<MathNode> radicand = MapGroup(ArgumentGroup(command, 1));
        if (command.Arguments[0] is LatexGroup { Items.Count: > 0 } degreeGroup)
        {
            List<MathNode> degree = MapSmaller(degreeGroup);
            return Build(command, () => MathBuilder.Root(Spec(degree), Spec(radicand)));
        }

        return Build(command, () => MathBuilder.Sqrt(Spec(radicand)));
    }

    internal static LatexGroup ArgumentGroup(LatexCommand command, int index)
    {
        return (LatexGroup)command.Arguments[index]!;
    }

    // ------------------------------------------------------------------ large operators

    private static bool IsLargeOperator(LatexCommand symbol)
    {
        return LatexSymbols.TryGetSymbol(symbol.Name, out LatexSymbol entry) && entry.Kind == LatexSymbolKind.LargeOperator;
    }

    // The operator at items[index], possibly with scripts and a limits modifier, and its body (FR-MTH-118, FR-MTH-119).
    private int MapNary(IReadOnlyList<LatexSyntax> items, int index, int end, LatexCommand symbol, LatexScripts? scripts, NodeSink sink)
    {
        string character = char.ConvertFromUtf32(symbol.CodePoint);
        List<MathNode>? lower = scripts?.Subscript is null ? null : MapSmaller(scripts.Subscript);
        List<MathNode>? upper = scripts is null ? null : SuperscriptOf(scripts);
        MathLimitLocation? limits = LimitLocationOf(scripts?.Limits ?? LatexLimitsModifier.None, character, _isDisplay);

        int bodyStart = index + 1;
        int next = NaryBodyEnd(items, bodyStart, end);
        List<MathNode> body = bodyStart < end && items[bodyStart] is LatexGroup { Kind: LatexGroupKind.Braced } braced
            ? MapGroup(braced)
            : MapRange(items, bodyStart, next);

        MathSpec? lowerSpec = lower is null ? default(MathSpec?) : Spec(lower);
        MathSpec? upperSpec = upper is null ? default(MathSpec?) : Spec(upper);
        sink.Add(Build(items[index], () => MathBuilder.Nary(character, lowerSpec, upperSpec, Spec(body), limits)));
        return next;
    }

    // \limits and \nolimits set the location, and without them \displaystyle puts the limits under and over; it is declared only when it differs from the location the operator takes by itself.
    private static MathLimitLocation? LimitLocationOf(LatexLimitsModifier modifier, string operatorCharacter, bool isDisplay)
    {
        MathLimitLocation? requested = modifier switch
        {
            LatexLimitsModifier.Limits => MathLimitLocation.UnderOver,
            LatexLimitsModifier.NoLimits => MathLimitLocation.SubSuperscript,
            LatexLimitsModifier.None or LatexLimitsModifier.DisplayLimits when isDisplay => MathLimitLocation.UnderOver,
            _ => null,
        };
        return requested == MathNary.DefaultLimitLocation(operatorCharacter) ? null : requested;
    }

    // The end of the body of an operator whose body starts at bodyStart: the group in braces right there, otherwise everything up to the next
    // relation or binary operator, or to the end of the available items (FR-MTH-118).
    private static int NaryBodyEnd(IReadOnlyList<LatexSyntax> items, int bodyStart, int end)
    {
        if (bodyStart < end && items[bodyStart] is LatexGroup { Kind: LatexGroupKind.Braced })
        {
            return bodyStart + 1;
        }

        int next = bodyStart;
        while (next < end && !EndsNaryBody(items[next], next == bodyStart))
        {
            next++;
        }

        return next;
    }

    // A relation or a binary operator of the group ends the body; so does the end of the group. A sign right at the start belongs to the body.
    private static bool EndsNaryBody(LatexSyntax item, bool atStart)
    {
        if (!TryGetMathClass(item, out UnicodeMathClass mathClass))
        {
            return false;
        }

        return mathClass switch
        {
            UnicodeMathClass.Binary or UnicodeMathClass.Relation => true,
            UnicodeMathClass.Vary => !atStart,
            _ => false,
        };
    }

    // The Unicode math class of a character or symbol, also when it carries scripts; false for any other item.
    private static bool TryGetMathClass(LatexSyntax item, out UnicodeMathClass mathClass)
    {
        LatexSyntax? atom = item is LatexScripts scripts ? scripts.Base : item;
        int codePoint = atom switch
        {
            LatexCharacter character => character.CodePoint,
            LatexCommand { Kind: LatexCommandKind.Symbol } symbol => symbol.CodePoint,
            LatexCommand { Kind: LatexCommandKind.Command, Name: "not" } negated => NegatedCodePoint(negated),
            _ => -1,
        };
        if (codePoint < 0)
        {
            mathClass = UnicodeMathClass.Normal;
            return false;
        }

        // The hyphen-minus of the keyboard is the minus sign in math.
        mathClass = MathClass.Get(codePoint == '-' ? 0x2212 : codePoint);
        return true;
    }

    // ------------------------------------------------------------------ functions

    private static FrozenSet<string> BuildFunctionNames()
    {
        var names = new List<string> { "limsup", "liminf" };
        foreach (MathFunctionName name in Enum.GetValues<MathFunctionName>())
        {
            names.Add(name.ToText());
        }

        return names.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>Whether a command of this name is read as a function (FR-MTH-094 and the limit names of section 6.3).</summary>
    internal static bool IsFunctionName(string name)
    {
        return s_functionNames.Contains(name) && LatexCommands.TryGet(name, out _);
    }

    /// <summary>Whether a subscript of the function is read as a limit below it.</summary>
    internal static bool TakesLimits(string name)
    {
        return s_limitNames.Contains(name);
    }

    private static bool IsFunction(LatexCommand command)
    {
        return command.Name == "operatorname" || s_functionNames.Contains(command.Name);
    }

    // \sin x, \lim_{x} f, \operatorname{rank} A, \operatorname*{argmax}_x f.
    private int MapFunction(IReadOnlyList<LatexSyntax> items, int index, int end, LatexCommand command, LatexScripts? scripts, NodeSink sink)
    {
        List<MathNode> name;
        bool limitsBelow;
        if (command.Name == "operatorname")
        {
            name = MapGroup(ArgumentGroup(command, 0));
            limitsBelow = command.IsStarred;
        }
        else
        {
            name = [new MathRun(command.Name)];
            limitsBelow = s_limitNames.Contains(command.Name);
        }

        if (scripts is not null)
        {
            switch (scripts.Limits)
            {
                case LatexLimitsModifier.Limits:
                    limitsBelow = true;
                    break;
                case LatexLimitsModifier.NoLimits:
                    limitsBelow = false;
                    break;
                default:
                    break;
            }

            name = NameWithScripts(scripts, name, limitsBelow);
        }

        int argumentStart = index + 1;
        int argumentEnd = FunctionArgumentEnd(items, argumentStart, end);
        List<MathNode> argument = MapRange(items, argumentStart, argumentEnd);
        sink.Add(Build(items[index], () => MathBuilder.Function(Spec(name), Spec(argument))));
        return argumentEnd;
    }

    // The name with its scripts: a limit below (and above) for the limit-taking names, otherwise a subscript and a superscript.
    private List<MathNode> NameWithScripts(LatexScripts scripts, List<MathNode> name, bool limitsBelow)
    {
        List<MathNode>? subscript = scripts.Subscript is null ? null : MapSmaller(scripts.Subscript);
        List<MathNode>? superscript = SuperscriptOf(scripts);
        if (subscript is null && superscript is null)
        {
            return name;
        }

        if (!limitsBelow)
        {
            return [Scripted(scripts, name, subscript, superscript)];
        }

        MathSpec nameSpec = Spec(name);
        if (subscript is null)
        {
            return [Build(scripts, () => MathBuilder.Above(nameSpec, Spec(superscript!)))];
        }

        MathLowerLimit lower = Build(scripts, () => MathBuilder.Below(nameSpec, Spec(subscript)));
        if (superscript is null)
        {
            return [lower];
        }

        return [Build(scripts, () => MathBuilder.Above(lower, Spec(superscript)))];
    }

    // The end of the argument of a function whose argument may start at start; start itself when there is none. The argument is the next
    // term: a group, a command, a character with scripts; a number is its digits; a parenthesis or bracket reaches to its partner; a sign
    // belongs to it. A function, a large operator or prescripts as that term take their own operand with them, so \sin\cos x is one argument.
    private int FunctionArgumentEnd(IReadOnlyList<LatexSyntax> items, int start, int end)
    {
        int i = start;
        while (i < end)
        {
            LatexSyntax item = items[i];
            if (i + 1 < end && IsSign(item))
            {
                i++;
                continue;
            }

            if (EndsNaryBody(item, atStart: false))
            {
                return i;
            }

            LatexSyntax? atom = item is LatexScripts scripts ? scripts.Base : item;
            switch (atom)
            {
                case LatexCommand { Kind: LatexCommandKind.Command } command when IsFunction(command):
                    i++;
                    continue;
                case LatexCommand { Kind: LatexCommandKind.Symbol } symbol when IsLargeOperator(symbol):
                    return NaryBodyEnd(items, i + 1, end);
                case LatexGroup { Kind: LatexGroupKind.Braced, Items.Count: 0 } when item is LatexScripts { Primes: 0, Limits: LatexLimitsModifier.None } && i + 1 < end:
                    i++;
                    continue;
                case LatexCharacter { CodePoint: '(' or '[' }:
                    int partner = PartnerOf(items, i);
                    return partner >= 0 && partner < end ? partner + 1 : i + 1;
                default:
                    break;
            }

            if (IsDigit(item))
            {
                while (items[i] is LatexCharacter && i + 1 < end && IsDigit(items[i + 1]))
                {
                    i++;
                }
            }

            return i + 1;
        }

        return i;
    }

    private static bool IsSign(LatexSyntax item)
    {
        return TryGetMathClass(item, out UnicodeMathClass mathClass) && mathClass == UnicodeMathClass.Vary;
    }

    private static bool IsDigit(LatexSyntax item)
    {
        LatexSyntax? atom = item is LatexScripts scripts ? scripts.Base : item;
        return atom is LatexCharacter { CodePoint: (>= '0' and <= '9') or '.' };
    }

    // The index of the item that closes the parenthesis or bracket at items[index], or -1; a closing item may carry scripts, as in (x)^2.
    // The partners of a list are found once, in one pass.
    private int PartnerOf(IReadOnlyList<LatexSyntax> items, int index)
    {
        if (!_partners.TryGetValue(items, out int[]? partners))
        {
            partners = new int[items.Count];
            Array.Fill(partners, -1);
            var parentheses = new Stack<int>();
            var brackets = new Stack<int>();
            for (int i = 0; i < items.Count; i++)
            {
                LatexSyntax atom = items[i] is LatexScripts { Base: { } scriptBase } ? scriptBase : items[i];
                switch (atom)
                {
                    case LatexCharacter { CodePoint: '(' }:
                        parentheses.Push(i);
                        break;
                    case LatexCharacter { CodePoint: '[' }:
                        brackets.Push(i);
                        break;
                    case LatexCharacter { CodePoint: ')' } when parentheses.Count > 0:
                        partners[parentheses.Pop()] = i;
                        break;
                    case LatexCharacter { CodePoint: ']' } when brackets.Count > 0:
                        partners[brackets.Pop()] = i;
                        break;
                    default:
                        break;
                }
            }

            _partners.Add(items, partners);
        }

        return partners[index];
    }

    // ------------------------------------------------------------------ helpers

    internal static MathSpec Spec(List<MathNode> nodes)
    {
        switch (nodes.Count)
        {
            case 0:
                return default;
            case 1:
                return MathSpec.FromNode(nodes[0]);
            default:
                var zone = new MathZone();
                foreach (MathNode node in nodes)
                {
                    zone.AddForRead(node);
                }

                return MathSpec.FromZone(zone);
        }
    }

    // Runs a builder and turns its refusal of a too deep nesting into the PSA1906 error of the LaTeX reader.
    internal T Build<T>(LatexSyntax at, Func<T> factory)
        where T : MathNode
    {
        try
        {
            return factory();
        }
        catch (InvalidOperationException)
        {
            Fail(
                LatexErrorCodes.Limit,
                at,
                null,
                "the equation nests deeper than " + MessageText.Invariant(MathLimits.MaxNestingDepth) + " levels (MathMaxNestingDepth)");
            throw new UnreachableException();
        }
    }

    internal void Enter(LatexSyntax at)
    {
        if (++_depth > s_maxMappingDepth)
        {
            Fail(
                LatexErrorCodes.Limit,
                at,
                null,
                "the equation nests deeper than " + MessageText.Invariant(MathLimits.MaxNestingDepth) + " levels (MathMaxNestingDepth)");
        }
    }

    internal void Leave()
    {
        _depth--;
    }

    internal void Warn(LatexSyntax at, string message)
    {
        _warnings.Add(new LatexMappingWarning(at.Start, at.Length, message));
    }

    private void Unsupported(LatexSyntax at)
    {
        Fail(LatexErrorCodes.Unsupported, at, null, "the construct is not supported by the structure mapper");
    }

    [DoesNotReturn]
    internal void Fail(DiagnosticCode code, LatexSyntax at, string? expected, string? reason)
    {
        int length = Math.Clamp(at.Length, 0, Math.Max(_input.Length - at.Start, 0));
        string found = length == 0 ? "end of input" : MessageText.Sanitize(_input.AsSpan(at.Start, length));
        MathParseException.Throw(_reporter, code, _input, at.Start, at.Length, found, expected, reason);
    }

    // The nodes of a sequence under construction. Plain text gathers in one run; a structure or a run with properties ends it.
    internal sealed class NodeSink
    {
        private readonly List<MathNode> _nodes = [];
        private readonly StringBuilder _text = new();

        internal void AddText(string text)
        {
            _text.Append(text);
        }

        internal void Add(MathNode node)
        {
            Flush();
            _nodes.Add(node);
        }

        internal void AddRange(List<MathNode> nodes)
        {
            foreach (MathNode node in nodes)
            {
                if (node is MathRun run && IsPlain(run))
                {
                    _text.Append(run.Text);
                }
                else
                {
                    Add(node);
                }
            }
        }

        internal List<MathNode> Finish()
        {
            Flush();
            return _nodes;
        }

        private static bool IsPlain(MathRun run)
        {
            MathRunProperties properties = run.DeclaredProperties;
            return properties.Literal is null
                && properties.NormalText is null
                && properties.Script is null
                && properties.Style is null
                && properties.Break is null
                && properties.AlignmentPoint is null
                && !LatexRunMapper.HasFill(run);
        }

        private void Flush()
        {
            if (_text.Length > 0)
            {
                _nodes.Add(new MathRun(_text.ToString()));
                _text.Clear();
            }
        }
    }
}
