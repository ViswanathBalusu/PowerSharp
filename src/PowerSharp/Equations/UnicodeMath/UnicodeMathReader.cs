// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Equations;

/// <summary>
/// Builds the equation model from UnicodeMath, the linear format of Unicode Technical Note #28 (T19.10.04, FR-MTH-161): the build-up
/// rules for fractions, scripts, limits, n-ary operators, functions, radicals, delimiters, matrices, equation arrays, accents, bars,
/// boxes and phantoms. It reads every form that <see cref="UnicodeMathWriter"/> writes. Control words such as <c>\alpha</c> are not
/// expanded: a backslash makes the next character literal. The work is linear in the input and the recursion is limited.
/// </summary>
internal sealed class UnicodeMathReader
{
    private const int End = -1;
    private static readonly int s_maxRecursion = 4 * MathLimits.MaxNestingDepth;

    private readonly string _text;
    private readonly DiagnosticsReporter? _reporter;

    // The positions of the vertical bars that pair with another one inside the same brackets; the others are ordinary characters.
    private readonly HashSet<int> _pairedBars;
    private int _position;
    private int _depth;
    private int _nodes;

    private UnicodeMathReader(string text, DiagnosticsReporter? reporter)
    {
        _text = text;
        _reporter = reporter;
        _pairedBars = PairBars(text);
    }

    private enum PieceKind
    {
        // Letters and digits.
        Atom,

        // A built structure.
        Node,

        // A delimiter, which an operand position may strip when it is a pair of parentheses.
        Bracketed,

        // The invisible brackets: the content without a structure.
        Group,
    }

    public static MathContent Read(string text, bool display, int maxLength = MathLimits.MaxLatexLength, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > maxLength)
        {
            MathParseException.Throw(
                reporter,
                LatexErrorCodes.Limit,
                text,
                maxLength,
                0,
                "more than " + maxLength.ToString(CultureInfo.InvariantCulture) + " characters",
                null,
                "the formula is longer than the limit",
                format: "UnicodeMath");
        }

        int invalid = InvalidCharacterAt(text);
        if (invalid >= 0)
        {
            MathParseException.Throw(
                reporter, LatexErrorCodes.Syntax, text, invalid, 0, "a character that XML 1.0 does not allow", null, format: "UnicodeMath");
        }

        // Line ends and tabs separate operands as a space does; each is one character, so positions stay.
        foreach (char c in "\t\n\r\u000B\u0085\u2028\u2029")
        {
            text = text.Replace(c, ' ');
        }

