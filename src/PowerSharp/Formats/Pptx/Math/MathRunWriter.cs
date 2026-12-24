// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Writes <c>m:r</c> and <c>m:ctrlPr</c> (spec 19 section 5.3, SR-MTH-050 to SR-MTH-054, FR-MTH-052, T19.03.02).
/// </summary>
/// <remarks>
/// <para><b>Order.</b> <c>m:rPr</c>, the WordprocessingML properties as they were read, <c>a:rPr</c>, <c>m:t</c>, with what the reader kept around them (<see cref="MathRunReader"/>).</para>
/// <para>
/// <b><c>m:rPr</c>.</b> The schema has either <c>m:nor</c> or <c>m:scr</c> and <c>m:sty</c>. A run that declares normal text is written with <c>m:nor</c> alone, because the letter style has no effect on it;
/// one that declares normal text off together with a letter style is written with the style alone, because off is the default.
/// </para>
/// <para><b>White space.</b> <c>m:t</c> gets <c>xml:space="preserve"</c> when its text starts or ends with white space, holds two spaces in a row, or a tab.</para>
/// </remarks>
internal static class MathRunWriter
{
    private const string SpaceAttribute = "space";

    /// <summary>Writes a run.</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="run">The run.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Write(MathWriteContext context, MathRun run)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(run);
        context.Start("r", run);
        context.WriteGap(run, 0);
        WriteProperties(context, run.DeclaredProperties);
        context.WriteGap(run, MathRunReader.DrawingPropertiesChild);
        if (run.DeclaredDrawingProperties is { } drawing)
        {
            WriteRunProperties(context, drawing);
        }

        context.WriteGap(run, MathRunReader.TextChild);
        context.Start("t");
        if (NeedsPreserve(run.Text))
        {
            context.Xml.WriteAttributeString("xml", SpaceAttribute, null, "preserve");
        }

        if (run.Text.Length > 0)
        {
            context.Xml.WriteString(run.Text);
        }

        context.End();
        context.WriteGap(run, MathRunReader.TextChild + 1);
        context.End();
    }

    /// <summary>Tells whether <c>m:t</c> needs <c>xml:space="preserve"</c> for a text (SR-MTH-052).</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal static bool NeedsPreserve(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length > 0
            && (text[0] is ' ' or '\t' || text[^1] is ' ' or '\t' || text.Contains("  ", StringComparison.Ordinal) || text.Contains('\t', StringComparison.Ordinal));
    }

    /// <summary>Tells whether <see cref="WriteControlProperties"/> writes an element.</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="properties">The control properties, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the properties declare something or keep XML of the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal static bool HasControlProperties(MathWriteContext context, RunProperties? properties)
    {
        ArgumentNullException.ThrowIfNull(context);
        return properties is not null && RunPropertiesWriter.HasContent(properties, context.Emitter);
    }

    /// <summary>Writes <c>m:ctrlPr</c> with its <c>a:rPr</c> and the WordprocessingML properties and revision marks that were read (SR-MTH-054), or nothing when there is neither.</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="properties">The control properties, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal static void WriteControlProperties(MathWriteContext context, RunProperties? properties)
    {
        if (!HasControlProperties(context, properties))
        {
            return;
        }

        context.Start(MathValueReader.ControlPropertiesName);
        if (HasDrawingContent(context, properties!))
        {
            WriteRunProperties(context, properties!);
        }

        context.WritePartLevel(properties!);
        context.End();
    }

    // m:rPr (CT_RPR): m:lit, m:nor or m:scr and m:sty, m:brk, m:aln; what the reader kept stands behind the number of properties that were in front of it.
    private static void WriteProperties(MathWriteContext context, MathRunProperties properties)
    {
        bool isNormal = properties.NormalText == true;
        string? script = isNormal ? null : properties.ScriptToken;
        string? style = isNormal ? null : properties.StyleToken;
        bool? normal = !isNormal && (script is not null || style is not null) ? null : properties.NormalText;
        bool hasKept = context.Emitter is not null && properties.HasPreserved;
        if (properties.Literal is null && normal is null && script is null && style is null && properties.Break is null && properties.AlignmentPoint is null && !hasKept)
        {
            return;
        }

        context.Start("rPr", properties);
        TextWriteSupport.ChildGaps gaps = context.Gaps(properties);
        Child("lit", properties.Literal is { } literal ? OnOffValue.ToToken(literal) : null);
        Child("nor", normal is { } value ? OnOffValue.ToToken(value) : null);
        Child("scr", script);
        Child("sty", style);
        if (properties.Break is { } lineBreak)
        {
            gaps.BeforeChild();
            context.Start("brk");
            if ((lineBreak.OriginalAlignAtToken ?? lineBreak.AlignAt?.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { } alignAt)
            {
                MathNamespaces.Attribute(context.Xml, "alnAt", alignAt);
            }

            context.End();
            gaps.ChildWritten();
        }

        Child("aln", properties.AlignmentPoint is { } alignment ? OnOffValue.ToToken(alignment) : null);
        gaps.Finish();
        context.End();

        void Child(string name, string? token)
        {
            if (token is null)
            {
                return;
            }

            gaps.BeforeChild();
            context.Start(name);
            MathNamespaces.Attribute(context.Xml, "val", token);
            context.End();
            gaps.ChildWritten();
        }
    }

    private static void WriteRunProperties(MathWriteContext context, RunProperties properties)
    {
        _ = RunPropertiesWriter.Write(
            context.Writer,
            "rPr",
            properties,
            context.HyperlinkHost,
            context.Emitter,
            context.LinksOf?.Invoke(properties) ?? default,
            prefix: context.Prefix,
            images: context.Images);
    }

    // Whether a:rPr has something to hold, apart from the children of m:ctrlPr that are kept on the same node.
    private static bool HasDrawingContent(MathWriteContext context, RunProperties properties)
    {
        if (RunPropertiesWriter.HasContent(properties, emitter: null))
        {
            return true;
        }

        if (context.Emitter is null || properties.PreservedOrNull is not { } content)
        {
            return false;
        }

        foreach (PreservedPayload payload in content)
        {
            if (payload.Anchor.Kind != PreservedAnchorKind.PartLevel)
            {
                return true;
            }
        }

        return false;
    }
}
