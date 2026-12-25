// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The CSS of the HTML importer (T31.24.05; spec 31 FR-IMP-351, FR-IMP-353): <see cref="DeclarationParser"/> reads the input as a declaration list (a
/// <c>style</c> attribute) with the tokenizer of CSS Syntax Level 3, and the tokenizer reads the input on its own. The nesting limit is small (8) so that inputs
/// of the engine's length reach it.
/// </summary>
/// <remarks>
/// A run fails (an <see cref="InvalidOperationException"/>, which the oracle does not accept) when a result breaks a promise of the parser: the tokenizer does not
/// move or makes more tokens than characters, a kept declaration has an unsupported or upper-case name, an empty value, white space at the ends of its value,
/// adjacent white-space tokens, a bad string or URL, <c>!important</c> as its last tokens although it is not important, or functions and blocks that are not balanced or nest deeper than the
/// limit, or <see cref="CssDeclarationList.Effective"/> holds a name twice or a declaration that the list does not hold.
/// </remarks>
internal sealed class CssDeclarationTarget : IFuzzTarget
{
    private static readonly HtmlImportLimits s_limits = new() { MaxNestingDepth = 8 };

    public string Name => "css-declarations";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "color: red; font-size: 12px !important; margin: 0 auto",
        "FONT-Family : \"Times New Roman\", serif;;; color:#FfF /* comment */ !IMPORTANT",
        "color: rgb(0 0 0 / 50%); background-color: hsl(120deg, 50%, 50%); width: calc(1px + (2px * 3))",
        "background: url(a.png); width: url( 'b.png' ); height: url(c d); color: red",
        "font-family: \"unterminated\n; color: blue; text-align: \\63 enter; \\63olor: red",
        "@media screen { p { color: red } } color: red; @import url(x.css); text-align: left",
        "color red; : blue; 5px; {a:b}; margin: ((((((((((1)))))))))); padding: 1px",
        "margin: [1 {2 (3; padding: 1px); color: green",
        "-moz-x: 1; --custom: 2; line-height: 1.5e2; letter-spacing: -.5em; text-indent: 1e999px; direction: rtl\u0000x",
        "color: red;\r\nfont-size:\f12pt;\rwidth: \u00E9\uD83D\uDE00 ! important",
        "");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        ":", ";", ",", "!", "!important", " important", "/*", "*/", "(", ")", "[", "]", "{", "}", "\"", "'", "\\", "\\0", "\\63 ", "\\\n", "\n", "\r\n", "\f", "@",
        "@media", "#", "#fff", "url(", "rgb(", "calc(", "<!--", "-->", "+", "-", "--", ".", "e", "e+", "1e", "%", "px", "em", "color", "font-size", "margin",
        "text-align", "font-family", "!IMPORTANT", " ", "\t",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string text = TextInput.Decode(input);
        var aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name);
        var guard = new LimitGuard(scope) { Aggregator = aggregator };
        var digest = new StringBuilder();
        int tokens = CheckTokens(text, guard, digest);
        digest.Append('\n');

        var parser = new DeclarationParser(s_limits, guard, aggregator);
        CssDeclarationList list = parser.Parse(text);
        Require(list.Declarations.Count <= text.Length / 2 + 1, "More declarations than the text can hold.");
        foreach (CssDeclaration declaration in list.Declarations)
        {
            CheckDeclaration(declaration);
            digest.Append(declaration.Name).Append(declaration.IsImportant ? "!" : ":");
            foreach (CssToken token in declaration.Value)
            {
                digest.Append(token.ToString()).Append(' ');
            }

            digest.Append('\n');
        }

        CheckEffective(list);
        int flags = (aggregator.GetCount(Codes.CssIgnored) > 0 ? 1 : 0)
            | (aggregator.GetCount(Codes.CssValueInvalid) > 0 ? 2 : 0)
            | (aggregator.GetCount(Codes.StructureLimited) > 0 ? 4 : 0)
            | (list.Declarations.Any(static declaration => declaration.IsImportant) ? 8 : 0);
        return new FuzzRunResult(tokens + list.Declarations.Count, string.Concat(TextInput.Ok, "-", flags.ToString("x1", CultureInfo.InvariantCulture)), digest.ToString());
    }

    // The tokenizer reads the whole text: every token consumes characters, and the end of the input ends it.
    private static int CheckTokens(string text, LimitGuard guard, StringBuilder digest)
    {
        var tokenizer = new CssTokenizer(text, s_limits, guard);
        int count = 0;
        while (true)
        {
            int before = tokenizer.Position;
            CssToken token = tokenizer.Next();
            if (token.Kind == CssTokenKind.EndOfFile)
            {
                int end = tokenizer.Position;
                Require(tokenizer.Next().Kind == CssTokenKind.EndOfFile && tokenizer.Position == end, "The tokenizer does not stay at the end of the input.");
                return count;
            }

            Require(tokenizer.Position > before, "The tokenizer did not move.");
            count++;
            Require(count <= text.Length + 1, "More tokens than characters.");
            Require(!double.IsNaN(token.Number) && !double.IsInfinity(token.Number), "A number is not finite.");
            digest.Append(token.ToString()).Append(' ');
        }
    }

    private static void CheckDeclaration(CssDeclaration declaration)
    {
        Require(DeclarationParser.DefaultSupportedProperties.Contains(declaration.Name), "A declaration of an unsupported property was kept.");
        IReadOnlyList<CssToken> value = declaration.Value;
        Require(value.Count > 0 && value.Count <= DeclarationParser.MaxValueTokens, "A value is empty or too long.");
        Require(value[0].Kind != CssTokenKind.Whitespace && value[^1].Kind != CssTokenKind.Whitespace, "A value has white space at its ends.");
        if (value.Count >= 2 && value[^1].Kind == CssTokenKind.Ident && value[^1].Value.Equals("important", StringComparison.OrdinalIgnoreCase))
        {
            int bang = value[^2].Kind == CssTokenKind.Whitespace ? value.Count - 3 : value.Count - 2;

            // The parser takes one "!important" off and sets the flag for it. A second one stays in the value, which the parsers of the values refuse.
            Require(declaration.IsImportant || bang < 0 || !value[bang].IsDelimiter('!'), "A value ends in !important, and the declaration is not important.");
        }

        var closers = new Stack<CssTokenKind>();
        CssTokenKind previous = CssTokenKind.EndOfFile;
        foreach (CssToken token in value)
        {
            Require(token.Kind is not (CssTokenKind.BadString or CssTokenKind.BadUrl or CssTokenKind.EndOfFile), "A value holds a bad token.");
            Require(!(token.Kind == CssTokenKind.Whitespace && previous == CssTokenKind.Whitespace), "A value holds adjacent white space.");
            previous = token.Kind;
            switch (token.Kind)
            {
                case CssTokenKind.Function or CssTokenKind.LeftParenthesis:
                    closers.Push(CssTokenKind.RightParenthesis);
                    break;
                case CssTokenKind.LeftBracket:
                    closers.Push(CssTokenKind.RightBracket);
                    break;
                case CssTokenKind.LeftBrace:
                    closers.Push(CssTokenKind.RightBrace);
                    break;
                case CssTokenKind.RightParenthesis or CssTokenKind.RightBracket or CssTokenKind.RightBrace:
                    Require(closers.Count > 0 && closers.Pop() == token.Kind, "A value is not balanced.");
                    break;
                default:
                    break;
            }

            Require(closers.Count <= s_limits.MaxNestingDepth, "A value nests deeper than MaxNestingDepth.");
        }

        Require(closers.Count == 0, "A value is not closed.");
    }

    private static void CheckEffective(CssDeclarationList list)
    {
        HashSet<string> names = [];
        int last = -1;
        foreach (CssDeclaration winner in list.Effective)
        {
            Require(names.Add(winner.Name), "Effective holds a name twice.");
            int index = -1;
            for (int i = 0; i < list.Declarations.Count; i++)
            {
                if (ReferenceEquals(list.Declarations[i], winner))
                {
                    index = i;
                }
            }

            Require(index > last, "Effective is not in source order or holds a declaration that the list does not hold.");
            last = index;
            foreach (CssDeclaration other in list.Declarations)
            {
                Require(other.Name != winner.Name || winner.IsImportant || !other.IsImportant, "A normal declaration won over an important one.");
            }
        }

        Require(names.SetEquals(list.Declarations.Select(static declaration => declaration.Name)), "Effective misses a name.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    // The codes that the outcome label reports, independent of the descriptors of the importer.
    private static class Codes
    {
        public static readonly DiagnosticCode CssIgnored = DiagnosticCode.Parse("PS3131", CultureInfo.InvariantCulture);
        public static readonly DiagnosticCode CssValueInvalid = DiagnosticCode.Parse("PS3132", CultureInfo.InvariantCulture);
        public static readonly DiagnosticCode StructureLimited = DiagnosticCode.Parse("PS3137", CultureInfo.InvariantCulture);
    }
}
