// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Html.Tests.Conformance;

/// <summary>One test of the html5lib tokenizer format in one initial state.</summary>
/// <param name="Name">The file, the number of the test in it and the initial state: <c>test1.test#3 Data state</c>.</param>
/// <param name="Description">What the test says about itself.</param>
/// <param name="Input">The input.</param>
/// <param name="State">The initial state.</param>
/// <param name="LastStartTag">The name of the last start tag, or <see langword="null"/>.</param>
/// <param name="Expected">The expected tokens, written by <see cref="Html5LibTokenizerSuite.Format"/>.</param>
/// <param name="ExpectedErrors">The codes of the expected parse errors, sorted.</param>
internal sealed record Html5LibTokenizerTest(string Name, string Description, string Input, HtmlTokenizerState State, string? LastStartTag, string Expected, IReadOnlyList<string> ExpectedErrors);

/// <summary>What a run of the suite gave.</summary>
/// <param name="Cases">The number of cases in states that the tokenizer implements.</param>
/// <param name="Skipped">The number of cases in the script data states, which it does not (FR-IMP-345).</param>
/// <param name="Failures">The cases that fail, by name, with what is expected and what came.</param>
internal sealed record Html5LibTokenizerReport(int Cases, int Skipped, IReadOnlyDictionary<string, string> Failures);

/// <summary>
/// Reads and runs tests in the format of the tokenizer tests of html5lib-tests (T31.24.08, TR-IMP-011): JSON files with a list <c>tests</c>, each with <c>description</c>,
/// <c>input</c>, <c>output</c> and, where they differ from the default, <c>initialStates</c>, <c>lastStartTag</c>, <c>doubleEscaped</c> and <c>errors</c>.
/// </summary>
/// <remarks>
/// The tokens are compared, and the parse errors by their code. The order of the errors is not, because the format does not order an error against the tokens. Consecutive
/// character tokens count as one, as the format says.
/// </remarks>
internal static class Html5LibTokenizerSuite
{
    /// <summary>Reads a file.</summary>
    /// <param name="fileName">The name of the file, for the names of its cases.</param>
    /// <param name="content">Its content.</param>
    /// <param name="skipped">Receives the number of cases in states that the tokenizer does not implement.</param>
    /// <returns>The cases, one for each initial state of a test.</returns>
    /// <exception cref="FormatException">The file does not have the format.</exception>
    internal static IReadOnlyList<Html5LibTokenizerTest> Read(string fileName, ReadOnlyMemory<byte> content, out int skipped)
    {
        skipped = 0;
        List<Html5LibTokenizerTest> tests = [];
        using var document = JsonDocument.Parse(content);

        // The file about XML violations has another list; its tests are for tokenizers that make XML infosets.
        if (!document.RootElement.TryGetProperty("tests", out JsonElement list))
        {
            return tests;
        }

        int number = 0;
        foreach (JsonElement test in list.EnumerateArray())
        {
            number++;
            bool escaped = test.TryGetProperty("doubleEscaped", out JsonElement flag) && flag.GetBoolean();
            string input = Text(test.GetProperty("input"), escaped);
            string expected = string.Join("|", Merge(test.GetProperty("output").EnumerateArray().Select(token => Expected(token, escaped))));
            string[] errors = test.TryGetProperty("errors", out JsonElement listed) ? [.. listed.EnumerateArray().Select(static error => error.GetProperty("code").GetString()!).Order(StringComparer.Ordinal)] : [];
            string? lastStartTag = test.TryGetProperty("lastStartTag", out JsonElement last) ? last.GetString() : null;
            string[] states = test.TryGetProperty("initialStates", out JsonElement initial) ? [.. initial.EnumerateArray().Select(static state => state.GetString()!)] : ["Data state"];
            foreach (string state in states)
            {
                if (state == "Script data state")
                {
                    skipped++;
                    continue;
                }

                tests.Add(new Html5LibTokenizerTest(
                    string.Create(CultureInfo.InvariantCulture, $"{fileName}#{number} {state}"), test.GetProperty("description").GetString()!, input, State(state), lastStartTag, expected, errors));
            }
        }

        return tests;
    }

    /// <summary>Runs cases.</summary>
    internal static Html5LibTokenizerReport Run(IReadOnlyList<Html5LibTokenizerTest> tests, int skipped)
    {
        SortedDictionary<string, string> failures = new(StringComparer.Ordinal);
        foreach (Html5LibTokenizerTest test in tests)
        {
            (string tokens, IReadOnlyList<string> errors) = Tokenize(test);
            if (tokens != test.Expected)
            {
                failures.Add(test.Name, $"{test.Description}: expected {test.Expected}, got {tokens}");
            }
            else if (!errors.SequenceEqual(test.ExpectedErrors))
            {
                failures.Add(test.Name, $"{test.Description}: expected the errors [{string.Join(", ", test.ExpectedErrors)}], got [{string.Join(", ", errors)}]");
            }
        }

        return new Html5LibTokenizerReport(tests.Count, skipped, failures);
    }

    private static (string Tokens, IReadOnlyList<string> Errors) Tokenize(Html5LibTokenizerTest test)
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        List<HtmlParseErrorEntry> errors = [];

