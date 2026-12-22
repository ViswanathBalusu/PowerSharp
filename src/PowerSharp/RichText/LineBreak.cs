// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// A line break inside a paragraph (<c>a:br</c>, <c>CT_TextLineBreak</c> of ECMA-376-1; spec 11 section 3.3, FR-TXT-002). It
/// contributes <c>\n</c> (U+000A) to agent text (spec 11 section 6.5).
/// </summary>
/// <remarks>
/// The run properties of the break (<c>a:rPr</c>) set the size of the line it ends. <see cref="Properties"/> is owned by the
/// break from its creation and is never replaced and never <see langword="null"/>.
/// </remarks>
public sealed partial class LineBreak : InlineItem
{
    /// <summary>Initializes a detached line break.</summary>
    /// <param name="properties">
    /// The run properties to copy, or <see langword="null"/> to declare none. The break owns a copy; <paramref name="properties"/>
    /// itself is not attached.
    /// </param>
    public LineBreak(RunProperties? properties = null)
    {
        Properties = Adopt(CopyOrCreate(properties));
    }

    /// <summary>Gets the declared run properties of the break (<c>a:rPr</c>).</summary>
    public RunProperties Properties { get; }

    /// <summary>Gets 1: a line break contributes <c>\n</c> to agent text.</summary>
    public override int AgentLength => 1;

    /// <inheritdoc/>
    internal override string DiagnosticName => "LineBreak";

    /// <inheritdoc/>
    internal override void AppendAgentText(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append('\n');
    }
}
