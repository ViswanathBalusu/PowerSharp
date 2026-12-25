// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Enhancements;
using PowerSharp.Formats;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Markdown;

/// <summary>Where a Markdown document is cut into slides (spec 40 FR-ENH-061).</summary>
public enum MarkdownSplitOn
{
    /// <summary>At thematic breaks when the document has one, else at level-2 headings, with level-1 headings as section slides.</summary>
    Auto = 0,

    /// <summary>At thematic breaks (<c>---</c>).</summary>
    ThematicBreak = 1,

    /// <summary>Before each level-1 heading.</summary>
    Heading1 = 2,

    /// <summary>Before each level-2 heading.</summary>
    Heading2 = 3,
}

/// <summary>The options of a Markdown import.</summary>
public sealed record MarkdownImportOptions
{
    /// <summary>Gets where the document is cut into slides.</summary>
    public MarkdownSplitOn SplitOn
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(SplitOn), value, "The value is not a member of MarkdownSplitOn.");
            }

            field = value;
        }
    }

    /// <summary>Gets the only way images are read. Without one, only <c>data:</c> images are kept and every other one is reported; nothing is fetched.</summary>
    public IResourceResolver? ResourceResolver { get; init; }

    /// <summary>
    /// Gets what turns the <c>template</c> of the front matter into a deck when no template is given, or <see langword="null"/> (the default) for nothing: the front matter
    /// is text of the document, and no path or address in it is opened. It returns <see langword="null"/> for an unknown name. The import does not change or dispose the deck.
    /// </summary>
    public Func<string, Presentation?>? ResolveTemplate { get; init; }

    /// <summary>Gets the layout services that measure the text (spec 38 section 9). Without them the lengths of texts are estimated.</summary>
    public LayoutServices Layout { get => field ?? LayoutServices.None; init; }

    /// <summary>Gets what is done with text that does not fit its placeholder.</summary>
    public OverflowPolicy Overflow { get => field ?? new(); init; }

    /// <summary>Gets a value indicating whether fenced code in a known language gets colors of the theme. The default is <see langword="true"/>.</summary>
    public bool HighlightCode { get; init; } = true;

    /// <summary>Gets a value indicating whether text between single dollar signs, as in <c>$x^2$</c>, is a formula in LaTeX. The default is <see langword="false"/>.</summary>
    /// <remarks>
    /// A formula begins at a dollar sign with no white space behind it and ends at the next one with no white space before it and no digit behind it. Formulas between two pairs of dollar signs that stand alone,
    /// and fenced code of the language <c>math</c>, are always formulas. LaTeX that cannot be read stays as monospace text, with a note.
    /// </remarks>
    public bool EnableInlineMath { get; init; }

    /// <summary>
    /// Gets the limits of the import, of which it reads those of Markdown, such as <see cref="EnhancementLimits.MaxMarkdownInputLength"/> (FR-ENH-401). The default is
    /// <see cref="EnhancementLimits.Default"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public EnhancementLimits Limits
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Limits));
            field = value;
        }
    } = EnhancementLimits.Default;
}
