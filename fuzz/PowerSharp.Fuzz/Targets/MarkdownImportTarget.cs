// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The way from a Markdown document to a deck: <see cref="MarkdownImporter"/> with the front matter, the mapping to slides, images from <c>data:</c> URIs, the
/// highlighting of code and the build report. There is no resolver, so nothing outside the input is read.
/// </summary>
internal sealed class MarkdownImportTarget : IFuzzTarget
{
    public string Name => "markdown-import";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "---\ntitle: Plan\nsize: 4:3\nfooter: Draft\npaginate: true\n---\n# Plan\n\nby the team\n\n## Goals\n\n- Grow\n  - by ten\n- Save\n",
        "# A\n\n![dot](data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==)\n\n---\n\n| a | b |\n|---|--:|\n| 1 | 2 |\n",
        "## Code\n\n```csharp\nvar s = $\"a{1}\"; // c\n```\n\n```json\n{ \"a\": [1, true] }\n```\n\n```xml\n<a b='c'><!-- d --></a>\n```\n",
        "---\ntheme: none\nbroken\n---\n",
        "");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        .. MarkdownGrammar.Dictionary,
        "title: ", "template: ", "theme: ", "size: 16:9", "footer: ", "paginate: true", "```csharp\n", "```python\n", "```js\n", "```sh\n", "```json\n", "```xml\n",
        "\"\"\"", "'''", "$\"", "@\"", "${", "/*", "*/", "//", "data:image/png;base64,",
    ];

    // MarkdownImporterTests compares two imports of one document; a second build here would halve the number of inputs.
    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        MarkdownImportResult result = MarkdownImporter.Import(TextInput.Decode(input), options: new MarkdownImportOptions { EnableInlineMath = true }, cancellationToken: scope.Cancellation);
        using Presentation? deck = result.Presentation;
        if (result.Report.Errors.FirstOrDefault(static error => error.Code != "PSA4004") is { } other)
        {
            throw new InvalidOperationException("The import refused a document with " + other.Code + " instead of PSA4004.");
        }

        if (deck is null && result.Report.Errors.Count == 0 && result.Report.Build.Errors.Count == 0)
        {
            throw new InvalidOperationException("The import made no deck and does not say why.");
        }

        return deck is null
            ? new FuzzRunResult(0, TextInput.SyntaxErrorAt(result.Report.Errors.Count > 0 ? result.Report.Errors[0].Line : 0))
            : new FuzzRunResult(deck.Slides.Sum(static slide => 1 + slide.Shapes.Shapes.Count), TextInput.Ok);
    }
}
