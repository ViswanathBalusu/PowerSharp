// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the custom properties part <c>/docProps/custom.xml</c> (<c>Properties</c> of the custom-properties namespace, ECMA-376 Part 1 section 22.3) to
/// the <see cref="CustomPropertyCollection"/> of <see cref="DocumentProperties"/> and back (T07.17.03, SR-DOM-064, SR-DOM-065, FR-DOM-183 to FR-DOM-186,
/// FR-DOM-190).
/// </summary>
/// <remarks>
/// <para>
/// <b>Properties.</b> A <c>property</c> element has the attributes <c>fmtid</c>, <c>pid</c>, <c>name</c> and <c>linkTarget</c> and one variant element. The
/// name is the identity of the property (1 to 255 UTF-16 code units, compared ignoring case); the first property of a name is the property, and every later
/// one is kept as a preserved element at part level and reported as PS0714 (FR-DOM-190). A <c>property</c> without a usable name (missing, empty, too long)
/// is kept the same way, without a report. The <c>pid</c> is kept when it is an integer of at least 2 that no earlier property has; otherwise the property
/// takes the next free identifier (SR-DOM-064). The <c>fmtid</c> is not read; the writer always writes <c>{D5CDD505-2E9C-101B-9397-08002B2CF9AE}</c>. The
/// <c>linkTarget</c> is kept as a string and written back. Names, string values and <c>linkTarget</c> are decoded with the <c>_xHHHH_</c> escapes of
/// <c>ST_Xstring</c> and encoded again by the writer, so that a character that XML 1.0 forbids survives a round trip.
/// </para>
/// <para>
/// <b>Values (SR-DOM-065).</b> <c>vt:lpwstr</c>, <c>vt:lpstr</c> and <c>vt:bstr</c> read as <see cref="PropertyValueKind.String"/>; <c>vt:i1</c>, <c>vt:i2</c>,
/// <c>vt:i4</c> and <c>vt:int</c> as <see cref="PropertyValueKind.Int32"/>; <c>vt:i8</c> as <see cref="PropertyValueKind.Int64"/>; <c>vt:ui1</c>,
/// <c>vt:ui2</c>, <c>vt:ui4</c> and <c>vt:uint</c> as <see cref="PropertyValueKind.UInt32"/>; <c>vt:ui8</c> as <see cref="PropertyValueKind.UInt64"/>; <c>vt:r4</c>
/// as <see cref="PropertyValueKind.Single"/>; <c>vt:r8</c> as <see cref="PropertyValueKind.Double"/> (<c>INF</c>, <c>-INF</c> and <c>NaN</c> are values);
/// <c>vt:decimal</c> as <see cref="PropertyValueKind.Decimal"/> (the scale of the text is kept); <c>vt:cy</c> as <see cref="PropertyValueKind.Currency"/>
/// (an optional sign and <c>$</c>, at most four decimal places); <c>vt:bool</c> as <see cref="PropertyValueKind.Boolean"/>; <c>vt:filetime</c> and <c>vt:date</c>
/// as <see cref="PropertyValueKind.DateTime"/> (W3CDTF; a date without a time zone designator is read as UTC); <c>vt:clsid</c> as
/// <see cref="PropertyValueKind.Guid"/>; <c>vt:blob</c> and <c>vt:oblob</c> as <see cref="PropertyValueKind.Blob"/> (base64); <c>vt:error</c> as
/// <see cref="PropertyValueKind.Error"/> (<c>0x</c> and up to eight hexadecimal digits, or a decimal number). Every other variant (vectors, arrays,
/// <c>vt:null</c>, <c>vt:empty</c>, <c>vt:stream</c>, <c>vt:cf</c> and so on), a variant that is not in the variant types namespace, and a variant whose text is
/// not a value of its type or is outside its range, become <see cref="PropertyValueKind.Raw"/> with the XML of the variant element, and PS0713 is reported
/// once per file (FR-DOM-185). Of several variant elements in one <c>property</c> the first counts; a <c>property</c> without one is kept as a preserved
/// element at part level.
/// </para>
/// <para>
/// <b>Writing.</b> The writer writes each property with <c>fmtid</c>, <c>pid</c>, <c>name</c> and, when there is one, <c>linkTarget</c>, and the variant of the
/// value kind: <c>vt:lpwstr</c>, <c>vt:i4</c>, <c>vt:i8</c>, <c>vt:ui4</c>, <c>vt:ui8</c>, <c>vt:r8</c>, <c>vt:r4</c>, <c>vt:decimal</c>, <c>vt:cy</c> (four decimal places),
/// <c>vt:bool</c> (<c>true</c> or <c>false</c>), <c>vt:filetime</c> in UTC (whole seconds, with a fraction only when the value has one), <c>vt:clsid</c> (upper case,
/// with braces), <c>vt:blob</c> and <c>vt:error</c> (<c>0x</c> and eight digits), and a raw value as it is (FR-DOM-186). Preserved elements follow the
/// properties. A raw value that is not one well-formed element is an <see cref="ArgumentException"/>.
/// </para>
/// </remarks>
internal static class CustomPropertiesMapper
{
    /// <summary>The name of the part.</summary>
    public const string DefaultPartName = "/docProps/custom.xml";

