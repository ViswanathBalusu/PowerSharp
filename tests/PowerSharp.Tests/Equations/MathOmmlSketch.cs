// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Writes the declared state of a math tree as compact OMML text (ECMA-376-1 section 22.1), so that a test can compare what a builder
/// made with a golden string. It writes what the model declares and nothing else: a property that is <see langword="null"/> is not
/// written, an empty argument is an empty element, and the <c>Cambria Math</c> typeface that every created run declares is left out
/// (the tests check it on its own). The OMML writer of the library (chapter 19 section 5) is a later task; this sketch stands in for it.
/// </summary>
internal static class MathOmmlSketch
{
    /// <summary>Writes a zone or a paragraph.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The OMML text, without whitespace between elements.</returns>
    public static string Write(MathContent content)
    {
        var text = new StringBuilder();
        WriteContent(text, content);
        return text.ToString();
    }

    /// <summary>Writes one node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The OMML text, without whitespace between elements.</returns>
    public static string Write(MathNode node)
    {
        var text = new StringBuilder();
        WriteNode(text, node);
        return text.ToString();
    }

    private static void WriteContent(StringBuilder text, MathContent content)
    {
        switch (content)
        {
            case MathZone zone:
                text.Append("<m:oMath>");
                foreach (MathNode node in zone.Nodes)
                {
                    WriteNode(text, node);
                }

                text.Append("</m:oMath>");
                break;
            case MathParagraph paragraph:
                text.Append("<m:oMathPara>");
                if (paragraph.Justification is { } justification)
                {
                    text.Append("<m:oMathParaPr><m:jc m:val=\"").Append(justification.ToString().ToLowerInvariant()).Append("\"/></m:oMathParaPr>");
                }

                foreach (MathZone zone in paragraph.Zones)
                {
                    WriteContent(text, zone);
                }

                text.Append("</m:oMathPara>");
                break;
            default:
                throw new NotSupportedException(content.GetType().Name);
        }
    }

