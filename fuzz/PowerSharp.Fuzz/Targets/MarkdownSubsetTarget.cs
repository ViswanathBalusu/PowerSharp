// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText.Markdown;

namespace PowerSharp.Fuzz.Targets;

/// <summary>The Markdown subset of text bodies (spec 11 section 6.6.5): <see cref="MarkdownSubsetParser"/>, which accepts any text.</summary>
internal sealed class MarkdownSubsetTarget : IFuzzTarget
{
    public string Name => "markdown-subset";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => MarkdownGrammar.Seeds;

    public IReadOnlyList<string> Dictionary => MarkdownGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        MarkdownSubset result = MarkdownSubsetParser.Parse(TextInput.Decode(input));
        var digest = new StringBuilder();
        foreach (MarkdownBlock block in result.Blocks)
        {
            if (block.Depth is < 0 or >= MarkdownSubsetParser.MaxListDepth)
            {
                throw new InvalidOperationException("A block is nested " + block.Depth.ToString(CultureInfo.InvariantCulture) + " levels deep.");
            }

            _ = digest.Append((int)block.Kind).Append(CultureInfo.InvariantCulture, $"{block.Depth}{block.FirstNumber}");
            foreach (MarkdownInline inline in block.Inlines)
            {
                _ = digest.Append((int)inline.Styles).Append(inline.Text).Append('\u0001').Append(inline.Link?.Destination).Append('\u0001').Append(inline.Link?.Title);
            }

            _ = digest.Append('\u0002');
        }

        return new FuzzRunResult(result.Blocks.Count + result.Warnings.Count, TextInput.Ok, digest.ToString());
    }
}
