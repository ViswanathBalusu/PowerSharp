// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>The seeds and tokens of the Markdown targets: CommonMark 0.31.2 and the GFM extensions.</summary>
internal static class MarkdownGrammar
{
    public static IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "# Title\n\nSome *emphasis*, **strong** and `code`.\n",
        "- item\n- [ ] task\n  1. nested\n\n> quote\n> > deeper\n",
        "[link][ref] and ![image](/a.png \"title\")\n\n[ref]: https://example.com 'Title'\n",
        "| a | b |\n|:--|--:|\n| 1 | 2 |\n",
        "```cs\ncode\n```\n\n    indented\n\n---\n",
        "~~strike~~ www.example.com <https://a.b> a@b.c &amp; &#123; \\*",
        "Setext\n======\n\n<div>\nhtml\n</div>\n",
        "");

    public static IReadOnlyList<string> Dictionary { get; } =
    [
        "#", "##", "###### ", "*", "**", "_", "__", "`", "``", "```", "~~~", "~", "~~", "[", "]", "](", ")", "![", "[^", "<", ">", "</",
        "|", "|---|", ":--", "--:", "---", "***", "===", "- ", "+ ", "* ", "1. ", "1) ", "- [ ] ", "- [x] ", "> ", "    ", "\t", "\n", "\n\n",
        "  \n", "\\", "&amp;", "&#x41;", "&#0;", "&nbsp;", "<div>", "<!--", "-->", "<?", "?>", "<![CDATA[", "]]>", "www.", "http://",
        "https://", "mailto:", "@", "[ref]: ", " \"title\"", " 'title'", " (title)",
    ];

    /// <summary>The number of nodes of a document, for the behaviour signature.</summary>
    public static int CountNodes(DocumentNode document)
    {
        return document.DescendantsAndSelf().Count();
    }
}

/// <summary>The whole Markdown parser: <see cref="MarkdownParser"/> with every GFM inline extension and formulas.</summary>
internal sealed class MarkdownDocumentTarget : IFuzzTarget
{
    public string Name => "markdown";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => MarkdownGrammar.Seeds;

    public IReadOnlyList<string> Dictionary => MarkdownGrammar.Dictionary;

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        BlockParseResult result = MarkdownParser.Parse(TextInput.Decode(input), MarkdownLimits.Default, InlineExtensions.All | InlineExtensions.MathBlocks | InlineExtensions.InlineMath, scope.Diagnostics);
        return new FuzzRunResult(MarkdownGrammar.CountNodes(result.Document), TextInput.Ok);
    }
}

/// <summary>The block phase alone: <see cref="BlockParser"/>.</summary>
internal sealed class MarkdownBlockTarget : IFuzzTarget
{
    public string Name => "markdown-blocks";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => MarkdownGrammar.Seeds;

    public IReadOnlyList<string> Dictionary => MarkdownGrammar.Dictionary;

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        BlockParseResult result = BlockParser.Parse(TextInput.Decode(input), MarkdownLimits.Default, scope.Diagnostics);
        return new FuzzRunResult(MarkdownGrammar.CountNodes(result.Document), TextInput.Ok);
    }
}

/// <summary>The inline phase with CommonMark only (no GFM inline extension): <see cref="BlockParser"/>, then <see cref="InlineParser"/>.</summary>
internal sealed class MarkdownInlineTarget : IFuzzTarget
{
    public string Name => "markdown-inlines";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => MarkdownGrammar.Seeds;

    public IReadOnlyList<string> Dictionary => MarkdownGrammar.Dictionary;

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        MarkdownLimits limits = MarkdownLimits.Default;
        BlockParseResult result = BlockParser.Parse(TextInput.Decode(input), limits, scope.Diagnostics);
        InlineParser.ParseDocument(result.Document, result.References, InlineExtensions.None, limits, scope.Diagnostics);
        return new FuzzRunResult(MarkdownGrammar.CountNodes(result.Document), TextInput.Ok);
    }
}

/// <summary>
/// Link reference definitions: <see cref="LinkReferenceDefinitionParser"/> on the input as the raw text of a paragraph, reading
/// definitions one after the other as the block parser does.
/// </summary>
internal sealed class MarkdownLinkReferenceTarget : IFuzzTarget
{
    /// <summary>The most definitions read from one input; a parser that does not advance would otherwise loop.</summary>
    private const int MaxDefinitions = 10_000;

    public string Name => "markdown-link-references";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "[foo]: /url \"title\"\n",
        "[a]: <b c> 'd'\n[e]:\n  f\n  (g)\nrest",
        "[ \\] ]: http://example.com\n",
        "[x]: y \"unterminated\n");

    public IReadOnlyList<string> Dictionary => MarkdownGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        string text = TextInput.Decode(input);
        int position = 0;
        int count = 0;
        var digest = new System.Text.StringBuilder();
        while (count < MaxDefinitions && LinkReferenceDefinitionParser.TryParse(text, position, out ParsedLinkReferenceDefinition definition))
        {
            if (definition.NextStart <= position || definition.NextStart > text.Length)
            {
                throw new InvalidOperationException($"The definition at {position} ends at {definition.NextStart}, which does not advance through the text of length {text.Length}.");
            }

            _ = digest.Append(definition.Label).Append('\u0001').Append(definition.Destination).Append('\u0001').Append(definition.Title).Append('\u0002');
            position = definition.NextStart;
            count++;
        }

        // How far the definitions reached, as a bucket, is the feedback: a definition that grows by a title or a continuation line is new behaviour.
        string outcome = string.Concat(count == 0 ? TextInput.SyntaxError : TextInput.Ok, "@", Engine.Bucket(position).ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new FuzzRunResult(count, outcome, digest.ToString());
    }
}
