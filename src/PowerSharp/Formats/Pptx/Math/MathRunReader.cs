// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Reads the math runs of Office Math (<c>m:r</c>, <c>CT_R</c> of ECMA-376-1 section 22.1.2; spec 19 section 5.3, SR-MTH-050 to SR-MTH-054, FR-MTH-052, FR-MTH-053) into
/// <see cref="MathRun"/>, as PowerPoint writes them and as Word content pasted into a slide holds them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Properties.</b> <c>m:rPr</c> (<c>CT_RPR</c>) maps to <see cref="MathRun.Properties"/>: <c>m:lit</c>, <c>m:nor</c> and <c>m:aln</c> as on/off values (SR-MTH-009),
/// <c>m:scr</c> and <c>m:sty</c> as tokens (a token outside the schema is kept as <c>Unknown</c> with PS1907) and <c>m:brk</c> with its <c>m:alnAt</c> (SR-MTH-051).
/// <c>a:rPr</c> is read with the run property reader of chapter 11 into <see cref="MathRun.DrawingProperties"/>, which a run without it does not have. The
/// WordprocessingML <c>w:rPr</c> of pasted Word math is kept verbatim on the run, at <see cref="PreservedAnchor.BeforeChild"/>(1), the place of the DrawingML
/// properties, so that a writer emits it untouched next to an <c>a:rPr</c> that an edit adds (FR-MTH-052). A second <c>m:rPr</c>, <c>a:rPr</c> or <c>w:rPr</c> is dropped
/// with PS1907.
/// </para>
/// <para>
/// <b>Text.</b> The content of every <c>m:t</c> of the run, and of a <c>w:t</c> of Word run content, is concatenated in document order with all its white space,
/// whatever <c>xml:space</c> says (SR-MTH-052); mathematical alphanumeric characters such as U+1D465 stay exactly as stored (FR-MTH-053). Run text holds no line or
/// paragraph break (spec 19 section 3.2 invariant 3): a carriage return, line feed, U+000B, U+2028 or U+2029 becomes a space, and a character that XML 1.0 does not
/// allow becomes U+FFFD, both with PS1907; an element inside <c>m:t</c> is skipped with PS1907.
/// </para>
/// <para>
/// <b>Word run content.</b> The other WordprocessingML run content inside <c>m:r</c> (<c>w:br</c>, <c>w:sym</c>, <c>w:tab</c> and the rest of
/// <c>EG_RunInnerContent</c>) is kept verbatim on the run in document order (SR-MTH-053): at <see cref="PreservedAnchor.BeforeChild"/>(2), in front of the text, while
/// no text was read, and at <see cref="PreservedAnchor.AfterChild"/>(2), behind it, afterwards. The known children of a run that the anchors count are
/// <c>m:rPr</c> (0), the DrawingML properties (1) and the text (2), in the order that writers write them (SR-MTH-050).
/// </para>
/// <para>
/// <b>Unknown content (SR-MTH-011).</b> Any other child, in the math namespace or another, is kept verbatim on the run with PS1901 at <see cref="PreservedAnchor.BeforeChild"/> of
/// the position behind the last known child in front of it (0 before <c>m:rPr</c>, 1 after it, 2 after the DrawingML properties) and at <see cref="PreservedAnchor.AfterChild"/>(2)
/// behind the text; the attributes of the run are kept at <see cref="PreservedAnchor.Attributes"/>, and those of <c>m:rPr</c> on its properties. Unknown children of <c>m:rPr</c>
/// sit on <see cref="MathRun.Properties"/> at <c>BeforeChild</c> of the number of properties in front of them (<see cref="MathPreservation"/>).
/// </para>
/// </remarks>
internal static class MathRunReader
{
    /// <summary>The WordprocessingML namespace of Transitional documents (<c>w</c>).</summary>
    internal const string WordprocessingMlNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>The WordprocessingML namespace of Strict documents.</summary>
    internal const string StrictWordprocessingMlNamespace = "http://purl.oclc.org/ooxml/wordprocessingml/main";

    /// <summary>The position among the known children of a run of its DrawingML properties, where WordprocessingML run properties are kept.</summary>
    internal const int DrawingPropertiesChild = 1;

    /// <summary>The position among the known children of a run of its text, around which Word run content is kept.</summary>
    internal const int TextChild = 2;

