// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// What the readers of the DrawingML text properties share (spec 11 section 5, SR-TXT-001 to SR-TXT-064, SR-TXT-162): the walk over the children of an
/// element with the bookkeeping of the preservation anchors, and the helpers that read a value of a text property, clamp it into the range of its schema type and
/// report PS1103 for what had to be clamped, ignored or kept as an unknown token.
/// </summary>
/// <remarks>
/// <para>
/// <b>Anchors.</b> A text property element keeps what no mapper reads (an unknown child, the <c>a:scene3d</c> of a body, an <c>a:buBlip</c>) as raw XML at
/// <c>BeforeChild(k)</c>, where k counts the children in front of it that the reader mapped into the model, which the writer writes before it
/// (<see cref="PreservedXmlRecorder"/>). A child that the reader dropped (a duplicate choice, a value it could not read) does not count, because the writer does not write it.
/// <see cref="ChildTracker"/> keeps that count; the recorder takes it as the child-index map of the frame of the node.
/// </para>
/// <para>
/// <b>Values.</b> A value outside the range of its type is clamped into the range, with PS1103 (SR-TXT-162), by the readers of <see cref="TextValueForms"/>, which also keep its
/// lexical value; the codecs of chapter 04 are asked for the widest range of the lexical type, so that the diagnostic is the one of this chapter and not PS0411. A diagnostic is
/// reported once for a part, an element name and an attribute name (FR-DIA-042).
/// </para>
/// </remarks>
internal static class TextReadSupport
{
    /// <summary>Tells whether the reader is on a DrawingML element of a local name.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when the current node is the element.</returns>
    internal static bool IsDrawingMl(PptxPartReader reader, string localName)
    {
        return string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal) && string.Equals(reader.LocalName, localName, StringComparison.Ordinal);
    }

    /// <summary>Tells whether the reader is on an element in the DrawingML namespace.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the element is in the namespace.</returns>
    internal static bool IsDrawingMl(PptxPartReader reader)
    {
        return string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal);
    }

    /// <summary>
    /// Moves the reader to the end of the child that started at <paramref name="childDepth"/>, whatever of its content a handler left unread: on its end tag, or on its
    /// start tag when it is empty.
    /// </summary>
    /// <param name="reader">The reader, on or inside the child.</param>
    /// <param name="childDepth">The depth of the child element.</param>
    internal static void FinishChild(PptxPartReader reader, int childDepth)
    {
        _ = reader.MoveToElement();
        if (reader.Depth == childDepth && reader.NodeType == XmlNodeType.Element && reader.IsEmptyElement)
        {
            return;
        }

        while (!(reader.NodeType == XmlNodeType.EndElement && reader.Depth == childDepth))
        {
            if (!reader.Read())
            {
                return;
            }
        }
    }

    /// <summary>Keeps the child that the reader is on as raw XML, at the anchor that the frame of the recorder gives (<see cref="ChildTracker"/>), when there is a recorder.</summary>
    /// <param name="recorder">The recorder of the part, or <see langword="null"/> to drop the child.</param>
    /// <param name="reader">The reader, on the start tag of the child.</param>
    /// <param name="parent">The element that holds the child.</param>
    /// <param name="index">The position of the child among the element children of <paramref name="parent"/>.</param>
    internal static void Preserve(PreservedXmlRecorder? recorder, PptxPartReader reader, ParentElement parent, int index)
    {
        if (recorder is null)
        {
            return;
        }

        var child = new PptxUnhandledChild(PartKind.Unknown, parent.Namespace, parent.LocalName, reader.NamespaceURI, reader.LocalName, index, 0);
        recorder.OnUnhandledChild(in child, reader);
    }

    /// <summary>Reports PS1103 for an attribute of the element that the reader is on: the value was clamped, ignored or kept as an unknown token.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="attribute">The attribute name.</param>
    internal static void ReportInvalidValue(PptxReadContext context, PptxPartReader reader, string attribute)
    {
        context.Scope.Diagnostics.Report(
            DiagnosticDescriptors.InvalidDuplicateChoiceOrOut,
            reader.CurrentLocation(attribute),
            default,
            string.Concat(reader.LocalName, "@", attribute));
    }

    /// <summary>Reports PS1103 for the element that the reader is on: a duplicate choice, or an element without the content it needs.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="reason">A short text that, with the element name, de-duplicates the diagnostic.</param>
    internal static void ReportInvalidElement(PptxReadContext context, PptxPartReader reader, string reason)
    {
        context.Scope.Diagnostics.Report(
            DiagnosticDescriptors.InvalidDuplicateChoiceOrOut,
            reader.CurrentLocation(),
            default,
            string.Concat(reader.LocalName, ":", reason));
    }

    /// <summary>Reads an integer attribute and clamps it into a range, with PS1103 when it was outside; keeps no lexical value (see <see cref="TextValueForms.TryReadInteger"/>).</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="min">The smallest value of the type.</param>
    /// <param name="max">The largest value of the type.</param>
    /// <param name="value">The value, clamped into the range.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    internal static bool TryReadClampedInteger(
        PptxReadContext context, PptxPartReader reader, PptxValueReader values, string attribute, long min, long max, out long value, bool required = false)
    {
        return TextValueForms.TryReadInteger(context, reader, values, attribute, min, max, out value, required: required);
    }

    /// <summary>Reads a coordinate attribute and clamps it into a range of EMU, with PS1103 when it was outside; keeps no lexical value (see <see cref="TextValueForms.TryReadLength"/>).</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="min">The smallest EMU value of the type.</param>
    /// <param name="max">The largest EMU value of the type.</param>
    /// <param name="value">The length, clamped into the range.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    internal static bool TryReadClampedLength(PptxReadContext context, PptxPartReader reader, PptxValueReader values, string attribute, long min, long max, out Length value)
    {
        return TextValueForms.TryReadLength(context, reader, values, attribute, min, max, out value);
    }

    /// <summary>Reads a percentage attribute in either form and clamps it into a range of units, with PS1103 when it was outside; keeps no lexical value (see <see cref="TextValueForms.TryReadPercentage"/>).</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="typeName">The name of the schema type, for the diagnostics of the value reader.</param>
    /// <param name="min">The smallest value of the type, in 1/100,000.</param>
    /// <param name="max">The largest value of the type, in 1/100,000.</param>
    /// <param name="value">The ratio, clamped into the range.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    internal static bool TryReadClampedPercentage(
        PptxReadContext context, PptxPartReader reader, PptxValueReader values, string attribute, string typeName, int min, int max, out Ratio value, bool required = false)
    {
        return TextValueForms.TryReadPercentage(context, reader, values, attribute, typeName, min, max, out value, required: required);
    }

    /// <summary>
    /// Reads the token of an enumeration attribute: the text as written. An empty token is not a value (PS1103).
    /// </summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <returns>The token, or <see langword="null"/> when the attribute is missing or empty.</returns>
    internal static string? ReadToken(PptxReadContext context, PptxPartReader reader, string attribute)
    {
        string? token = reader.GetAttribute(attribute);
        if (token is null)
        {
            return null;
        }

        if (token.Length == 0 || TextValueChecks.FindInvalidXmlCharacter(token) >= 0)
        {
            ReportInvalidValue(context, reader, attribute);
            return null;
        }

        return token;
    }

    /// <summary>Reports PS1103 when a token is not one of the schema tokens of its enumeration, which is then kept as an unknown member with its token (SR-TXT-167).</summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="tokens">The token table of the enumeration.</param>
    /// <param name="token">The token.</param>
    internal static void NoteUnknownToken<TEnum>(PptxReadContext context, PptxPartReader reader, string attribute, TextEnumTokens<TEnum> tokens, string token)
        where TEnum : unmanaged, Enum
    {
        if (!tokens.IsKnown(tokens.Parse(token)))
        {
            ReportInvalidValue(context, reader, attribute);
        }
    }

    /// <summary>
    /// Reads a <c>CT_TextFont</c> (<c>a:buFont</c>, and the font elements of run properties): <c>typeface</c> (a missing one reads as empty with PS1103, SR-TXT-100),
    /// <c>panose</c> (20 hexadecimal digits, or ignored with PS1103), <c>pitchFamily</c> and <c>charset</c> (<c>xsd:byte</c>; a negative value has 256 added, SR-TXT-099).
    /// </summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the font element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <returns>The font.</returns>
    internal static TextFont ReadFont(PptxReadContext context, PptxPartReader reader, PptxValueReader values)
    {
        string? typeface = reader.GetAttribute("typeface");
        if (typeface is null)
        {
            ReportInvalidValue(context, reader, "typeface");
            typeface = string.Empty;
        }

        string? panose = reader.GetAttribute("panose");
        if (panose is not null && !IsPanose(panose))
        {
            ReportInvalidValue(context, reader, "panose");
            panose = null;
        }

        byte? pitchFamily = ReadByte(context, reader, values, "pitchFamily");
        byte? charset = ReadByte(context, reader, values, "charset");
        return new TextFont(typeface, panose, pitchFamily, charset);
    }

    // An xsd:byte of a font element. PowerPoint writes charset 134 as -122: a negative value has 256 added. A value above 255 or below -128 is ignored.
    private static byte? ReadByte(PptxReadContext context, PptxPartReader reader, PptxValueReader values, string attribute)
    {
        if (!values.TryReadInteger(attribute, int.MinValue, int.MaxValue, out long value))
        {
            return null;
        }

        if (value is >= -128 and < 0)
        {
            value += 256;
        }

        if (value is < 0 or > 255)
        {
            ReportInvalidValue(context, reader, attribute);
            return null;
        }

        return (byte)value;
    }

    private static bool IsPanose(string text)
    {
        if (text.Length != 20)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The element whose children are walked, for the anchors of what is preserved.</summary>
    /// <param name="Namespace">The namespace URI of the element.</param>
    /// <param name="LocalName">The local name of the element.</param>
    internal readonly record struct ParentElement(string Namespace, string LocalName);

    /// <summary>
    /// The positions of the children of one element that a reader mapped into the model: <see cref="Map"/> turns the position of a child among the element children into
    /// the number of mapped children in front of it, which is the <c>BeforeChild</c> anchor of what is preserved there (see the remarks of <see cref="TextReadSupport"/>).
    /// </summary>
    internal sealed class ChildTracker
    {
        private const int BitCount = 64;

        // The positions below 64 are bits, so that the few children of a run or a paragraph need no list.
        private ulong _bits;
        private List<int>? _further;

        /// <summary>Gets the map of an element without children, in front of which nothing was mapped.</summary>
        public static Func<int, int> Empty { get; } = static _ => 0;

        /// <summary>Records that the child at a position was mapped into the model. Positions arrive in ascending order.</summary>
        /// <param name="index">The position of the child among the element children.</param>
        public void Add(int index)
        {
            if (index < BitCount)
            {
                _bits |= 1UL << index;
            }
            else
            {
                (_further ??= []).Add(index);
            }
        }

        /// <summary>Gives the anchor position of a child: the number of mapped children in front of it.</summary>
        /// <param name="childIndex">The position of the child among the element children.</param>
        /// <returns>The number of mapped children at smaller positions.</returns>
        public int Map(int childIndex)
        {
            if (childIndex <= 0)
            {
                return 0;
            }

            if (childIndex < BitCount)
            {
                return BitOperations.PopCount(_bits & ((1UL << childIndex) - 1));
            }

            int further = 0;
            while (_further is not null && further < _further.Count && _further[further] < childIndex)
            {
                further++;
            }

            return BitOperations.PopCount(_bits) + further;
        }
    }
}