        // The input is a stream of a document, so its newlines are normalized first (13.2.3.5); the tokenizer is given the characters of a decoded document.
        var tokenizer = new HtmlTokenizer(test.Input, HtmlImportLimits.Default, guard, errors)
        {
            State = test.State,
            LastStartTagName = test.LastStartTag,
            SwitchesContentStates = false,
        };
        List<(string Kind, string Text)> tokens = [];
        for (HtmlToken token = tokenizer.Next(); token.Kind != HtmlTokenKind.EndOfFile; token = tokenizer.Next())
        {
            tokens.Add(Actual(token));
        }

        return (string.Join("|", Merge(tokens)), [.. errors.Select(static error => Code(error.Error)).Order(StringComparer.Ordinal)]);
    }

    private static (string Kind, string Text) Actual(HtmlToken token)
    {
        return token.Kind switch
        {
            HtmlTokenKind.Character => ("Character", token.Data),
            HtmlTokenKind.Comment => ("Comment", $"<!--{token.Data}-->"),
            HtmlTokenKind.EndTag => ("EndTag", $"</{token.Name}>"),
            HtmlTokenKind.StartTag => ("StartTag", Format(token.Name!, token.Attributes.Select(static attribute => (attribute.Name, attribute.Value)), token.SelfClosing)),
            HtmlTokenKind.Doctype => ("DOCTYPE", Doctype(token.Name, token.PublicIdentifier, token.SystemIdentifier, !token.ForceQuirks)),
            _ => (token.Kind.ToString(), token.ToString()),
        };
    }

    private static (string Kind, string Text) Expected(JsonElement token, bool escaped)
    {
        string kind = token[0].GetString()!;
        int length = token.GetArrayLength();
        return kind switch
        {
            "Character" => (kind, Text(token[1], escaped)),
            "Comment" => (kind, $"<!--{Text(token[1], escaped)}-->"),
            "EndTag" => (kind, $"</{Text(token[1], escaped)}>"),
            "StartTag" => (kind, Format(Text(token[1], escaped), token[2].EnumerateObject().Select(attribute => (Unescape(attribute.Name, escaped), Text(attribute.Value, escaped))), length > 3 && token[3].GetBoolean())),
            "DOCTYPE" => (kind, Doctype(Optional(token[1], escaped), Optional(token[2], escaped), Optional(token[3], escaped), token[4].GetBoolean())),
            _ => throw new FormatException($"'{kind}' is no token of the format."),
        };
    }

    /// <summary>Writes a start tag, its attributes by name, since the format keeps them in an object.</summary>
    internal static string Format(string name, IEnumerable<(string Name, string Value)> attributes, bool selfClosing)
    {
        StringBuilder text = new StringBuilder("<").Append(name);
        foreach ((string attribute, string value) in attributes.OrderBy(static attribute => attribute.Name, StringComparer.Ordinal))
        {
            _ = text.Append(' ').Append(attribute).Append("=\"").Append(value).Append('"');
        }

        return text.Append(selfClosing ? "/>" : ">").ToString();
    }

    private static string Doctype(string? name, string? publicIdentifier, string? systemIdentifier, bool correct)
    {
        return $"<!DOCTYPE {name ?? "(none)"} public={publicIdentifier ?? "(none)"} system={systemIdentifier ?? "(none)"}{(correct ? string.Empty : " quirks")}>";
    }

    private static IEnumerable<string> Merge(IEnumerable<(string Kind, string Text)> tokens)
    {
        StringBuilder? characters = null;
        foreach ((string kind, string text) in tokens)
        {
            if (kind == "Character")
            {
                _ = (characters ??= new StringBuilder()).Append(text);
                continue;
            }

            if (characters is not null)
            {
                yield return $"\"{characters}\"";
                characters = null;
            }

            yield return text;
        }

        if (characters is not null)
        {
            yield return $"\"{characters}\"";
        }
    }

    private static HtmlTokenizerState State(string name)
    {
        return name switch
        {
            "Data state" => HtmlTokenizerState.Data,
            "PLAINTEXT state" => HtmlTokenizerState.Plaintext,
            "RCDATA state" => HtmlTokenizerState.Rcdata,
            "RAWTEXT state" => HtmlTokenizerState.Rawtext,
            "CDATA section state" => HtmlTokenizerState.CdataSection,
            _ => throw new FormatException($"'{name}' is no initial state of the format."),
        };
    }

    private static string? Optional(JsonElement value, bool escaped)
    {
        return value.ValueKind == JsonValueKind.Null ? null : Text(value, escaped);
    }

    // A lone surrogate cannot be read from JSON as a string, so the files escape those tests twice; a raw one of the JSON text itself is taken from its text.
    private static string Text(JsonElement value, bool escaped)
    {
        return escaped ? Unescape(value.GetString()!, true) : value.GetString()!;
    }

    private static string Unescape(string text, bool escaped)
    {
        if (!escaped)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 5 < text.Length && text[i + 1] == 'u' && ushort.TryParse(text.AsSpan(i + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort unit))
            {
                _ = result.Append((char)unit);
                i += 5;
            }
            else
            {
                _ = result.Append(text[i]);
            }
        }

        return result.ToString();
    }

    // The code of a parse error in the standard: the words of the enum member, lowercased and joined by hyphens.
    private static string Code(HtmlParseError error)
    {
        var code = new StringBuilder();
        foreach (char c in error.ToString())
        {
            if (char.IsUpper(c) && code.Length > 0)
            {
                _ = code.Append('-');
            }

            _ = code.Append(char.ToLowerInvariant(c));
        }

        return code.ToString();
    }
}