    /// <summary>Reads the <c>m:r</c> element that the reader is on into a detached run. See the remarks of the class.</summary>
    /// <param name="state">The state of the read; the caller counted the node.</param>
    /// <returns>The run.</returns>
    /// <remarks>On return the reader is on the end tag of the element, or on its start tag when the element is empty.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    internal static MathRun Read(MathReadState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var run = MathRun.CreateFromFile(string.Empty, drawingProperties: null);
        RunText text = default;
        bool hasText = false;
        bool hasMathProperties = false;
        bool hasDrawingProperties = false;
        bool hasWordProperties = false;

        // The position among the known children (m:rPr, the DrawingML properties, the text) behind the last one that was read: where an unknown element is kept.
        int gap = 0;
        _ = MathPreservation.KeepAttributes(state, run);
        MathReader.ReadChildren(state, current =>
        {
            PptxPartReader reader = current.Reader;
            if (MathReader.IsMathElement(reader, "rPr"))
            {
                if (current.Claim(ref hasMathProperties))
                {
                    ReadProperties(current, run.Properties);
                }

                gap = Math.Max(gap, DrawingPropertiesChild);
            }
            else if (MathReader.IsMathElement(reader, "t"))
            {
                AppendText(current, ref text);
                hasText = true;
                gap = TextChild;
            }
            else if (TextReadSupport.IsDrawingMl(reader, "rPr"))
            {
                if (current.Claim(ref hasDrawingProperties))
                {
                    current.ReadRunProperties(run.GetOrCreateDrawingProperties());
                }

                gap = Math.Max(gap, TextChild);
            }
            else if (IsWordprocessingMl(reader.NamespaceURI))
            {
                switch (reader.LocalName)
                {
                    case "rPr":
                        if (current.Claim(ref hasWordProperties))
                        {
                            run.Preserved.Add(current.ReadPayload().WithAnchor(PreservedAnchor.BeforeChild(DrawingPropertiesChild)));
                        }

                        gap = Math.Max(gap, TextChild);
                        break;
                    case "t":
                        AppendText(current, ref text);
                        hasText = true;
                        break;
                    default:
                        PreservedAnchor anchor = hasText ? PreservedAnchor.AfterChild(TextChild) : PreservedAnchor.BeforeChild(TextChild);
                        run.Preserved.Add(current.ReadPayload().WithAnchor(anchor));
                        break;
                }
            }
            else
            {
                // Any other child (SR-MTH-011), in the namespace of math or another: behind the last known child in front of it.
                _ = MathPreservation.KeepChild(current, run, hasText ? PreservedAnchor.AfterChild(TextChild) : PreservedAnchor.BeforeChild(gap));
            }
        });

        if (text.ToString() is { Length: > 0 } read)
        {
            run.Text = read;
        }

