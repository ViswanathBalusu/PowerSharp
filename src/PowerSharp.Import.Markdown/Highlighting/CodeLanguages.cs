// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Highlighting;

/// <summary>The languages that are highlighted (spec 40 FR-ENH-063), by the names that people write after a fence.</summary>
internal static class CodeLanguages
{
    private static readonly StringRule s_double = new("\"", "\"");
    private static readonly StringRule s_single = new("'", "'");

    private static readonly WordLexer s_csharp = new(new WordLanguage
    {
        Keywords = Words(
            """
            abstract add alias and as async await base bool break byte case catch char checked class const continue decimal default delegate do double dynamic else enum event
            explicit extern false field file finally fixed float for foreach from get global goto group if implicit in init int interface internal into is join let lock long managed
            nameof namespace new nint not notnull nuint null object on operator or orderby out override params partial private protected public readonly record ref remove required
            return sbyte scoped sealed select set short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unmanaged unsafe ushort using
            value var virtual void volatile when where while with yield
            """),
        Strings =
        [
            new("$@\"", "\"", IsMultiline: true, HasEscapes: false, DoublesClose: true),
            new("@$\"", "\"", IsMultiline: true, HasEscapes: false, DoublesClose: true),
            new("@\"", "\"", IsMultiline: true, HasEscapes: false, DoublesClose: true),
            new("$\"", "\""),
            s_double,
            s_single,
        ],
        LineComment = "//",
        HasBlockComments = true,
        HasRawStrings = true,
        HasDirectives = true,
    });

    private static readonly WordLexer s_json = new(new WordLanguage { Keywords = Words("true false null"), Strings = [s_double] });

    private static readonly WordLexer s_python = new(new WordLanguage
    {
        Keywords = Words(
            """
            False None True and as assert async await break case class continue def del elif else except finally for from global if import in is lambda match nonlocal not or pass
            raise return try type while with yield
            """),
        Strings = PythonStrings(),
        LineComment = "#",
    });

    private static readonly WordLexer s_javascript = new(new WordLanguage
    {
        Keywords = Words(
            """
            async await break case catch class const continue debugger default delete do else enum export extends false finally for from function get if import in instanceof let new
            null of return set static super switch this throw true try typeof undefined var void while with yield
            """),
        Strings = [s_double, s_single, new("`", "`", IsMultiline: true)],
        LineComment = "//",
        HasBlockComments = true,
        HasRegularExpressions = true,
    });

    private static readonly WordLexer s_shell = new(new WordLanguage
    {
        Keywords = Words("break case continue coproc declare do done elif else esac eval exec exit export fi for function if in local readonly return select set shift source then time trap unset until while"),
        Strings = [new("$'", "'", IsMultiline: true), new("\"", "\"", IsMultiline: true), new("'", "'", IsMultiline: true, HasEscapes: false)],
        LineComment = "#",
        CommentNeedsSpace = true,
        WordsHaveHyphens = true,
    });

    private static readonly Dictionary<string, ICodeLexer> s_lexers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["csharp"] = s_csharp,
        ["cs"] = s_csharp,
        ["c#"] = s_csharp,
        ["json"] = s_json,
        ["xml"] = new XmlLexer(),
        ["python"] = s_python,
        ["py"] = s_python,
        ["javascript"] = s_javascript,
        ["js"] = s_javascript,
        ["shell"] = s_shell,
        ["sh"] = s_shell,
        ["bash"] = s_shell,
        ["zsh"] = s_shell,
    };

    /// <summary>Returns the lexer of a language, or <see langword="null"/> when its code stays plain.</summary>
    /// <param name="language">The first word after the fence; case does not matter.</param>
    public static ICodeLexer? Find(string language)
    {
        return s_lexers.GetValueOrDefault(language);
    }

    private static HashSet<string> Words(string words)
    {
        return new HashSet<string>(words.Split([' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
    }

    // A prefix of at most two letters, then three quotes or one.
    private static List<StringRule> PythonStrings()
    {
        var rules = new List<StringRule>();
        string[] prefixes = ["", "r", "b", "f", "u", "t", "rb", "br", "rf", "fr", "rt", "tr"];
        foreach (string mark in new[] { "\"\"\"", "'''", "\"", "'" })
        {
            foreach (string prefix in prefixes)
            {
                rules.Add(new StringRule(prefix + mark, mark, IsMultiline: mark.Length == 3));
                if (prefix.Length > 0)
                {
                    rules.Add(new StringRule(prefix.ToUpperInvariant() + mark, mark, IsMultiline: mark.Length == 3));
                }
            }
        }

        return rules;
    }
}