    /// <summary>The <c>fmtid</c> of every custom property (SR-DOM-064).</summary>
    public const string FormatId = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}";

    private const string RootName = "Properties";
    private const string PropertyName = "property";
    private const string PropertyKeptKey = "propertyValueKept";
    private const string DuplicateKey = "customPropertyDuplicate";

    private static readonly PptxAttributeOrder s_propertyOrder = new("fmtid", "pid", "name", "linkTarget");

    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads the part into the custom properties of <paramref name="target"/>.</summary>
    /// <param name="context">The context of the load, which gives the scope and the limits.</param>
    /// <param name="reader">The reader of the part, before its first node.</param>
    /// <param name="target">The document properties whose <see cref="DocumentProperties.Custom"/> collection receives the properties; they are appended to it.</param>
    /// <param name="report">The report of the load, which counts what is preserved, or <see langword="null"/>.</param>
    /// <remarks>A part whose root is not <c>Properties</c> of the custom-properties namespace is not read.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The part has more properties than <c>MaxCustomProperties</c> allows.</exception>
    public static void Read(PptxReadContext context, PptxPartReader reader, DocumentProperties target, LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        var recorder = new PreservedXmlRecorder(reader, target, context.Scope, report);
        try
        {
            if (!DocPropertiesXml.MoveToRoot(reader) || !DocPropertiesXml.Is(reader, DocPropertiesXml.CustomNamespace, RootName))
            {
                return;
            }

            target.Custom.MaxCount = context.Scope.Limits.MaxCustomProperties;

            // What markup compatibility leaves out between the properties has the number of properties in front of it.
            using PreservedXmlRecorder.FrameScope frame = recorder.Enter(target, _ => target.Custom.Count);
            _ = recorder.RecordUnknownAttributes(static (_, _) => false);
            new PartReader(reader, recorder, target).ReadChildren();
        }
        finally
        {
            recorder.Complete();
        }
    }

    private sealed class PartReader
    {
        private readonly PptxPartReader _reader;
        private readonly PreservedXmlRecorder _recorder;
        private readonly DocumentProperties _target;
        private readonly HashSet<int> _usedPids = [];

        public PartReader(PptxPartReader reader, PreservedXmlRecorder recorder, DocumentProperties target)
        {
            _reader = reader;
            _recorder = recorder;
            _target = target;
            foreach (CustomProperty existing in target.Custom)
            {
                _ = _usedPids.Add(existing.Pid);
            }
        }

        public void ReadChildren()
        {
            int depth = _reader.Depth;
            if (_reader.IsEmptyElement)
            {
                return;
            }

            while (DocPropertiesXml.NextChild(_reader, depth))
            {
                if (DocPropertiesXml.Is(_reader, DocPropertiesXml.CustomNamespace, PropertyName))
                {
                    ReadProperty();
                }
                else
                {
                    _ = _recorder.RecordElement(PreservedAnchor.PartLevel);
                }
            }
        }

        // The reader ends on the end tag of the property, or on the property when it is empty.
        private void ReadProperty()
        {
            string? rawName = _reader.GetAttribute("name");
            string? name = rawName is null ? null : OoxmlValues.DecodeXstring(rawName).Value;
            if (name is null || name.Length == 0 || name.Length > CustomPropertyCollection.MaxNameLength)
            {
                _ = _recorder.RecordElement(PreservedAnchor.PartLevel);
                return;
            }

            if (_target.Custom.Contains(name))
            {
                _ = _recorder.RecordElement(PreservedAnchor.PartLevel);
                _reader.Report(DiagnosticDescriptors.CustomPropertyDuplicate, deduplicationKey: DuplicateKey);
                return;
            }

            int? pid = ReadPid();
            string? rawLink = _reader.GetAttribute("linkTarget");
            string? linkTarget = rawLink is null ? null : OoxmlValues.DecodeXstring(rawLink).Value;

            // The property exists once its value is known, so what is kept of it goes to a node of its own first.
            var kept = new KeptContent();
            using PreservedXmlRecorder.FrameScope frame = _recorder.Enter(kept);
            _ = _recorder.RecordUnknownAttributes((ns, local) => ns.Length == 0 && (local is "name" or "pid" or "linkTarget" || (local == "fmtid" && HasUsualFormat())));

            int depth = _reader.Depth;
            PropertyValue? value = null;
            if (!_reader.IsEmptyElement)
            {
                bool onNextNode = false;
                while (onNextNode || _reader.Read())
                {
                    onNextNode = false;
                    if (_reader.NodeType == XmlNodeType.EndElement && _reader.Depth == depth)
                    {
                        break;
                    }

                    if (_reader.NodeType != XmlNodeType.Element || _reader.Depth != depth + 1)
                    {
                        continue;
                    }

                    if (value is null)
                    {
                        value = ReadVariant(out onNextNode);
                    }
                    else
                    {
                        // A second variant is not allowed; the first one is the value. Skip moves to the node after the element.
                        _reader.Skip();
                        onNextNode = true;
                    }
                }
            }

            if (value is null)
            {
                // No variant: nothing to model. The property is kept as it can be rebuilt from its attributes.
                KeepEmptyProperty(rawName, pid, rawLink);
                return;
            }

            CustomProperty added = _target.Custom.AddLoaded(name, value.Value, pid, linkTarget);
            _ = _usedPids.Add(added.Pid);
            foreach (PreservedPayload payload in (IEnumerable<PreservedPayload>?)kept.PreservedOrNull ?? [])
            {
                added.Preserved.Add(payload);
            }
        }

        private bool HasUsualFormat()
        {
            return Guid.TryParse(_reader.Value, out Guid format) && format == Guid.Parse(FormatId);
        }

        private int? ReadPid()
        {
            string? text = _reader.GetAttribute("pid");
            if (text is null)
            {
                return null;
            }

            ValueParseResult<long> parsed = OoxmlValues.ParseInteger(text, 2, int.MaxValue, ParseStrictness.Strict);
            return parsed.Status == ValueParseStatus.Ok && _usedPids.Add((int)parsed.Value) ? (int)parsed.Value : null;
        }

        private void KeepEmptyProperty(string? name, int? pid, string? linkTarget)
        {
            string xml = "<property xmlns=\"" + DocPropertiesXml.CustomNamespace + "\" fmtid=\"" + FormatId + "\""
                + (pid is { } number ? " pid=\"" + number.ToString(CultureInfo.InvariantCulture) + "\"" : string.Empty)
                + (name is null ? string.Empty : " name=\"" + EscapeAttribute(name) + "\"")
                + (linkTarget is null ? string.Empty : " linkTarget=\"" + EscapeAttribute(linkTarget) + "\"")
                + "/>";
            _target.Preserved.Add(PreservedPayload.CreateXml(
                PreservedFormat.Ooxml,
                PreservedKind.Element,
                PreservedAnchor.PartLevel,
                DocPropertiesXml.CustomNamespace,
                PropertyName,
                xml));
        }

        // The reader is on the variant element. onNextNode tells that it ended on the node after the element (Raw) and not on its end tag.
        private PropertyValue ReadVariant(out bool onNextNode)
        {
            onNextNode = false;
            if (string.Equals(_reader.NamespaceURI, DocPropertiesXml.VariantTypesNamespace, StringComparison.Ordinal) && IsSimple(_reader.LocalName))
            {
                string local = _reader.LocalName;
                string text = DocPropertiesXml.ReadText(_reader);
                if (TryConvert(local, text, out PropertyValue value))
                {
                    return value;
                }

                ReportKept();
                return PropertyValue.FromRaw(RawElement(local, text));
            }

            ReportKept();
            string xml = _reader.ReadOuterXml();
            onNextNode = true;
            return PropertyValue.FromRaw(xml);
        }

        private void ReportKept()
        {
            _reader.Report(DiagnosticDescriptors.PropertyValueKept, deduplicationKey: PropertyKeptKey);
        }
    }

    // Holds the unknown content of a property while it is read.
    private sealed class KeptContent : ModelNode
    {
    }

    private static bool IsSimple(string local)
    {
        return local is "lpwstr" or "lpstr" or "bstr" or "i1" or "i2" or "i4" or "int" or "i8" or "ui1" or "ui2" or "ui4" or "uint" or "ui8"
            or "r4" or "r8" or "decimal" or "cy" or "bool" or "filetime" or "date" or "clsid" or "blob" or "oblob" or "error";
    }

    private static string RawElement(string local, string text)
    {
        string open = "<vt:" + local + " xmlns:vt=\"" + DocPropertiesXml.VariantTypesNamespace + "\"";
        return text.Length == 0 ? open + "/>" : open + ">" + EscapeText(text) + "</vt:" + local + ">";
    }

    private static string EscapeText(string text)
    {
        return text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    }

    private static string EscapeAttribute(string text)
    {
        return EscapeText(text).Replace("\"", "&quot;", StringComparison.Ordinal);
    }

    // Converts the text of a simple variant. False when the text is not a value of the type or is outside its range.
    private static bool TryConvert(string local, string text, out PropertyValue value)
    {
        value = default;
        ReadOnlySpan<char> trimmed = text.AsSpan().Trim(" \t\r\n");
        switch (local)
        {
            case "lpwstr" or "lpstr" or "bstr":
                value = PropertyValue.From(OoxmlValues.DecodeXstring(text).Value);
                return true;
            case "i1":
                return TryInteger(trimmed, sbyte.MinValue, sbyte.MaxValue, out long i1) && Set(PropertyValue.From((int)i1), out value);
            case "i2":
                return TryInteger(trimmed, short.MinValue, short.MaxValue, out long i2) && Set(PropertyValue.From((int)i2), out value);
            case "i4" or "int":
                return TryInteger(trimmed, int.MinValue, int.MaxValue, out long i4) && Set(PropertyValue.From((int)i4), out value);
            case "i8":
                return TryInteger(trimmed, long.MinValue, long.MaxValue, out long i8) && Set(PropertyValue.From(i8), out value);
            case "ui1":
                return TryInteger(trimmed, 0, byte.MaxValue, out long u1) && Set(PropertyValue.From((uint)u1), out value);
            case "ui2":
                return TryInteger(trimmed, 0, ushort.MaxValue, out long u2) && Set(PropertyValue.From((uint)u2), out value);
            case "ui4" or "uint":
                return TryInteger(trimmed, 0, uint.MaxValue, out long u4) && Set(PropertyValue.From((uint)u4), out value);
            case "ui8":
                return ulong.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out ulong u8) && Set(PropertyValue.From(u8), out value);
            case "r4":
                return TryDouble(trimmed, out double single) && TrySingle(trimmed, single, out float f) && Set(PropertyValue.From(f), out value);
            case "r8":
                return TryDouble(trimmed, out double d) && Set(PropertyValue.From(d), out value);
            case "decimal":
                return TryDecimal(trimmed, out decimal m) && Set(PropertyValue.From(m), out value);
            case "cy":
                return TryCurrency(trimmed, out value);
            case "bool":
                ValueParseResult<bool> flag = OoxmlValues.ParseBoolean(trimmed);
                return flag.Status == ValueParseStatus.Ok && Set(PropertyValue.From(flag.Value), out value);
            case "filetime" or "date":
                ValueParseResult<W3cDateTime> date = OoxmlValues.ParseW3cDateTime(trimmed);
                return date.Status is ValueParseStatus.Ok or ValueParseStatus.Rounded && Set(PropertyValue.From(date.Value.Value), out value);
            case "clsid":
                ValueParseResult<Guid> guid = OoxmlValues.ParseGuid(trimmed);
                return guid.Status is ValueParseStatus.Ok or ValueParseStatus.NonCanonical && Set(PropertyValue.From(guid.Value), out value);
            case "blob" or "oblob":
                return TryBlob(text, out value);
            case "error":
                return TryError(trimmed, out value);
            default:
                return false;
        }
    }

    private static bool Set(PropertyValue source, out PropertyValue value)
    {
        value = source;
        return true;
    }

    private static bool TryInteger(ReadOnlySpan<char> text, long min, long max, out long value)
    {
        ValueParseResult<long> parsed = OoxmlValues.ParseInteger(text, min, max, ParseStrictness.Strict);
        value = parsed.Value;
        return parsed.Status == ValueParseStatus.Ok;
    }

    private static bool TryDouble(ReadOnlySpan<char> text, out double value)
    {
        ValueParseResult<double> parsed = OoxmlValues.ParseDouble(text);
        value = parsed.Value;
        return parsed.Status == ValueParseStatus.Ok;
    }

    // The single is parsed from the text, not rounded from the double, so that the value is the correctly rounded binary32 one.
    private static bool TrySingle(ReadOnlySpan<char> text, double asDouble, out float value)
    {
        if (double.IsNaN(asDouble) || double.IsInfinity(asDouble))
        {
            value = (float)asDouble;
            return true;
        }

        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return false;
        }

        return !float.IsInfinity(value);
    }

    private static bool TryDecimal(ReadOnlySpan<char> text, out decimal value)
    {
        value = 0m;
        ValueParseResult<decimal> parsed = OoxmlValues.ParseDecimal(text);
        if (parsed.Status != ValueParseStatus.Ok)
        {
            return false;
        }

        // The codec checks the text and gives the value; the runtime parser keeps the scale of the text (2.50 stays 2.50).
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryCurrency(ReadOnlySpan<char> text, out PropertyValue value)
    {
        value = default;
        bool negative = false;
        if (text.Length > 0 && text[0] is '-' or '+')
        {
            negative = text[0] == '-';
            text = text.Slice(1);
        }

        if (text.Length > 0 && text[0] == '$')
        {
            text = text.Slice(1);
        }

        if (!TryDecimal(text, out decimal amount) || text.Length > 0 && text[0] is '-' or '+')
        {
            return false;
        }

        try
        {
            value = PropertyValue.FromCurrency(negative ? -amount : amount);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static bool TryBlob(string text, out PropertyValue value)
    {
        value = default;
        byte[] buffer = new byte[(text.Length / 4 * 3) + 3];
        if (!Convert.TryFromBase64String(text, buffer, out int written))
        {
            return false;
        }

        value = PropertyValue.From(new ReadOnlyMemory<byte>(buffer, 0, written));
        return true;
    }

    private static bool TryError(ReadOnlySpan<char> text, out PropertyValue value)
    {
        value = default;
        uint code;
        if (text.Length > 2 && text[0] == '0' && text[1] is 'x' or 'X')
        {
            if (text.Length > 10 || !uint.TryParse(text.Slice(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code))
            {
                return false;
            }
        }
        else if (!uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out code))
        {
            return false;
        }

        value = PropertyValue.FromError(code);
        return true;
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Writes the part.</summary>
    /// <param name="source">The document properties; their custom properties and the preserved content of the node are written.</param>
    /// <param name="scope">The operation, which receives the diagnostics of the writer.</param>
    /// <param name="output">The stream that receives the part. The method does not close it.</param>
    /// <param name="conformance">The conformance class that the values are formatted for; Transitional, Strict or the first edition of ECMA-376.</param>
    /// <param name="partName">The part name that diagnostics name.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written, or a raw value is not one well-formed element.</exception>
    public static void Write(
        DocumentProperties source,
        OperationScope scope,
        Stream output,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        string partName = DefaultPartName)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(partName);

        var emitter = new PreservedXmlEmitter(scope, null, partName);
        var kept = new List<PreservedPayload>();
        PreservedContent? preserved = source.PreservedOrNull;
        if (preserved is not null)
        {
            foreach (PreservedPayload payload in preserved.GetOfKind(PreservedAnchorKind.Attributes))
            {
                _ = emitter.Plan(payload);
            }

            foreach (PreservedPayload payload in preserved.Where(static payload => payload.Anchor.IsChildRelative))
            {
                _ = emitter.Plan(payload);
            }

            foreach (PreservedPayload payload in preserved.GetOfKind(PreservedAnchorKind.PartLevel))
            {
                if (payload is { Format: PreservedFormat.Ooxml, Kind: PreservedKind.Element, Text: not null } && emitter.Plan(payload))
                {
                    kept.Add(payload);
                }
            }
        }

        foreach (CustomProperty property in source.Custom)
        {
            if (property.PreservedOrNull is not null)
            {
                _ = emitter.Plan(property);
            }
        }

        var namespaces = new NamespaceOrder(string.Empty, DocPropertiesXml.CustomNamespace);
        if (source.Custom.Count > 0)
        {
            _ = namespaces.Use(DocPropertiesXml.VariantTypesPrefix, DocPropertiesXml.VariantTypesNamespace);
        }

        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        emitter.StartRoot(writer, RootName, namespaces);
        if (preserved is not null)
        {
            _ = emitter.WriteAttributes(writer.Writer, source);
        }

        for (int i = 0; i < source.Custom.Count; i++)
        {
            if (preserved is not null)
            {
                _ = emitter.WriteGap(writer.Writer, source, i);
            }

            WriteProperty(writer, source.Custom[i], emitter);
        }

        if (preserved is not null)
        {
            _ = emitter.WriteGapsFrom(writer.Writer, source, source.Custom.Count);
        }

        foreach (PreservedPayload payload in kept)
        {
            _ = emitter.WritePayload(writer.Writer, payload);
        }

        writer.EndElement();
        writer.Complete();
    }

    private static void WriteProperty(PptxXmlWriter writer, CustomProperty property, PreservedXmlEmitter emitter)
    {
        PropertyValue value = property.Value;
        string? raw = null;
        if (value.Kind == PropertyValueKind.Raw && value.TryGetRaw(out raw))
        {
            CheckRaw(property.Name, raw);
        }

        writer.StartElement(string.Empty, PropertyName, s_propertyOrder);
        PreservedContent? preserved = property.PreservedOrNull;
        if (preserved?.Any(static payload => payload.Kind == PreservedKind.Attribute && payload.NamespaceUri is null && payload.LocalName == "fmtid") != true)
        {
            writer.WriteAttribute("fmtid", FormatId);
        }

        writer.WriteInt32("pid", property.Pid);
        writer.WriteAttribute("name", OoxmlValues.EncodeXstring(property.Name));
        if (property.LinkTarget is { } link)
        {
            writer.WriteAttribute("linkTarget", OoxmlValues.EncodeXstring(link));
        }

        if (preserved is not null)
        {
            // The value is the only known child, and the content that markup compatibility left out goes to its place around or in it.
            _ = emitter.WriteAttributes(writer.Writer, property);
            emitter.IsAhead = true;
            _ = emitter.WriteGapsFrom(writer.Writer, property, 0);
            emitter.IsAhead = false;
        }

        if (raw is not null)
        {
            writer.Writer.WriteRaw(raw);
        }
        else
        {
            WriteValue(writer, value);
        }

        writer.EndElement();
    }

    private static void WriteValue(PptxXmlWriter writer, PropertyValue value)
    {
        string local;
        string text;
        switch (value.Kind)
        {
            case PropertyValueKind.String:
                _ = value.TryGet(out string? s);
                local = "lpwstr";
                text = OoxmlValues.EncodeXstring(s ?? string.Empty);
                break;
            case PropertyValueKind.Int32:
                _ = value.TryGet(out int i4);
                local = "i4";
                text = i4.ToString(CultureInfo.InvariantCulture);
                break;
            case PropertyValueKind.Int64:
                _ = value.TryGet(out long i8);
                local = "i8";
                text = i8.ToString(CultureInfo.InvariantCulture);
                break;
            case PropertyValueKind.UInt32:
                _ = value.TryGet(out uint u4);
                local = "ui4";
                text = u4.ToString(CultureInfo.InvariantCulture);
                break;
            case PropertyValueKind.UInt64:
                _ = value.TryGet(out ulong u8);
                local = "ui8";
                text = u8.ToString(CultureInfo.InvariantCulture);
                break;
            case PropertyValueKind.Double:
                _ = value.TryGet(out double r8);
                local = "r8";
                text = FormatDouble(r8);
                break;
            case PropertyValueKind.Single:
                _ = value.TryGet(out float r4);
                local = "r4";
                text = FormatSingle(r4);
                break;
            case PropertyValueKind.Decimal:
                _ = value.TryGet(out decimal m);
                local = "decimal";
                text = m.ToString(CultureInfo.InvariantCulture);
                break;
            case PropertyValueKind.Currency:
                _ = value.TryGetCurrency(out decimal cy);
                local = "cy";
                text = cy.ToString("0.0000", CultureInfo.InvariantCulture);
                break;
            case PropertyValueKind.Boolean:
                _ = value.TryGet(out bool flag);
                local = "bool";
                text = flag ? "true" : "false";
                break;
            case PropertyValueKind.DateTime:
                _ = value.TryGet(out DateTimeOffset date);
                local = "filetime";
                text = FormatDate(date);
                break;
            case PropertyValueKind.Guid:
                _ = value.TryGet(out Guid guid);
                local = "clsid";
                text = FormatGuid(guid);
                break;
            case PropertyValueKind.Blob:
                _ = value.TryGet(out ReadOnlyMemory<byte> bytes);
                local = "blob";
                text = Convert.ToBase64String(bytes.Span);
                break;
            case PropertyValueKind.Error:
                _ = value.TryGetError(out uint code);
                local = "error";
                text = "0x" + code.ToString("X8", CultureInfo.InvariantCulture);
                break;
            default:
                throw new ArgumentException("The property value has a kind that the part cannot write: " + value.Kind.ToString() + ".", nameof(value));
        }

        writer.StartElement(DocPropertiesXml.VariantTypesPrefix, local);
        writer.WriteText(text);
        writer.EndElement();
    }

    private static string FormatDouble(double value)
    {
        return double.IsNaN(value) ? "NaN"
            : double.IsPositiveInfinity(value) ? "INF"
            : double.IsNegativeInfinity(value) ? "-INF"
            : value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static string FormatSingle(float value)
    {
        return float.IsNaN(value) ? "NaN"
            : float.IsPositiveInfinity(value) ? "INF"
            : float.IsNegativeInfinity(value) ? "-INF"
            : value.ToString("R", CultureInfo.InvariantCulture);
    }

    // UTC, whole seconds when the value has no fraction (FR-DOM-186); a value with a fraction keeps it, as few digits as it needs.
    private static string FormatDate(DateTimeOffset value)
    {
        DateTimeOffset utc = value.ToUniversalTime();
        if (utc.Ticks % TimeSpan.TicksPerSecond == 0)
        {
            return W3cDateTime.FromUtc(utc).ToString();
        }

        return new W3cDateTime(utc, W3cPrecision.FractionalSeconds, true) { IsZulu = true }.ToString();
    }

    private static string FormatGuid(Guid value)
    {
        Span<char> buffer = stackalloc char[40];
        _ = OoxmlValues.TryFormatGuid(value, buffer, out int written);
        return new string(buffer.Slice(0, written));
    }

    // A raw value is written as it is, so it must be exactly one well-formed element, or the part would be damaged.
    private static void CheckRaw(string name, string xml)
    {
        int elements = 0;
        try
        {
            using var text = new StringReader(xml);
            using var reader = XmlReader.Create(text, s_rawSettings);
            int depth = 0;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (depth == 0)
                    {
                        elements++;
                    }

                    if (!reader.IsEmptyElement)
                    {
                        depth++;
                    }
                }
                else if (reader.NodeType == XmlNodeType.EndElement)
                {
                    depth--;
                }
                else if (depth == 0 && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.EntityReference)
                {
                    elements += 2;
                }
            }
        }
        catch (XmlException exception)
        {
            throw new ArgumentException("The raw value of the custom property '" + name + "' is not well-formed XML: " + exception.Message, nameof(xml), exception);
        }

        if (elements != 1)
        {
            throw new ArgumentException("The raw value of the custom property '" + name + "' must be exactly one element.", nameof(xml));
        }
    }
}