        return run;
    }

    /// <summary>Reads the <c>m:rPr</c> element that the reader is on into <paramref name="target"/> (SR-MTH-051). A second child of one name is dropped with PS1907.</summary>
    /// <param name="state">The state of the read.</param>
    /// <param name="target">The properties of the run.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReadProperties(MathReadState state, MathRunProperties target)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(target);
        _ = MathPreservation.KeepAttributes(state, target);
        MathValueReader.ReadPropertyChildren(state, current =>
        {
            switch (current.Reader.LocalName)
            {
                case "lit":
                    target.Literal = OnOffValue.Read(current);
                    return true;
                case "nor":
                    target.NormalText = OnOffValue.Read(current);
                    return true;
                case "scr":
                    MathValueReader.ReadToken(current, MathTokens.Scripts, target.SetScriptFromToken);
                    return true;
                case "sty":
                    MathValueReader.ReadToken(current, MathTokens.Styles, target.SetStyleFromToken);
                    return true;
                case "brk":
                    target.Break = MathValueReader.ReadBreak(current);
                    return true;
                case "aln":
                    target.AlignmentPoint = OnOffValue.Read(current);
                    return true;
                default:
                    return false;
            }
        }, target, positional: true);
    }

    /// <summary>Tells whether a namespace is WordprocessingML, Transitional or Strict.</summary>
    /// <param name="namespaceUri">The namespace.</param>
    /// <returns><see langword="true"/> for the <c>w</c> namespace.</returns>
    internal static bool IsWordprocessingMl(string namespaceUri)
    {
        return string.Equals(namespaceUri, WordprocessingMlNamespace, StringComparison.Ordinal)
            || string.Equals(namespaceUri, StrictWordprocessingMlNamespace, StringComparison.Ordinal);
    }

    // Appends the content of the m:t or w:t element that the reader is on, with its white space; repairs what run text cannot hold (see the remarks of the class).
    private static void AppendText(MathReadState state, ref RunText text)
    {
        PptxPartReader reader = state.Reader;
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        bool repaired = false;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            switch (reader.NodeType)
            {
                case XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA:
                    repaired |= AppendRunText(ref text, reader.Value);
                    break;
                case XmlNodeType.Element:
                    // Text holds no element: it is skipped.
                    state.ReportRepaired("element");
                    TextReadSupport.FinishChild(reader, reader.Depth);
                    break;
                default:
                    break;
            }
        }

        if (repaired)
        {
            state.ReportRepaired("text");
        }
    }

    // Appends a piece of m:t text, replacing breaks by a space and what XML 1.0 does not allow by U+FFFD. Returns whether anything was replaced.
    private static bool AppendRunText(ref RunText target, string value)
    {
        if (!value.AsSpan().ContainsAnyExceptInRange(' ', '\u2027'))
        {
            // Nearly all text of an equation.
            target.Append(value);
            return false;
        }

        var text = new StringBuilder(value.Length);
        bool repaired = false;
        int start = 0;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c is >= ' ' and < '\uD800' and not TextValidation.LineSeparator and not TextValidation.ParagraphSeparator)
            {
                continue;
            }

            string? replacement;
            int skip = 0;
            switch (c)
            {
                case '\t':
                    continue;
                case '\r' when i + 1 < value.Length && value[i + 1] == '\n':
                    replacement = " ";
                    skip = 1;
                    break;
                case '\r' or '\n' or TextValidation.LineTabulation or TextValidation.LineSeparator or TextValidation.ParagraphSeparator:
                    replacement = " ";
                    break;
                case >= '\uD800' and <= '\uDBFF' when i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]):
                    i++;
                    continue;
                case < ' ' or '\uFFFE' or '\uFFFF' or (>= '\uD800' and <= '\uDFFF'):
                    replacement = "\uFFFD";
                    break;
                default:
                    continue;
            }

            text.Append(value, start, i - start).Append(replacement);
            i += skip;
            start = i + 1;
            repaired = true;
        }

        text.Append(value, start, value.Length - start);
        target.Append(text.ToString());
        return repaired;
    }

    // The text of a run, which nearly always is one piece.
    private struct RunText
    {
        private string? _first;
        private StringBuilder? _all;

        public void Append(string value)
        {
            if (_first is null)
            {
                _first = value;
                return;
            }

            _all ??= new StringBuilder(_first);
            _ = _all.Append(value);
        }

        public override readonly string? ToString()
        {
            return _all?.ToString() ?? _first;
        }
    }
}

/// <summary>
/// Reads the values of the Office Math properties (ECMA-376-1 section 22.1.2 and 22.1.3; spec 19 section 5): the children of a property element, tokens of the
/// math enumerations, characters (<c>ST_Char</c>, SR-MTH-055), integers and manual breaks. Each reader takes the element that the reader is on and does not move.
/// </summary>
internal static class MathValueReader
{
    private const string ValueName = "val";

    /// <summary>The local name of the control properties, which every structure property element may hold.</summary>
    internal const string ControlPropertiesName = "ctrlPr";

