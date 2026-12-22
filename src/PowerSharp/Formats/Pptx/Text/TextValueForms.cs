// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// The value forms of the DrawingML text mapping (spec 11 section 5.6, SR-TXT-160 to SR-TXT-162): the reading of the numeric attributes of the text elements with the clamp into
/// the range of their schema type, the original lexical value of a clamped attribute that is written back while the property is unedited, the form of a percentage in each
/// conformance class, and the DrawingML namespace of each class. The readers and writers of the text properties read and write their numeric attributes through it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Percentages (SR-TXT-160).</b> <c>ST_TextSpacingPercentOrPercentString</c>, <c>ST_TextFontScalePercentOrPercentString</c>, <c>ST_TextBulletSizePercent</c> and
/// <c>ST_Percentage</c> are read as an integer count of 1/1,000 percent (<c>92500</c>) or as a percent string in the invariant culture (<c>92.5%</c>), in either conformance class;
/// the form that is not the one of the class is noted with PS0412 by the value reader. Writers write the form of the class that <see cref="PptxXmlWriter"/> writes for: an
/// integer for Transitional and the first edition of ECMA-376, a percent string for Strict.
/// </para>
/// <para>
/// <b>Clamped values (SR-TXT-162).</b> A value outside the range of its type is clamped into the range in the model and reported with PS1103 once for each part, element and
/// attribute. When the reader names the slot of the value (<see cref="ValueSlot"/>: the model node that holds it and a name that tells the attribute apart from the other values
/// of that node), the lexical value of the file is kept beside the node, with the clamped value. A writer that names the same slot writes the lexical value back while the model
/// still holds the clamped value, which is how an unedited property is recognized; once the property holds another value, that value is written and the lexical value is not used
/// again. A percentage keeps the form of the class it is written for: a lexical value of the other form is written as the value it denotes, unclamped, in the form of the class. The
/// lexical values live as long as their node (a weak table keyed by the node), so a model built in code or copied has none.
/// </para>
/// <para>
/// <b>Strict namespace (SR-TXT-161).</b> The reader of a part presents the Strict DrawingML namespace (<c>http://purl.oclc.org/ooxml/drawingml/main</c>) as the Transitional one, so
/// the readers map both with the same code. The writers write their elements with the prefix that the root of the part declares, so a part whose root binds that prefix to
/// <see cref="DrawingMlNamespace(OoxmlConformance)"/> of the class is written in the Strict namespace when Strict conformance is requested.
/// </para>
/// </remarks>
internal static class TextValueForms
{
    // The range that the value reader is asked for when an attribute takes values beyond xsd:int.
    private const long WideRange = 1L << 40;

    // The lexical values of the clamped attributes of a node, by slot name. A table entry lives as long as its node.
    private static readonly ConditionalWeakTable<ModelNode, LexicalValues> s_lexical = new();

    /// <summary>Gets the DrawingML namespace that a part of a conformance class declares for the prefix of its text elements (SR-TXT-161).</summary>
    /// <param name="conformance">The conformance class of the write.</param>
    /// <returns>The Strict namespace for <see cref="OoxmlConformance.Strict"/>, the Transitional namespace otherwise.</returns>
    public static string DrawingMlNamespace(OoxmlConformance conformance)
    {
        return conformance == OoxmlConformance.Strict ? OoxmlNamespaces.DrawingMlStrict : PptxNames.DrawingMl;
    }