        var reader = new UnicodeMathReader(text, reporter);
        try
        {
            List<MathNode> nodes = reader.Sequence(Stop.None);
            if (reader._position < text.Length)
            {
                reader.Syntax("a closing bracket or separator without its opening", null);
            }

            MathZone zone;
            MathContent content;
            if (display)
            {
                var paragraph = new MathParagraph();
                zone = paragraph.Zones[0];
                content = paragraph;
            }
            else
            {
                zone = new MathZone();
                content = zone;
            }

            foreach (MathNode node in nodes)
            {
                zone.Add(node);
            }

            return content;
        }
        catch (InvalidOperationException error) when (error.Message.Contains("MathMaxNestingDepth", StringComparison.Ordinal))
        {
            reader.Limit("the equation nests deeper than the limit (MathMaxNestingDepth)");
            throw;
        }
    }

    // ------------------------------------------------------------------ characters

    // Runs hold XML text only.
    private static int InvalidCharacterAt(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1]))
            {
                i++;
            }
            else if (!XmlConvert.IsXmlChar(text[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static HashSet<int> PairBars(string text)
    {
        var paired = new HashSet<int>();
        var levels = new Stack<(int Bar, int Norm)>();
        (int Bar, int Norm) open = (End, End);
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\')
            {
                i++;
            }
            else if (c == '"')
            {
                quoted = !quoted;
            }
            else if (quoted || char.IsSurrogate(c))
            {
                continue;
            }
            else if (c is '|' or '\u2016')
            {
                int first = c == '|' ? open.Bar : open.Norm;
                if (first == End)
                {
                    first = i;
                }
                else
                {
                    paired.Add(first);
                    paired.Add(i);
                    first = End;
                }

                open = c == '|' ? (first, open.Norm) : (open.Bar, first);
            }
            else if (IsOpening(c))
            {
                levels.Push(open);
                open = (End, End);
            }
            else if (IsClosing(c) && levels.Count > 0)
            {
                open = levels.Pop();
            }
        }

        return paired;
    }

    private static bool IsOpening(int c)
    {
        return c is '(' or '[' or '{' or 0x3016 || (c >= 0x80 && MathClass.Get(c) == UnicodeMathClass.Opening);
    }

    private static bool IsClosing(int c)
    {
        return c is ')' or ']' or '}' or 0x3017 || (c >= 0x80 && MathClass.Get(c) == UnicodeMathClass.Closing);
    }

    private static bool IsLarge(int c)
    {
        return c >= 0x80 && MathClass.Get(c) == UnicodeMathClass.Large;
    }

    private static bool IsDelimiterCharacter(int c)
    {
        return c is '|' or 0x2016 || IsOpening(c) || IsClosing(c);
    }

    private static bool IsPrime(int c)
    {
        return c is 0x2032 or 0x2033 or 0x2034 or 0x2057;
    }

    private static bool IsAtomStart(Rune rune)
    {
        return Rune.IsLetterOrDigit(rune) || rune.Value == 0x221E || UnicodeMathCharacters.IsMark(rune);
    }

    private int Peek(int offset = 0)
    {
        int at = _position + offset;
        if (at >= _text.Length)
        {
            return End;
        }

        return Rune.DecodeFromUtf16(_text.AsSpan(at), out Rune rune, out _) == System.Buffers.OperationStatus.Done ? rune.Value : _text[at];
    }

    private string Take()
    {
        int length = _position + 1 < _text.Length && char.IsSurrogatePair(_text[_position], _text[_position + 1]) ? 2 : 1;
        string taken = _text.Substring(_position, length);
        _position += length;
        return taken;
    }

    private bool Eat(int c)
    {
        if (Peek() != c)
        {
            return false;
        }

        Take();
        return true;
    }

    private void Syntax(string found, string? expected)
    {
        MathParseException.Throw(_reporter, LatexErrorCodes.Syntax, _text, Math.Min(_position, _text.Length), 0, found, expected, format: "UnicodeMath");
    }

    private void Limit(string reason)
    {
        MathParseException.Throw(
            _reporter, LatexErrorCodes.Limit, _text, Math.Min(_position, _text.Length), 0, "an equation over a limit", null, reason, format: "UnicodeMath");
    }

    private T Count<T>(T node)
    {
        if (++_nodes > MathLimits.MaxNodesPerItem)
        {
            Limit("the equation has more than the limit of nodes (MathMaxNodesPerItem)");
        }

        return node;
    }

    private void Enter()
    {
        if (++_depth > s_maxRecursion)
        {
            Limit("the formula nests deeper than the limit (MathMaxNestingDepth)");
        }
    }

    // ------------------------------------------------------------------ sequences

    private bool Stops(Stop stop)
    {
        int c = Peek();
        if (c == End)
        {
            return true;
        }

        if (IsClosing(c) || c == 0x2524)
        {
            return true;
        }

        if (c is '|' or 0x2016)
        {
            return (stop & (c == '|' ? Stop.Bar : Stop.Norm)) != 0 && _pairedBars.Contains(_position);
        }

        if (c is 0x2502 or 0x2551 or 0x2223)
        {
            return (stop & Stop.Separators) != 0;
        }

        return c is '&' or '@' && (stop & Stop.Cells) != 0;
    }

    private List<MathNode> Sequence(Stop stop)
    {
        var output = new Output(this);
        while (!Stops(stop))
        {
            if (Eat(' '))
            {
                continue;
            }

            if (!StartsPrimary(stop))
            {
                // An operator or another ordinary character.
                if (Peek() == '\\' && _position + 1 < _text.Length)
                {
                    Take();
                }

                output.Text(Take());
                continue;
            }

            List<Piece> chain = Chain(stop);
            while (Peek() is '/' or 0x00A6 or 0x2044 or 0x2215)
            {
                int op = Peek();
                Take();
                MathFraction fraction = Count(new MathFraction());
                if (op == 0x00A6)
                {
                    fraction.Kind = MathFractionKind.NoBar;
                }
                else if (op == 0x2044)
                {
                    fraction.Kind = MathFractionKind.Skewed;
                }
                else if (op == 0x2215)
                {
                    fraction.Kind = MathFractionKind.Linear;
                }

                List<Piece> below = StartsPrimary(stop) ? Chain(stop) : [];

                // The large linear fraction keeps the parentheses of its operands when it is built up (UTN #28 section 2.1).
                Fill(fraction.Numerator, Operand(chain, strip: op != 0x2215));
                Fill(fraction.Denominator, Operand(below, strip: op != 0x2215));
                chain = [new Piece(PieceKind.Node, [fraction])];
            }

            foreach (Piece piece in chain)
            {
                output.Add(piece);
            }
        }

        return output.Finish();
    }

    private bool StartsPrimary(Stop stop)
    {
        int c = Peek();
        if (c == End || Stops(stop))
        {
            return false;
        }

        if (c is '|' or 0x2016)
        {
            return _pairedBars.Contains(_position);
        }

        if (c is '"' or '(' or '[' or '{' or '_' or '^' or 0x251C or 0x3016 or 0x2061 or 0x252C or 0x2534
            or 0x221A or 0x221B or 0x221C or 0x00AF or 0x2581 or 0x25A1 or 0x25AD or 0x25A0 or 0x2588
            or 0x27E1 or 0x2B04 or 0x21F3 or 0x2B0D or 0x2B06 or 0x2B07 or 0x2B0C || IsHorizontalBracket(c) || IsOpening(c) || IsLarge(c))
        {
            return true;
        }

        return Rune.TryCreate(c, out Rune rune) && IsAtomStart(rune);
    }

    private static bool IsHorizontalBracket(int c)
    {
        return c is 0x23B4 or 0x23B5 or 0x23DC or 0x23DD or 0x23DE or 0x23DF or 0x23E0 or 0x23E1;
    }

    // Adjacent operands without an operator or a space between them.
    private List<Piece> Chain(Stop stop)
    {
        var chain = new List<Piece>();
        do
        {
            chain.Add(Scripted(chain));
        }
        while (StartsPrimary(stop));

        return chain;
    }

    // One primary with the scripts, limits, primes, accents and function application that follow it.
    private Piece Scripted(List<Piece> chain)
    {
        Piece piece = Peek() is '_' or '^' or 0x252C or 0x2534 or 0x2061 ? new Piece(PieceKind.Group, []) : Primary();
        int levels = 0;
        while (true)
        {
            int c = Peek();
            if (c is '_' or '^')
            {
                piece = Scripts(SplitBase(chain, piece));
            }
            else if (IsPrime(c))
            {
                Piece @base = SplitBase(chain, piece);
                var primes = new StringBuilder();
                while (IsPrime(Peek()))
                {
                    primes.Append(Take());
                }

                MathSuperscript sup = Count(new MathSuperscript());
                Fill(sup.Base, Operand(@base, strip: false));
                Fill(sup.Superscript, [NewRun(primes.ToString())]);
                piece = new Piece(PieceKind.Node, [sup]);
            }
            else if (c is 0x252C or 0x2534)
            {
                piece = LimitOrGroup(SplitBase(chain, piece), c == 0x2534);
            }
            else if (c == 0x2061)
            {
                Take();
                MathFunction function = Count(new MathFunction());
                if (piece is { Kind: PieceKind.Atom })
                {
                    piece = piece with { Text = piece.Text.Replace('\u00A0', ' ') };
                }

                Fill(function.Name, Operand(piece, strip: false));
                Eat(' ');
                Enter();
                Fill(function.Base, StartsPrimary(Stop.None) ? Body(Scripted([])) : []);
                _depth--;
                piece = new Piece(PieceKind.Node, [function]);
            }
            else if (IsAccent(c, out string mark))
            {
                Take();
                MathAccent accent = Count(new MathAccent { Character = mark });
                Fill(accent.Base, Operand(piece, strip: true));
                piece = new Piece(PieceKind.Node, [accent]);
            }
            else
            {
                return piece;
            }

            if (++levels > MathLimits.MaxNestingDepth)
            {
                Limit("the equation nests deeper than the limit (MathMaxNestingDepth)");
            }
        }
    }

    private static bool IsAccent(int c, out string mark)
    {
        if (c >= 0x80 && Rune.TryCreate(c, out Rune rune) && UnicodeMathCharacters.IsMark(rune) && AccentForms.TryGet(c, out AccentForm form))
        {
            mark = char.ConvertFromUtf32(form.Combining);
            return true;
        }

        mark = string.Empty;
        return false;
    }

    // A script binds to the last word of ASCII letters and digits, or to the last character of other letters; what stands before it in the
    // same atom stays in the chain.
    private static Piece SplitBase(List<Piece> chain, Piece piece)
    {
        if (piece.Kind != PieceKind.Atom || UnicodeMathCharacters.IsFunctionName(piece.Text))
        {
            return piece;
        }

        string text = piece.Text;
        int start = text.Length;
        while (start > 0 && (char.IsAsciiLetterOrDigit(text[start - 1])
            || (text[start - 1] is '.' or ',' or '\u00A0' && start > 1 && char.IsAsciiLetterOrDigit(text[start - 2]))))
        {
            start--;
        }

        if (start == text.Length)
        {
            // The last character with its marks.
            start = text.Length - 1;
            while (start > 0 && (char.IsLowSurrogate(text[start]) || UnicodeMathCharacters.IsMark(new Rune(char.IsSurrogate(text[start]) ? ' ' : text[start]))))
            {
                start--;
            }
        }

        if (start <= 0)
        {
            return piece;
        }

        chain.Add(piece with { Text = text[..start] });
        return piece with { Text = text[start..] };
    }

    private Piece Scripts(Piece @base)
    {
        List<MathNode>? subscript = null;
        List<MathNode>? superscript = null;
        while (true)
        {
            if (subscript is null && Eat('_'))
            {
                subscript = Argument();
            }
            else if (superscript is null && Eat('^'))
            {
                superscript = Argument();
            }
            else
            {
                break;
            }
        }

        MathNode node;
        if (subscript is not null && superscript is not null)
        {
            MathSubSuperscript both = Count(new MathSubSuperscript());
            Fill(both.Base, Operand(@base, strip: false));
            Fill(both.Subscript, subscript);
            Fill(both.Superscript, superscript);
            node = both;
        }
        else if (subscript is not null)
        {
            MathSubscript sub = Count(new MathSubscript());
            Fill(sub.Base, Operand(@base, strip: false));
            Fill(sub.Subscript, subscript);
            node = sub;
        }
        else
        {
            MathSuperscript sup = Count(new MathSuperscript());
            Fill(sup.Base, Operand(@base, strip: false));
            Fill(sup.Superscript, superscript!);
            node = sup;
        }

        return new Piece(PieceKind.Node, [node]);
    }

    // The argument of a script, a limit or a prefix operator: a parenthesized expression without its parentheses, or one primary.
    private List<MathNode> Argument()
    {
        Enter();
        List<MathNode> result;
        int c = Peek();
        if (c is '-' or '\u2212' || (c == '+' && Peek(1) != End))
        {
            MathRun sign = NewRun(Take());
            result = [sign];
            if (StartsPrimary(Stop.None))
            {
                result.AddRange(Operand(Primary(), strip: true));
            }
        }
        else if (StartsPrimary(Stop.None) && c is not ('_' or '^'))
        {
            Piece piece = Primary();
            while (IsAccent(Peek(), out string mark))
            {
                Take();
                MathAccent accent = Count(new MathAccent { Character = mark });
                Fill(accent.Base, Operand(piece, strip: true));
                piece = new Piece(PieceKind.Node, [accent]);
            }

            result = Operand(piece, strip: true);
        }
        else
        {
            result = [];
        }

        _depth--;
        return result;
    }

    // The argument of a radical, bar, box or phantom: a parenthesized expression, or one primary with its scripts.
    private List<MathNode> Prefixed()
    {
        Enter();
        List<MathNode> result = [];
        if (Peek() == '(')
        {
            result = Operand(Primary(), strip: true);
        }
        else if (StartsPrimary(Stop.None))
        {
            var before = new List<Piece>();
            Piece piece = Scripted(before);
            before.Add(piece);
            result = Operand(before, strip: true);
        }

        _depth--;
        return result;
    }

    // The body of an n-ary operator or the argument of a function: the invisible brackets disappear, other brackets stay.
    private List<MathNode> Body(Piece piece)
    {
        return Operand(piece, strip: false);
    }

    private Piece LimitOrGroup(Piece @base, bool above)
    {
        Take();
        int c = Peek();

        // A single character that is no operand is the character of a group character (UTN #28 section 3.8).
        bool character = c == '\\'
            || (c != End && c is not ('(' or ' ') && !IsOpening(c) && Rune.TryCreate(c, out Rune rune) && !IsAtomStart(rune) && !IsLarge(c)
                && c is not ('"' or '-' or 0x2212 or '>' or '<' or '=') && !IsHorizontalBracket(c) && c is not (0x221A or 0x25A0 or 0x2588));
        if (character)
        {
            if (c == '\\')
            {
                Take();
            }

            MathGroupCharacter group = Count(new MathGroupCharacter());
            string mark = Peek() == End ? string.Empty : Take();
            if (mark != "\u23DF")
            {
                group.Character = mark;
            }

            if (above)
            {
                group.Position = MathVerticalPosition.Top;
            }

            Fill(group.Base, Operand(@base, strip: false));
            return new Piece(PieceKind.Node, [group]);
        }

        List<MathNode> limit = Argument();
        if (above)
        {
            MathUpperLimit upper = Count(new MathUpperLimit());
            Fill(upper.Base, Operand(@base, strip: false));
            Fill(upper.Limit, limit);
            return new Piece(PieceKind.Node, [upper]);
        }

        MathLowerLimit lower = Count(new MathLowerLimit());
        Fill(lower.Base, Operand(@base, strip: false));
        Fill(lower.Limit, limit);
        return new Piece(PieceKind.Node, [lower]);
    }

    // ------------------------------------------------------------------ primaries

    private Piece Primary()
    {
        Enter();
        int c = Peek();
        Piece result;
        if (c == '"')
        {
            result = new Piece(PieceKind.Node, [Quoted()]);
        }
        else if (IsOpening(c) || c is '|' or 0x2016 or 0x251C)
        {
            result = c == 0x3016 ? InvisibleGroup() : Bracket();
        }
        else if (c is 0x221A or 0x221B or 0x221C)
        {
            result = Radical(c);
        }
        else if (IsLarge(c))
        {
            result = Nary();
        }
        else if (c is 0x00AF or 0x2581)
        {
            Take();
            MathBar bar = Count(new MathBar());
            if (c == 0x00AF)
            {
                bar.Position = MathVerticalPosition.Top;
            }

            Fill(bar.Base, Prefixed());
            result = new Piece(PieceKind.Node, [bar]);
        }
        else if (c is 0x25A1 or 0x25AD or 0x27E1 or 0x2B04 or 0x21F3 or 0x2B0D or 0x2B06 or 0x2B07 or 0x2B0C)
        {
            result = Enclosure(c);
        }
        else if (c is 0x25A0 or 0x2588)
        {
            result = Array(c == 0x25A0);
        }
        else if (IsHorizontalBracket(c))
        {
            MathGroupCharacter group = Count(new MathGroupCharacter());
            string mark = Take();
            if (mark != "\u23DF")
            {
                group.Character = mark;
            }

            if (c is 0x23B4 or 0x23DC or 0x23DE or 0x23E0)
            {
                group.Position = MathVerticalPosition.Top;
            }

            Fill(group.Base, Peek() == '(' ? Operand(Primary(), strip: true) : Argument());
            result = new Piece(PieceKind.Node, [group]);
        }
        else
        {
            result = Atom();
        }

        _depth--;
        return result;
    }

    private Piece Atom()
    {
        int start = _position;
        while (_position < _text.Length)
        {
            if (Rune.DecodeFromUtf16(_text.AsSpan(_position), out Rune rune, out int length) != System.Buffers.OperationStatus.Done)
            {
                break;
            }

            if (IsAccent(rune.Value, out _) && _position > start)
            {
                break;
            }

            bool inside = _position > start && _position + length < _text.Length
                && ((rune.Value is '.' or ',' && char.IsDigit(_text[_position - 1]) && char.IsDigit(_text[_position + 1]))
                    || (rune.Value == 0x00A0 && char.IsLetter(_text[_position - 1]) && char.IsLetter(_text[_position + 1])));
            if (!inside && !IsAtomStart(rune))
            {
                break;
            }

            _position += length;
        }

        if (_position == start)
        {
            return new Piece(PieceKind.Atom, [], Take());
        }

        // An accent belongs to the last character only.
        if (IsAccent(Peek(), out _))
        {
            int last = _position - 1;
            while (last > start && (char.IsLowSurrogate(_text[last]) || UnicodeMathCharacters.IsMark(new Rune(char.IsSurrogate(_text[last]) ? ' ' : _text[last]))))
            {
                last--;
            }

            if (last > start)
            {
                _position = last;
            }
        }

        return new Piece(PieceKind.Atom, [], _text[start.._position]);
    }

    private MathRun Quoted()
    {
        Take();
        var text = new StringBuilder();
        while (Peek() != '"')
        {
            if (Peek() == End)
            {
                Syntax("the end of the input", "the closing quotation mark");
            }

            if (Peek() == '\\' && _position + 1 < _text.Length)
            {
                Take();
            }

            text.Append(Take());
        }

        Take();
        MathRun run = NewRun(text.ToString());
        run.Properties.NormalText = true;
        return run;
    }

    private Piece InvisibleGroup()
    {
        Take();
        List<MathNode> nodes = Sequence(Stop.None);
        if (!Eat(0x3017))
        {
            Syntax("an unclosed group", "\u3017");
        }

        return new Piece(PieceKind.Group, nodes);
    }

    // Segments of a bracketed expression and the separator before each one but the first.
    private List<(string Separator, List<MathNode> Nodes)> Segments(Stop stop)
    {
        var segments = new List<(string, List<MathNode>)> { (string.Empty, Sequence(stop)) };
        while (true)
        {
            int c = Peek();
            string separator;
            if (c == 0x2502)
            {
                Take();
                separator = "|";
            }
            else if (c == 0x2223 && (stop & Stop.Separators) != 0)
            {
                separator = Take();
            }
            else if (c == 0x2551)
            {
                Take();
                separator = Peek() == End ? string.Empty : Take();
            }
            else if (c is '&' or '@' && (stop & Stop.Cells) != 0)
            {
                separator = Take();
            }
            else
            {
                return segments;
            }

            segments.Add((separator, Sequence(stop)));
        }
    }

    private Piece Bracket()
    {
        string begin;
        Stop stop = Stop.Separators | Stop.Cells;
        if (Eat(0x251C))
        {
            begin = IsDelimiterCharacter(Peek()) ? Take() : string.Empty;
        }
        else
        {
            begin = Take();
            stop |= begin == "|" ? Stop.Bar : begin == "\u2016" ? Stop.Norm : Stop.None;
        }

        if (begin == "(" && Peek() is '_' or '^')
        {
            return Prescripts();
        }

        List<(string Separator, List<MathNode> Nodes)> segments = Segments(stop);
        string end;
        if (Eat(0x2524))
        {
            // The end may be followed by its character; a closer of an outer expression stays.
            end = Peek() is '|' or 0x2016 || IsOpening(Peek()) || (_depth <= 1 && IsClosing(Peek())) ? Take() : string.Empty;
        }
        else if (IsClosing(Peek()) && Peek() != 0x3017)
        {
            end = Take();
        }
        else if (Peek() is '|' or 0x2016)
        {
            end = Take();
        }
        else
        {
            Syntax("an unclosed bracket", "a closing bracket");
            end = string.Empty;
        }

        // '&' and '@' mean nothing in a delimiter; they stay in the text of their part.
        var parts = new List<(string Separator, List<MathNode> Nodes)> { segments[0] };
        for (int i = 1; i < segments.Count; i++)
        {
            if (segments[i].Separator is "&" or "@")
            {
                parts[^1].Nodes.Add(NewRun(segments[i].Separator));
                parts[^1].Nodes.AddRange(segments[i].Nodes);
            }
            else
            {
                parts.Add(segments[i]);
            }
        }

        // The parentheses that only say where an absolute value ends are discarded (UTN #28 section 3.1).
        if (begin == "|" && end == "|" && parts is [{ Nodes: [MathDelimiter { BeginCharacter: "(", EndCharacter: ")" } inner] }] && inner.Arguments.Count == 1
            && UnicodeMathWriter.Write(inner.Arguments[0]).Contains('|', StringComparison.Ordinal))
        {
            var content = new List<MathNode>(inner.Arguments[0].Nodes);
            inner.Arguments[0].Clear();
            parts[0] = (string.Empty, content);
        }

        MathDelimiter delimiter = Count(new MathDelimiter { BeginCharacter = begin, EndCharacter = end });
        for (int i = 0; i < parts.Count; i++)
        {
            MathArgument argument = i == 0 ? delimiter.Arguments[0] : delimiter.AddArgument();
            Fill(argument, parts[i].Nodes);
        }

        if (parts.Count > 1 && parts[1].Separator != "|")
        {
            delimiter.SeparatorCharacter = parts[1].Separator;
        }

        return new Piece(PieceKind.Bracketed, [delimiter]);
    }

    private Piece Prescripts()
    {
        List<MathNode> subscript = Eat('_') ? Argument() : [];
        List<MathNode> superscript = Eat('^') ? Argument() : [];
        if (!Eat(')'))
        {
            Syntax("an unfinished pre-script", ")");
        }

        MathPreSubSuperscript node = Count(new MathPreSubSuperscript());
        Fill(node.Subscript, subscript);
        Fill(node.Superscript, superscript);
        Fill(node.Base, StartsPrimary(Stop.None) ? Operand(Primary(), strip: false) : []);
        return new Piece(PieceKind.Node, [node]);
    }

    private Piece Nary()
    {
        string op = Take();
        MathNary nary = Count(new MathNary { Operator = op });
        if (Peek() is '1' or '2' && Peek(1) is '_' or '^' or 0x2592)
        {
            MathLimitLocation location = Take() == "1" ? MathLimitLocation.UnderOver : MathLimitLocation.SubSuperscript;
            if (location != MathNary.DefaultLimitLocation(op))
            {
                nary.LimitLocation = location;
            }
        }

        List<MathNode>? lower = null;
        List<MathNode>? upper = null;
        while (true)
        {
            if (lower is null && Eat('_'))
            {
                lower = Argument();
            }
            else if (upper is null && Eat('^'))
            {
                upper = Argument();
            }
            else
            {
                break;
            }
        }

        if (lower is null)
        {
            nary.HideSubscript = true;
        }
        else
        {
            Fill(nary.Subscript, lower);
        }

        if (upper is null)
        {
            nary.HideSuperscript = true;
        }
        else
        {
            Fill(nary.Superscript, upper);
        }

        if (!Eat(0x2592))
        {
            Eat(' ');
        }

        if (StartsPrimary(Stop.None) && Peek() is not ('_' or '^'))
        {
            var before = new List<Piece>();
            Piece body = Scripted(before);
            before.Add(body);
            Fill(nary.Base, Operand(before, strip: false));
        }

        return new Piece(PieceKind.Node, [nary]);
    }

    private Piece Radical(int c)
    {
        Take();
        MathRadical radical = Count(new MathRadical());
        if (c != 0x221A)
        {
            Fill(radical.Degree, [NewRun(c == 0x221B ? "3" : "4")]);
            Fill(radical.Base, Prefixed());
        }
        else if (Peek() == '(')
        {
            Take();
            List<(string Separator, List<MathNode> Nodes)> segments = Segments(Stop.Cells);
            if (!Eat(')'))
            {
                Syntax("an unclosed radicand", ")");
            }

            if (segments is [var degree, { Separator: "&" } radicand])
            {
                Fill(radical.Degree, degree.Nodes);
                Fill(radical.Base, radicand.Nodes);
            }
            else
            {
                radical.HideDegree = true;
                Fill(radical.Base, Join(segments));
            }
        }
        else
        {
            radical.HideDegree = true;
            Fill(radical.Base, Prefixed());
        }

        return new Piece(PieceKind.Node, [radical]);
    }

    private List<MathNode> Join(List<(string Separator, List<MathNode> Nodes)> segments)
    {
        var nodes = new List<MathNode>();
        foreach ((string separator, List<MathNode> part) in segments)
        {
            if (separator.Length > 0)
            {
                nodes.Add(NewRun(separator));
            }

            nodes.AddRange(part);
        }

        return nodes;
    }

    // op(operand) or op(n&operand) with the flag number of UTN #28 sections 3.7 and 3.17.
    private Piece Enclosure(int c)
    {
        Take();
        int flags = 0;
        List<MathNode> content;
        if (Peek() == '(' && TryFlags(out flags))
        {
            List<(string Separator, List<MathNode> Nodes)> segments = Segments(Stop.Cells);
            if (!Eat(')'))
            {
                Syntax("an unclosed enclosure", ")");
            }

            content = Join(segments);
        }
        else
        {
            content = Prefixed();
        }

        MathNode node;
        if (c == 0x25A1)
        {
            MathBox box = Count(new MathBox());
            if ((flags & 24) == 24)
            {
                box.Differential = true;
            }
            else if ((flags & 8) != 0)
            {
                box.OperatorEmulator = true;
            }

            bool noBreak = (flags & 128) == 0;
            if (noBreak != box.EffectiveNoBreak)
            {
                box.NoBreak = noBreak;
            }

            Fill(box.Base, content);
            node = box;
        }
        else if (c == 0x25AD)
        {
            MathBorderBox border = Count(new MathBorderBox());
            if ((flags & 1) != 0)
            {
                border.HideTop = true;
            }

            if ((flags & 2) != 0)
            {
                border.HideBottom = true;
            }

            if ((flags & 4) != 0)
            {
                border.HideLeft = true;
            }

            if ((flags & 8) != 0)
            {
                border.HideRight = true;
            }

            if ((flags & 16) != 0)
            {
                border.StrikeHorizontal = true;
            }

            if ((flags & 32) != 0)
            {
                border.StrikeVertical = true;
            }

            if ((flags & 64) != 0)
            {
                border.StrikeTopLeftToBottomRight = true;
            }

            if ((flags & 128) != 0)
            {
                border.StrikeBottomLeftToTopRight = true;
            }

            Fill(border.Base, content);
            node = border;
        }
        else
        {
            (bool show, bool width, bool ascent, bool descent) = c switch
            {
                0x2B04 => (false, false, true, true),
                0x21F3 => (false, true, false, false),
                0x2B0D => (true, false, true, true),
                0x2B06 => (true, false, true, false),
                0x2B07 => (true, false, false, true),
                0x2B0C => (true, true, false, false),
                _ => ((flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0),
            };
            MathPhantom phantom = Count(new MathPhantom());
            if (show != phantom.EffectiveShow)
            {
                phantom.Show = show;
            }

            if (width)
            {
                phantom.ZeroWidth = true;
            }

            if (ascent)
            {
                phantom.ZeroAscent = true;
            }

            if (descent)
            {
                phantom.ZeroDescent = true;
            }

            if ((flags & 16) != 0)
            {
                phantom.Transparent = true;
            }

            Fill(phantom.Base, content);
            node = phantom;
        }

        return new Piece(PieceKind.Node, [node]);
    }

    // Consumes "(n&" when the parenthesis starts with a number and an ampersand.
    private bool TryFlags(out int flags)
    {
        int at = _position + 1;
        flags = 0;
        while (at < _text.Length && at - _position <= 4 && char.IsAsciiDigit(_text[at]))
        {
            flags = (flags * 10) + (_text[at] - '0');
            at++;
        }

        if (at == _position + 1 || at >= _text.Length || _text[at] != '&')
        {
            flags = 0;
            return false;
        }

        _position = at + 1;
        return true;
    }

    private Piece Array(bool isMatrix)
    {
        Take();
        if (!Eat('('))
        {
            Syntax("an array operator without its rows", "(");
        }

        var rows = new List<List<(int Ampersands, List<MathNode> Nodes)>> { new() };
        int ampersands = 0;
        while (true)
        {
            rows[^1].Add((ampersands, Sequence(Stop.Cells)));
            if (Eat('&'))
            {
                ampersands++;
            }
            else if (Eat('@'))
            {
                rows.Add([]);
                ampersands = 0;
            }
            else
            {
                break;
            }
        }

        if (!Eat(')'))
        {
            Syntax("an unclosed array", ")");
        }

        if (isMatrix)
        {
            int columns = 1;
            foreach (List<(int, List<MathNode>)> row in rows)
            {
                columns = Math.Max(columns, row.Count);
            }

            if ((long)rows.Count * columns > MathLimits.MaxMatrixCells)
            {
                Limit("the matrix has more cells than the limit (MathMaxMatrixCells)");
            }

            MathMatrix matrix = Count(new MathMatrix(rows.Count, columns));
            for (int r = 0; r < rows.Count; r++)
            {
                for (int column = 0; column < rows[r].Count; column++)
                {
                    Fill(matrix[r, column], rows[r][column].Nodes);
                }
            }

            return new Piece(PieceKind.Node, [matrix]);
        }

        MathEquationArray array = Count(new MathEquationArray());
        for (int r = 0; r < rows.Count; r++)
        {
            MathArgument line = r == 0 ? array.Rows[0] : array.InsertRow(r);
            foreach ((int count, List<MathNode> nodes) in rows[r])
            {
                // Every odd ampersand of a line is an alignment point and every even one a spacer (UTN #28 section 3.19).
                if (count % 2 == 1)
                {
                    if (nodes is not [MathRun first, ..])
                    {
                        first = NewRun(string.Empty);
                        nodes.Insert(0, first);
                    }

                    first.Properties.AlignmentPoint = true;
                }

                Fill(line, nodes);
            }
        }

        return new Piece(PieceKind.Node, [array]);
    }

    // ------------------------------------------------------------------ pieces

    private MathRun NewRun(string text)
    {
        return Count(new MathRun(text));
    }

    private static void Fill(MathArgument argument, List<MathNode> nodes)
    {
        foreach (MathNode node in nodes)
        {
            argument.Add(node);
        }
    }

    // The nodes of an operand; a pair of parentheses around the whole operand is dropped when the position says so.
    private List<MathNode> Operand(Piece piece, bool strip)
    {
        if (strip && piece.Nodes is [MathDelimiter { BeginCharacter: "(", EndCharacter: ")" } delimiter] && piece.Kind == PieceKind.Bracketed
            && delimiter.Arguments.Count == 1)
        {
            var content = new List<MathNode>(delimiter.Arguments[0].Nodes);
            delimiter.Arguments[0].Clear();
            return content;
        }

        return piece.Kind == PieceKind.Atom ? [NewRun(piece.Text)] : piece.Nodes;
    }

    private List<MathNode> Operand(List<Piece> pieces, bool strip)
    {
        if (pieces is [Piece only])
        {
            return Operand(only, strip);
        }

        var output = new Output(this);
        foreach (Piece piece in pieces)
        {
            output.Add(piece);
        }

        return output.Finish();
    }

    [Flags]
    private enum Stop
    {
        None = 0,
        Bar = 1,
        Norm = 2,
        Separators = 4,
        Cells = 8,
    }

    private readonly record struct Piece(PieceKind Kind, List<MathNode> Nodes, string Text = "");

    // Collects nodes; adjacent text becomes one run.
    private sealed class Output(UnicodeMathReader reader)
    {
        private readonly List<MathNode> _nodes = [];
        private readonly StringBuilder _text = new();

        public void Text(string text)
        {
            _text.Append(text);
        }

        public void Add(Piece piece)
        {
            if (piece.Kind == PieceKind.Atom)
            {
                _text.Append(piece.Text);
            }
            else if (piece.Nodes.Count > 0)
            {
                Flush();
                _nodes.AddRange(piece.Nodes);
            }
        }

        public List<MathNode> Finish()
        {
            Flush();
            return _nodes;
        }

        private void Flush()
        {
            if (_text.Length > 0)
            {
                _nodes.Add(reader.NewRun(_text.ToString()));
                _text.Clear();
            }
        }
    }
}