    private static void WriteNode(StringBuilder text, MathNode node)
    {
        switch (node)
        {
            case MathRun run:
                WriteRun(text, run);
                break;
            case MathFraction fraction:
                text.Append("<m:f>");
                Properties(text, "m:fPr", fraction.Kind is { } kind ? Value("m:type", KindToken(kind)) : null);
                Argument(text, "m:num", fraction.Numerator);
                Argument(text, "m:den", fraction.Denominator);
                text.Append("</m:f>");
                break;
            case MathRadical radical:
                text.Append("<m:rad>");
                Properties(text, "m:radPr", Flag("m:degHide", radical.HideDegree));
                Argument(text, "m:deg", radical.Degree);
                Argument(text, "m:e", radical.Base);
                text.Append("</m:rad>");
                break;
            case MathSubscript subscript:
                text.Append("<m:sSub>");
                Argument(text, "m:e", subscript.Base);
                Argument(text, "m:sub", subscript.Subscript);
                text.Append("</m:sSub>");
                break;
            case MathSuperscript superscript:
                text.Append("<m:sSup>");
                Argument(text, "m:e", superscript.Base);
                Argument(text, "m:sup", superscript.Superscript);
                text.Append("</m:sSup>");
                break;
            case MathSubSuperscript both:
                text.Append("<m:sSubSup>");
                Properties(text, "m:sSubSupPr", Flag("m:alnScr", both.AlignScripts));
                Argument(text, "m:e", both.Base);
                Argument(text, "m:sub", both.Subscript);
                Argument(text, "m:sup", both.Superscript);
                text.Append("</m:sSubSup>");
                break;
            case MathPreSubSuperscript pre:
                text.Append("<m:sPre>");
                Argument(text, "m:sub", pre.Subscript);
                Argument(text, "m:sup", pre.Superscript);
                Argument(text, "m:e", pre.Base);
                text.Append("</m:sPre>");
                break;
            case MathNary nary:
                text.Append("<m:nary>");
                Properties(
                    text,
                    "m:naryPr",
                    nary.Operator is { } op ? Value("m:chr", op) : null,
                    nary.LimitLocation is { } location ? Value("m:limLoc", location == MathLimitLocation.UnderOver ? "undOvr" : "subSup") : null,
                    Flag("m:grow", nary.Grow),
                    Flag("m:subHide", nary.HideSubscript),
                    Flag("m:supHide", nary.HideSuperscript));
                Argument(text, "m:sub", nary.Subscript);
                Argument(text, "m:sup", nary.Superscript);
                Argument(text, "m:e", nary.Base);
                text.Append("</m:nary>");
                break;
            case MathDelimiter delimiter:
                text.Append("<m:d>");
                Properties(
                    text,
                    "m:dPr",
                    delimiter.BeginCharacter is { } begin ? Value("m:begChr", begin) : null,
                    delimiter.SeparatorCharacter is { } separator ? Value("m:sepChr", separator) : null,
                    delimiter.EndCharacter is { } end ? Value("m:endChr", end) : null,
                    Flag("m:grow", delimiter.Grow),
                    delimiter.Shape is { } shape ? Value("m:shp", shape == MathDelimiterShape.Centered ? "centered" : "match") : null);
                foreach (MathArgument argument in delimiter.Arguments)
                {
                    Argument(text, "m:e", argument);
                }

                text.Append("</m:d>");
                break;
            case MathFunction function:
                text.Append("<m:func>");
                Argument(text, "m:fName", function.Name);
                Argument(text, "m:e", function.Base);
                text.Append("</m:func>");
                break;
            case MathAccent accent:
                text.Append("<m:acc>");
                Properties(text, "m:accPr", accent.Character is { } accentCharacter ? Value("m:chr", accentCharacter) : null);
                Argument(text, "m:e", accent.Base);
                text.Append("</m:acc>");
                break;
            case MathBar bar:
                text.Append("<m:bar>");
                Properties(text, "m:barPr", bar.Position is { } position ? Value("m:pos", PositionToken(position)) : null);
                Argument(text, "m:e", bar.Base);
                text.Append("</m:bar>");
                break;
            case MathGroupCharacter group:
                text.Append("<m:groupChr>");
                Properties(
                    text,
                    "m:groupChrPr",
                    group.Character is { } groupCharacter ? Value("m:chr", groupCharacter) : null,
                    group.Position is { } groupPosition ? Value("m:pos", PositionToken(groupPosition)) : null,
                    group.VerticalJustification is { } justification ? Value("m:vertJc", PositionToken(justification)) : null);
                Argument(text, "m:e", group.Base);
                text.Append("</m:groupChr>");
                break;
            case MathLowerLimit lower:
                text.Append("<m:limLow>");
                Argument(text, "m:e", lower.Base);
                Argument(text, "m:lim", lower.Limit);
                text.Append("</m:limLow>");
                break;
            case MathUpperLimit upper:
                text.Append("<m:limUpp>");
                Argument(text, "m:e", upper.Base);
                Argument(text, "m:lim", upper.Limit);
                text.Append("</m:limUpp>");
                break;
            case MathMatrix matrix:
                text.Append("<m:m>");
                for (int row = 0; row < matrix.RowCount; row++)
                {
                    text.Append("<m:mr>");
                    for (int column = 0; column < matrix.ColumnCount; column++)
                    {
                        Argument(text, "m:e", matrix[row, column]);
                    }

                    text.Append("</m:mr>");
                }

                text.Append("</m:m>");
                break;
            case MathEquationArray array:
                text.Append("<m:eqArr>");
                foreach (MathArgument row in array.Rows)
                {
                    Argument(text, "m:e", row);
                }

                text.Append("</m:eqArr>");
                break;
            case MathBox box:
                text.Append("<m:box>");
                Argument(text, "m:e", box.Base);
                text.Append("</m:box>");
                break;
            case MathBorderBox border:
                text.Append("<m:borderBox>");
                Argument(text, "m:e", border.Base);
                text.Append("</m:borderBox>");
                break;
            case MathPhantom phantom:
                text.Append("<m:phant>");
                Properties(text, "m:phantPr", Flag("m:show", phantom.Show));
                Argument(text, "m:e", phantom.Base);
                text.Append("</m:phant>");
                break;
            default:
                throw new NotSupportedException(node.GetType().Name);
        }
    }