    /// <summary>Registers the DrawingML namespace of the conformance class of a write under a prefix, for the root of the part (SR-TXT-161, FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="conformance">The conformance class of the write.</param>
    /// <param name="prefix">The prefix of the text elements.</param>
    /// <returns>As <see cref="NamespaceOrder.Use"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    public static bool UseDrawingMl(NamespaceOrder namespaces, OoxmlConformance conformance, string prefix = "a")
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(prefix);
        return namespaces.Use(prefix, DrawingMlNamespace(conformance));
    }

    // ---- reading --------------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads an integer attribute and clamps it into a range, with PS1103 when it was outside; the lexical value of a clamped attribute is kept for the slot.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="min">The smallest value of the type.</param>
    /// <param name="max">The largest value of the type.</param>
    /// <param name="value">The value, clamped into the range.</param>
    /// <param name="slot">Where the value goes in the model, or <see langword="default"/> to keep no lexical value.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public static bool TryReadInteger(
        PptxReadContext context,
        PptxPartReader reader,
        PptxValueReader values,
        string attribute,
        long min,
        long max,
        out long value,
        ValueSlot slot = default,
        bool required = false)
    {
        // A range wider than the one of the attribute, so that the value reader clamps nothing that fits it (xsd:int, or more for an xsd:unsignedInt such as smtId) and
        // the clamp below reports PS1103.
        bool wide = min < int.MinValue || max > int.MaxValue;
        if (!values.TryReadInteger(attribute, wide ? -WideRange : int.MinValue, wide ? WideRange : int.MaxValue, out value, required))
        {
            return false;
        }

        value = Clamp(context, reader, attribute, value, min, max, slot);
        return true;
    }

    /// <summary>Reads a coordinate attribute (<c>ST_Coordinate32</c>) and clamps it into a range of EMU, with PS1103 when it was outside; the lexical value of a clamped attribute is kept for the slot.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="min">The smallest EMU value of the type.</param>
    /// <param name="max">The largest EMU value of the type.</param>
    /// <param name="value">The length, clamped into the range.</param>
    /// <param name="slot">Where the value goes in the model, or <see langword="default"/> to keep no lexical value.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public static bool TryReadLength(
        PptxReadContext context,
        PptxPartReader reader,
        PptxValueReader values,
        string attribute,
        long min,
        long max,
        out Length value,
        ValueSlot slot = default)
    {
        if (!values.TryReadCoordinate(attribute, CoordinateType.Coordinate32, out value))
        {
            return false;
        }

        long emu = Clamp(context, reader, attribute, value.Emu, min, max, slot);
        value = new Length(emu);
        return true;
    }

    /// <summary>
    /// Reads a percentage attribute, as an integer of 1/1,000 percent or as a percent string in either conformance class (SR-TXT-160), and clamps it into a range of units, with
    /// PS1103 when it was outside; the lexical value of a clamped attribute is kept for the slot.
    /// </summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="typeName">The name of the schema type, for the diagnostics of the value reader.</param>
    /// <param name="min">The smallest value of the type, in 1/100,000.</param>
    /// <param name="max">The largest value of the type, in 1/100,000.</param>
    /// <param name="value">The ratio, clamped into the range.</param>
    /// <param name="slot">Where the value goes in the model, or <see langword="default"/> to keep no lexical value.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public static bool TryReadPercentage(
        PptxReadContext context,
        PptxPartReader reader,
        PptxValueReader values,
        string attribute,
        string typeName,
        int min,
        int max,
        out Ratio value,
        ValueSlot slot = default,
        bool required = false)
    {
        // The widest range, so that the value reader clamps nothing and the clamp below reports PS1103.
        var any = new PptxValueReader.PercentageRange(typeName, int.MinValue, int.MaxValue);
        if (!values.TryReadPercentage(attribute, any, out value, required))
        {
            return false;
        }

        value = new Ratio((int)Clamp(context, reader, attribute, value.Units, min, max, slot));
        return true;
    }

    /// <summary>
    /// Keeps the lexical value of an attribute that a reader clamped itself, for the writer of the slot (SR-TXT-162): an attribute whose clamp has a diagnostic of its own, such
    /// as <c>lvl</c> above 8 (PS1102).
    /// </summary>
    /// <param name="slot">Where the value goes in the model.</param>
    /// <param name="token">The attribute value as written in the file.</param>
    /// <param name="original">The value that the lexical value denotes.</param>
    /// <param name="clamped">The value that the model holds.</param>
    public static void KeepOriginal(ValueSlot slot, string token, long original, long clamped)
    {
        if (slot.Node is not { } node || slot.Name is null)
        {
            return;
        }

        s_lexical.GetValue(node, static _ => new LexicalValues()).Set(slot.Name, new LexicalValue(token, original, clamped));
    }

    /// <summary>Forgets the lexical value of a slot: the reader read a value that needed no clamp.</summary>
    /// <param name="slot">The slot.</param>
    public static void Forget(ValueSlot slot)
    {
        if (slot.Node is { } node && slot.Name is not null && s_lexical.TryGetValue(node, out LexicalValues? lexical))
        {
            lexical.Remove(slot.Name);
        }
    }

    /// <summary>Gets the lexical value of a slot that holds the value the reader clamped it to, which is how an unedited property is recognized (SR-TXT-162).</summary>
    /// <param name="slot">The slot.</param>
    /// <param name="current">The value that the model holds now, in the unit of the reader (EMU, 1/100 point, 1/100,000 or the integer).</param>
    /// <param name="token">The attribute value as written in the file.</param>
    /// <param name="original">The value that the lexical value denotes.</param>
    /// <returns><see langword="true"/> when the slot has a lexical value and the model still holds its clamped value.</returns>
    public static bool TryGetOriginal(ValueSlot slot, long current, out string token, out long original)
    {
        token = string.Empty;
        original = 0;
        if (slot.Node is not { } node || slot.Name is null || !s_lexical.TryGetValue(node, out LexicalValues? lexical) || !lexical.TryGet(slot.Name, out LexicalValue kept))
        {
            return false;
        }

        if (kept.Clamped != current)
        {
            return false;
        }

        token = kept.Token;
        original = kept.Original;
        return true;
    }

    /// <summary>Gives the clone of a node the texts that the attributes of the node had in the file. The texts are shared, because only the read of a node changes them.</summary>
    /// <param name="source">The node that was read.</param>
    /// <param name="clone">Its clone.</param>
    public static void CopyOriginals(ModelNode source, ModelNode clone)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(clone);
        if (s_lexical.TryGetValue(source, out LexicalValues? lexical))
        {
            s_lexical.AddOrUpdate(clone, lexical);
        }
    }

    // ---- writing --------------------------------------------------------------------------------------------------------------------------

    /// <summary>Writes an integer attribute, or the lexical value that the reader clamped while the model holds the clamped value (SR-TXT-162).</summary>
    /// <param name="writer">The part writer, in the start tag of the element.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="value">The value of the model.</param>
    /// <param name="slot">The slot of the value, or <see langword="default"/>.</param>
    /// <param name="omitWhen">The value that is left out, or <see langword="null"/> to always write; a lexical value is written whatever the value.</param>
    public static void WriteInteger(PptxXmlWriter writer, string attribute, long value, ValueSlot slot = default, long? omitWhen = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (TryGetOriginal(slot, value, out string token, out _))
        {
            writer.WriteAttribute(attribute, token);
            return;
        }

        writer.WriteInt64(attribute, value, omitWhen);
    }

    /// <summary>Writes a coordinate attribute as integer EMU, or the lexical value that the reader clamped while the model holds the clamped value (SR-TXT-162).</summary>
    /// <param name="writer">The part writer, in the start tag of the element.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="value">The value of the model.</param>
    /// <param name="type">The simple type whose range the writer enforces.</param>
    /// <param name="slot">The slot of the value, or <see langword="default"/>.</param>
    public static void WriteLength(PptxXmlWriter writer, string attribute, Length value, CoordinateType type, ValueSlot slot = default)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (TryGetOriginal(slot, value.Emu, out string token, out _))
        {
            writer.WriteAttribute(attribute, token);
            return;
        }

        writer.WriteCoordinate(attribute, value, type);
    }

    /// <summary>
    /// Writes a percentage attribute in the form of the conformance class of the writer (SR-TXT-160): an integer of 1/1,000 percent for Transitional and the first edition, a percent
    /// string for Strict. While the model holds the value that the reader clamped, the lexical value is written instead when it has the form of the class, and the value it denotes
    /// is written in the form of the class otherwise (SR-TXT-162).
    /// </summary>
    /// <param name="writer">The part writer, in the start tag of the element.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="value">The value of the model.</param>
    /// <param name="type">The simple type whose range the writer enforces.</param>
    /// <param name="slot">The slot of the value, or <see langword="default"/>.</param>
    public static void WritePercentage(PptxXmlWriter writer, string attribute, Ratio value, PercentageType type, ValueSlot slot = default)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (TryGetOriginal(slot, value.Units, out string token, out long original))
        {
            if (IsPercentString(token) == (writer.Syntax == OoxmlValueSyntax.Strict))
            {
                writer.WriteAttribute(attribute, token);
            }
            else
            {
                // The value the file declared, unclamped, in the form of the class; ST_Percentage takes any integer.
                writer.WritePercentage(attribute, new Ratio((int)Math.Clamp(original, int.MinValue, int.MaxValue)), PercentageType.Percentage);
            }

            return;
        }

        writer.WritePercentage(attribute, value, type);
    }

    /// <summary>Tells whether a percentage is written as a percent string (<c>92.5%</c>) rather than as an integer: by its last character that is not XML white space.</summary>
    /// <param name="text">The attribute value.</param>
    /// <returns><see langword="true"/> for a percent string.</returns>
    public static bool IsPercentString(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ReadOnlySpan<char> trimmed = text.AsSpan().TrimEnd(" \t\r\n");
        return trimmed.Length > 0 && trimmed[^1] == '%';
    }

    private static long Clamp(PptxReadContext context, PptxPartReader reader, string attribute, long value, long min, long max, ValueSlot slot)
    {
        if (value < min || value > max)
        {
            TextReadSupport.ReportInvalidValue(context, reader, attribute);
            long clamped = value < min ? min : max;
            if (reader.GetAttribute(attribute) is { } token)
            {
                KeepOriginal(slot, token, value, clamped);
            }

            return clamped;
        }

        Forget(slot);
        return value;
    }

    /// <summary>
    /// Where a numeric value of a text element goes in the model, for its lexical value (SR-TXT-162): the node that holds it, and a name that tells it apart from the other values of
    /// that node, such as <c>numCol</c> or <c>lnSpc/spcPct</c>. The default slot keeps nothing.
    /// </summary>
    /// <param name="Node">The model node, or <see langword="null"/>.</param>
    /// <param name="Name">The name of the value on the node.</param>
    internal readonly record struct ValueSlot(ModelNode? Node, string? Name);

    // The lexical value of one clamped attribute: the text of the file, the value it denotes and the value the model got.
    private readonly record struct LexicalValue(string Token, long Original, long Clamped);

    // The lexical values of one node. A node is read on one thread, but a model may be written on several threads at once, so access is locked.
    private sealed class LexicalValues
    {
        private readonly Dictionary<string, LexicalValue> _values = new(StringComparer.Ordinal);

        public void Set(string name, LexicalValue value)
        {
            lock (_values)
            {
                _values[name] = value;
            }
        }

        public void Remove(string name)
        {
            lock (_values)
            {
                _ = _values.Remove(name);
            }
        }

        public bool TryGet(string name, out LexicalValue value)
        {
            lock (_values)
            {
                return _values.TryGetValue(name, out value);
            }
        }
    }
}