    /// <summary>
    /// Calls <paramref name="handler"/> on each child of the property element that the reader is on that is in the math namespace, once for each local name: a second
    /// child of one name is dropped with PS1907. The handler returns <see langword="false"/> for a name it does not know; that child, and a child of another namespace, is kept
    /// verbatim on <paramref name="owner"/> with PS1901 (SR-MTH-011): at <c>BeforeChild</c> of the number of children handled in front of it when <paramref name="positional"/>
    /// (the owner is the element that the properties stand for), otherwise at <see cref="PreservedAnchor.PartLevel"/> (see <see cref="MathPreservation"/>).
    /// </summary>
    /// <param name="state">The state of the read, whose reader is on the property element.</param>
    /// <param name="handler">Reads the child that the reader is on.</param>
    /// <param name="owner">The node that keeps the unknown children.</param>
    /// <param name="positional"><see langword="true"/> when the anchor of an unknown child is the number of properties in front of it.</param>
    /// <remarks>On return the reader is on the end tag of the element, or on its start tag when it is empty.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReadPropertyChildren(MathReadState state, Func<MathReadState, bool> handler, ModelNode owner, bool positional = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(owner);
        string[]? seen = null;
        int count = 0;
        MathReader.ReadChildren(state, current =>
        {
            PptxPartReader reader = current.Reader;
            if (!MathReader.IsMathNamespace(reader.NamespaceURI))
            {
                _ = MathPreservation.KeepChild(current, owner, KeptAnchor(positional, count));
                return;
            }

            string name = reader.LocalName;
            if (seen is not null && Array.IndexOf(seen, name, 0, count) >= 0)
            {
                current.ReportRepaired("duplicate");
                return;
            }

            MathPreservation.ReportUnknownAttributes(current, allowValue: true);
            if (!handler(current))
            {
                _ = MathPreservation.KeepChild(current, owner, KeptAnchor(positional, count));
                return;
            }

            seen ??= new string[8];
            if (count == seen.Length)
            {
                Array.Resize(ref seen, count * 2);
            }

            seen[count++] = name;
        });
    }

    // Where an unknown child of a property element is kept (SR-MTH-011): in front of the property that follows it when the owner is the property element itself, otherwise at part level.
    private static PreservedAnchor KeptAnchor(bool positional, int propertiesBefore)
    {
        return positional ? PreservedAnchor.BeforeChild(propertiesBefore) : PreservedAnchor.PartLevel;
    }

    /// <summary>
    /// Reads the <c>m:val</c> of the element that the reader is on as a token of a math enumeration and gives it to <paramref name="set"/>. A token outside the
    /// schema is kept (it becomes the <c>Unknown</c> member) with PS1907; a missing or empty value declares nothing, with PS1907.
    /// </summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="state">The state of the read.</param>
    /// <param name="table">The token table of the enumeration.</param>
    /// <param name="set">Sets the property from the token.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReadToken<TEnum>(MathReadState state, MathTokenTable<TEnum> table, Action<string> set)
        where TEnum : unmanaged, Enum
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(set);
        string? token = state.Reader.GetAttribute(ValueName, MathReader.MathNamespace);
        if (token is null || token.Length == 0 || TextValueChecks.FindInvalidXmlCharacter(token) >= 0)
        {
            state.ReportRepaired(ValueName, isAttribute: true);
            return;
        }

        set(token);
        if (!table.TryParse(token, out _))
        {
            // Kept as read for the writer; the effective value is the default of the property.
            state.ReportRepaired(ValueName, isAttribute: true);
        }
    }

    /// <summary>
    /// Reads the <c>m:val</c> of the element that the reader is on as an <c>ST_SpacingRule</c>, the integers 0 to 4 (SR-MTH-025, SR-MTH-030), and gives the token of
    /// <see cref="MathTokens.SpacingRules"/> to <paramref name="set"/>. Another value is kept as read (the <c>Unknown</c> member) with PS1907; a missing or empty value
    /// declares nothing, with PS1907.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <param name="set">Sets the property from the token.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void ReadSpacingRule(MathReadState state, Action<string> set)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(set);
        string? text = state.Reader.GetAttribute(ValueName, MathReader.MathNamespace);
        if (text is null || TextValueChecks.FindInvalidXmlCharacter(text) >= 0)
        {
            state.ReportRepaired(ValueName, isAttribute: true);
            return;
        }

        ValueParseResult<long> result = OoxmlValues.ParseInteger(text, 0, 4, ParseStrictness.Strict);
        switch (result.Status)
        {
            case ValueParseStatus.Ok or ValueParseStatus.NonCanonical:
                set(result.Value.ToString(CultureInfo.InvariantCulture));
                return;
            case ValueParseStatus.Empty:
                // White space only: nothing to keep.
                state.ReportRepaired(ValueName, isAttribute: true);
                return;
            default:
                set(text);
                state.ReportRepaired(ValueName, isAttribute: true);
                return;
        }
    }

    /// <summary>
    /// Reads the <c>m:val</c> of the element that the reader is on as an <c>ST_Char</c> (SR-MTH-055): one Unicode code point, or the empty string, which declares that
    /// there is no character (SR-MTH-024). A longer value keeps its first code point with PS1907. A missing value, which the schema requires, declares nothing, with
    /// PS1907.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <param name="value">The character, the empty string, or <see langword="null"/> when nothing is declared.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is declared.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    internal static bool TryReadCharacter(MathReadState state, out string? value)
    {
        ArgumentNullException.ThrowIfNull(state);
        string? text = state.Reader.GetAttribute(ValueName, MathReader.MathNamespace);
        if (text is null)
        {
            state.ReportRepaired(ValueName, isAttribute: true);
            value = null;
            return false;
        }

        if (text.Length == 0)
        {
            value = string.Empty;
            return true;
        }

        int length = char.IsHighSurrogate(text[0]) && text.Length > 1 && char.IsLowSurrogate(text[1]) ? 2 : 1;
        string first = text.Length == length ? text : text[..length];
        if (TextValueChecks.FindInvalidXmlCharacter(first) >= 0)
        {
            state.ReportRepaired(ValueName, isAttribute: true);
            value = null;
            return false;
        }

        if (text.Length != length)
        {
            state.ReportRepaired(ValueName, isAttribute: true);
        }

        value = first;
        return true;
    }

    /// <summary>
    /// Reads the <c>m:val</c> of the element that the reader is on as an integer of the range <paramref name="minimum"/> to <paramref name="maximum"/>. A value outside
    /// the range is clamped with PS1907 (SR-MTH-056); a missing or malformed value declares nothing, with PS1907.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <param name="minimum">The smallest value.</param>
    /// <param name="maximum">The largest value.</param>
    /// <param name="value">The value, or 0 when nothing is declared.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is declared.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    internal static bool TryReadInteger(MathReadState state, int minimum, int maximum, out int value)
    {
        return TryReadInteger(state, ValueName, minimum, maximum, out value);
    }

    /// <summary>
    /// Reads the <c>m:brk</c> element that the reader is on (<c>CT_ManualBreak</c>): a break whose <c>m:alnAt</c> is 1 to 255, or absent. A value outside the range is
    /// clamped with PS1907 (SR-MTH-056); a malformed value is dropped with PS1907, leaving a break without alignment.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <returns>The break.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    internal static MathBreak ReadBreak(MathReadState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Reader.GetAttribute("alnAt", MathReader.MathNamespace) is null)
        {
            return new MathBreak(null);
        }

        // A value outside the range is clamped; the token as the file held it stays with the break for an unedited write (SR-MTH-056).
        return TryReadInteger(state, "alnAt", MathBreak.MinimumAlignAt, MathBreak.MaximumAlignAt, out int alignAt, out string? original)
            ? new MathBreak(alignAt) { OriginalAlignAtToken = original }
            : new MathBreak(null);
    }

    private static bool TryReadInteger(MathReadState state, string attribute, int minimum, int maximum, out int value)
    {
        return TryReadInteger(state, attribute, minimum, maximum, out value, out _);
    }

    private static bool TryReadInteger(MathReadState state, string attribute, int minimum, int maximum, out int value, out string? clampedToken)
    {
        clampedToken = null;
        ArgumentNullException.ThrowIfNull(state);
        string? text = state.Reader.GetAttribute(attribute, MathReader.MathNamespace);
        if (text is null)
        {
            state.ReportRepaired(attribute, isAttribute: true);
            value = 0;
            return false;
        }

        ValueParseResult<long> result = OoxmlValues.ParseInteger(text, minimum, maximum, ParseStrictness.Strict);
        switch (result.Status)
        {
            case ValueParseStatus.Ok or ValueParseStatus.NonCanonical:
                value = (int)result.Value;
                return true;
            case ValueParseStatus.Clamped:
                value = (int)result.Value;
                clampedToken = text;
                state.ReportRepaired(attribute, isAttribute: true);
                return true;
            default:
                state.ReportRepaired(attribute, isAttribute: true);
                value = 0;
                return false;
        }
    }
}