    private static void WriteRun(StringBuilder text, MathRun run)
    {
        text.Append("<m:r>");
        MathRunProperties properties = run.Properties;
        Properties(
            text,
            "m:rPr",
            Flag("m:lit", properties.Literal),
            Flag("m:nor", properties.NormalText),
            properties.Script is { } script ? Value("m:scr", ScriptToken(script)) : null,
            properties.Style is { } style ? Value("m:sty", StyleToken(style)) : null);
        if (run.DrawingProperties is { } drawing && (drawing.Bold is not null || drawing.Italic is not null))
        {
            text.Append("<a:rPr").Append(drawing.Bold == true ? " b=\"1\"" : string.Empty).Append(drawing.Italic == true ? " i=\"1\"" : string.Empty).Append("/>");
        }

        text.Append("<m:t>").Append(run.Text).Append("</m:t></m:r>");
    }

    private static void Argument(StringBuilder text, string name, MathArgument argument)
    {
        if (argument.Nodes.Count == 0 && argument.ArgumentSize is null)
        {
            text.Append('<').Append(name).Append("/>");
            return;
        }

        text.Append('<').Append(name).Append('>');
        if (argument.ArgumentSize is { } size)
        {
            text.Append("<m:argPr><m:argSz m:val=\"").Append(size).Append("\"/></m:argPr>");
        }

        foreach (MathNode node in argument.Nodes)
        {
            WriteNode(text, node);
        }

        text.Append("</").Append(name).Append('>');
    }

    private static void Properties(StringBuilder text, string name, params string?[] declared)
    {
        string[] items = [.. declared.Where(static item => item is not null).Select(static item => item!)];
        if (items.Length == 0)
        {
            return;
        }

        text.Append('<').Append(name).Append('>');
        foreach (string item in items)
        {
            text.Append(item);
        }

        text.Append("</").Append(name).Append('>');
    }

    private static string Value(string name, string value)
    {
        return "<" + name + " m:val=\"" + value + "\"/>";
    }

    private static string? Flag(string name, bool? value)
    {
        return value is { } flag ? Value(name, flag ? "1" : "0") : null;
    }

    private static string KindToken(MathFractionKind kind)
    {
        return kind switch
        {
            MathFractionKind.Bar => "bar",
            MathFractionKind.Skewed => "skw",
            MathFractionKind.Linear => "lin",
            MathFractionKind.NoBar => "noBar",
            _ => throw new NotSupportedException(kind.ToString()),
        };
    }

    private static string PositionToken(MathVerticalPosition position)
    {
        return position == MathVerticalPosition.Top ? "top" : "bot";
    }

    private static string ScriptToken(MathScript script)
    {
        return script switch
        {
            MathScript.Roman => "roman",
            MathScript.Script => "script",
            MathScript.Fraktur => "fraktur",
            MathScript.DoubleStruck => "double-struck",
            MathScript.SansSerif => "sans-serif",
            MathScript.Monospace => "monospace",
            _ => throw new NotSupportedException(script.ToString()),
        };
    }

    private static string StyleToken(MathStyle style)
    {
        return style switch
        {
            MathStyle.Plain => "p",
            MathStyle.Bold => "b",
            MathStyle.Italic => "i",
            MathStyle.BoldItalic => "bi",
            _ => throw new NotSupportedException(style.ToString()),
        };
    }
}
