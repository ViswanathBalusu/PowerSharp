// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the extended properties part <c>/docProps/app.xml</c> (<c>Properties</c> of the extended-properties namespace, ECMA-376 Part 1 section 22.2) to
/// <see cref="ExtendedProperties"/> and back (T07.17.02, SR-DOM-062, SR-DOM-063, SR-DOM-066, FR-DOM-181, FR-DOM-182).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <c>Template</c>, <c>Manager</c>, <c>Company</c>, <c>PresentationFormat</c>, <c>HyperlinkBase</c>, <c>Application</c> and <c>AppVersion</c>
/// are strings (an empty element is the empty string); <c>DocSecurity</c> and the statistics <c>Pages</c>, <c>Words</c>, <c>Characters</c>, <c>Lines</c>,
/// <c>Paragraphs</c>, <c>Slides</c>, <c>Notes</c>, <c>HiddenSlides</c>, <c>MMClips</c> and <c>CharactersWithSpaces</c> are integers (a value outside
/// the range of <c>xsd:int</c> is clamped and reported by the value reader); <c>ScaleCrop</c>, <c>LinksUpToDate</c>, <c>SharedDoc</c> and
/// <c>HyperlinksChanged</c> are Booleans; <c>TotalTime</c> is a count of minutes that becomes a <see cref="TimeSpan"/>. <c>HeadingPairs</c>
/// (<c>vt:vector</c> of <c>vt:variant</c> pairs of a <c>vt:lpstr</c> name and a <c>vt:i4</c> count) and <c>TitlesOfParts</c> (<c>vt:vector</c> of
/// <c>vt:lpstr</c>) become <see cref="ExtendedProperties.HeadingPairs"/> and <see cref="ExtendedProperties.TitlesOfParts"/>; an entry that is not of
/// that shape is skipped, because both are recomputed by a save that updates the statistics (FR-DOM-182). <c>DigSig</c> sets
/// <see cref="ExtendedProperties.HasDigitalSignature"/> and is kept as a preserved element, because the model does not interpret the signature. Text is
/// decoded with the <c>_xHHHH_</c> escapes of <c>ST_Xstring</c>, as the writer encodes it, so that a character that XML 1.0 forbids survives a round trip.
/// </para>
/// <para>
/// <b>Unknown content.</b> An element that the model does not know (<c>HLinks</c>, an element of another namespace) is kept as a preserved element at part
/// level of the <see cref="ExtendedProperties"/>, and so is every attribute of the root. A known element that occurs a second time is ignored: the first one
/// holds the value (the schema allows one).
/// </para>
/// <para>
/// <b>Writing.</b> The writer writes what the model holds and nothing else: the statistics are those the save policy put into the (copy of the) properties
/// (<c>PropertyUpdatePolicy</c>), so a policy that preserves them writes the values that were loaded. A property that is <see langword="null"/> is not
/// written. <c>TotalTime</c> is written as whole minutes, truncated (SR-DOM-066). Booleans are written as <c>true</c> and <c>false</c>. <c>DigSig</c> is
/// written only when <see cref="ExtendedProperties.HasDigitalSignature"/> is <see langword="true"/>: from the preserved element when the model has one,
/// otherwise as an empty <c>vt:blob</c>. The root declares the namespaces that the part and the preserved elements use.
/// </para>
/// </remarks>
internal static class ExtendedPropertiesMapper
{
    /// <summary>The name of the part.</summary>
    public const string DefaultPartName = "/docProps/app.xml";

    private const string RootName = "Properties";
    private const string DigSigName = "DigSig";

    private static readonly PptxAttributeOrder s_vectorOrder = new("size", "baseType");

    private static readonly HashSet<string> s_knownNames = new(StringComparer.Ordinal)
    {
        "Template", "Manager", "Company", "PresentationFormat", "HyperlinkBase", "Application", "AppVersion", "DocSecurity", "Pages", "Words",
        "Characters", "Lines", "Paragraphs", "Slides", "Notes", "HiddenSlides", "MMClips", "CharactersWithSpaces", "ScaleCrop", "LinksUpToDate",
        "SharedDoc", "HyperlinksChanged", "TotalTime", "HeadingPairs", "TitlesOfParts",
    };

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads the part into <paramref name="target"/>.</summary>
    /// <param name="context">The context of the load, which gives the scope and the value syntax.</param>
    /// <param name="reader">The reader of the part, before its first node.</param>
    /// <param name="target">The extended properties that receive the values; elements the part does not have leave the properties as they are.</param>
    /// <param name="report">The report of the load, which counts what is preserved, or <see langword="null"/>.</param>
    /// <remarks>A part whose root is not <c>Properties</c> of the extended-properties namespace is not read.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    public static void Read(PptxReadContext context, PptxPartReader reader, ExtendedProperties target, LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        var recorder = new PreservedXmlRecorder(reader, target, context.Scope, report);
        try
        {
            if (!DocPropertiesXml.MoveToRoot(reader) || !DocPropertiesXml.Is(reader, DocPropertiesXml.ExtendedNamespace, RootName))
            {
                return;
            }

            _ = recorder.RecordUnknownAttributes(static (_, _) => false);
            new PartReader(reader, new PptxValueReader(context, reader), recorder, target).ReadChildren();
        }
        finally
        {
            recorder.Complete();
        }
    }

    private sealed class PartReader
    {
        private readonly PptxPartReader _reader;
        private readonly PptxValueReader _values;
        private readonly PreservedXmlRecorder _recorder;
        private readonly ExtendedProperties _target;
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        public PartReader(PptxPartReader reader, PptxValueReader values, PreservedXmlRecorder recorder, ExtendedProperties target)
        {
            _reader = reader;
            _values = values;
            _recorder = recorder;
            _target = target;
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
                if (string.Equals(_reader.NamespaceURI, DocPropertiesXml.ExtendedNamespace, StringComparison.Ordinal))
                {
                    ReadKnown(_reader.LocalName);
                }
                else
                {
                    _ = _recorder.RecordElement(PreservedAnchor.PartLevel);
                }
            }
        }

        private void ReadKnown(string name)
        {
            switch (name)
            {
                case "Template":
                    SetString(name, static (target, value) => target.Template = value);
                    break;
                case "Manager":
                    SetString(name, static (target, value) => target.Manager = value);
                    break;
                case "Company":
                    SetString(name, static (target, value) => target.Company = value);
                    break;
                case "PresentationFormat":
                    SetString(name, static (target, value) => target.PresentationFormat = value);
                    break;
                case "HyperlinkBase":
                    SetString(name, static (target, value) => target.HyperlinkBase = value);
                    break;
                case "Application":
                    SetString(name, static (target, value) => target.Application = value);
                    break;
                case "AppVersion":
                    SetString(name, static (target, value) => target.AppVersion = value);
                    break;
                case "DocSecurity":
                    SetInt(name, int.MinValue, int.MaxValue, static (target, value) => target.DocSecurity = value);
                    break;
                case "Pages":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.Pages = value);
                    break;
                case "Words":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.Words = value);
                    break;
                case "Characters":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.Characters = value);
                    break;
                case "Lines":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.Lines = value);
                    break;
                case "Paragraphs":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.Paragraphs = value);
                    break;
                case "Slides":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.Slides = value);
                    break;
                case "Notes":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.Notes = value);
                    break;
                case "HiddenSlides":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.HiddenSlides = value);
                    break;
                case "MMClips":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.MultimediaClips = value);
                    break;
                case "CharactersWithSpaces":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.CharactersWithSpaces = value);
                    break;
                case "TotalTime":
                    SetInt(name, 0, int.MaxValue, static (target, value) => target.TotalEditingTime = TimeSpan.FromMinutes(value));
                    break;
                case "ScaleCrop":
                    SetBoolean(name, static (target, value) => target.ScaleCrop = value);
                    break;
                case "LinksUpToDate":
                    SetBoolean(name, static (target, value) => target.LinksUpToDate = value);
                    break;
                case "SharedDoc":
                    SetBoolean(name, static (target, value) => target.SharedDoc = value);
                    break;
                case "HyperlinksChanged":
                    SetBoolean(name, static (target, value) => target.HyperlinksChanged = value);
                    break;
                case "HeadingPairs":
                    ReadHeadingPairs();
                    break;
                case "TitlesOfParts":
                    ReadTitlesOfParts();
                    break;
                case DigSigName:
                    if (_seen.Add(name))
                    {
                        _target.HasDigitalSignature = true;
                        _ = _recorder.RecordElement(PreservedAnchor.PartLevel);
                    }
                    else
                    {
                        _ = DocPropertiesXml.ReadText(_reader);
                    }

                    break;
                default:
                    _ = _recorder.RecordElement(PreservedAnchor.PartLevel);
                    break;
            }
        }

        private void SetString(string name, Action<ExtendedProperties, string> set)
        {
            string text = DocPropertiesXml.ReadText(_reader);
            if (_seen.Add(name))
            {
                set(_target, OoxmlValues.DecodeXstring(text).Value);
            }
        }

        private void SetInt(string name, long min, long max, Action<ExtendedProperties, int> set)
        {
            string text = DocPropertiesXml.ReadText(_reader);
            if (_seen.Add(name) && _values.TryParseInteger(text, name, min, max, out long value))
            {
                set(_target, (int)value);
            }
        }

        private void SetBoolean(string name, Action<ExtendedProperties, bool> set)
        {
            string text = DocPropertiesXml.ReadText(_reader);
            if (_seen.Add(name) && _values.TryParseBoolean(text, name, out bool value))
            {
                set(_target, value);
            }
        }

        // HeadingPairs: vt:vector of vt:variant, which alternate a name (vt:lpstr) and a count (vt:i4).
        private void ReadHeadingPairs()
        {
            if (!_seen.Add("HeadingPairs"))
            {
                _ = DocPropertiesXml.ReadText(_reader);
                return;
            }

            var pairs = new List<HeadingPair>();
            string? name = null;
            int depth = _reader.Depth;
            if (!_reader.IsEmptyElement)
            {
                while (DocPropertiesXml.NextChild(_reader, depth))
                {
                    if (!DocPropertiesXml.Is(_reader, DocPropertiesXml.VariantTypesNamespace, "vector"))
                    {
                        _ = DocPropertiesXml.ReadText(_reader);
                        continue;
                    }

                    int vectorDepth = _reader.Depth;
                    if (_reader.IsEmptyElement)
                    {
                        continue;
                    }

                    while (DocPropertiesXml.NextChild(_reader, vectorDepth))
                    {
                        if (!DocPropertiesXml.Is(_reader, DocPropertiesXml.VariantTypesNamespace, "variant"))
                        {
                            _ = DocPropertiesXml.ReadText(_reader);
                            continue;
                        }

                        (string? text, long? number) = ReadVariant();
                        if (text is not null)
                        {
                            name = text;
                        }
                        else if (number is { } count && name is not null)
                        {
                            pairs.Add(new HeadingPair(name, (int)count));
                            name = null;
                        }
                    }
                }
            }

            _target.SetHeadingPairs(pairs);
        }

        // One vt:variant: the first child that is a string or an integer of the variant types gives the value.
        private (string? Text, long? Number) ReadVariant()
        {
            string? text = null;
            long? number = null;
            int depth = _reader.Depth;
            if (_reader.IsEmptyElement)
            {
                return (null, null);
            }

            while (DocPropertiesXml.NextChild(_reader, depth))
            {
                bool isVariantType = string.Equals(_reader.NamespaceURI, DocPropertiesXml.VariantTypesNamespace, StringComparison.Ordinal);
                string local = _reader.LocalName;
                string content = DocPropertiesXml.ReadText(_reader);
                if (!isVariantType || text is not null || number is not null)
                {
                    continue;
                }

                switch (local)
                {
                    case "lpstr" or "lpwstr" or "bstr":
                        text = OoxmlValues.DecodeXstring(content).Value;
                        break;
                    case "i4" or "int" or "i2" or "i1" or "ui1" or "ui2" or "ui4" or "uint":
                        if (_values.TryParseInteger(content, local, 0, int.MaxValue, out long value))
                        {
                            number = value;
                        }

                        break;
                    default:
                        break;
                }
            }

            return (text, number);
        }

        // TitlesOfParts: vt:vector of vt:lpstr.
        private void ReadTitlesOfParts()
        {
            if (!_seen.Add("TitlesOfParts"))
            {
                _ = DocPropertiesXml.ReadText(_reader);
                return;
            }

            var titles = new List<string>();
            int depth = _reader.Depth;
            if (!_reader.IsEmptyElement)
            {
                while (DocPropertiesXml.NextChild(_reader, depth))
                {
                    if (!DocPropertiesXml.Is(_reader, DocPropertiesXml.VariantTypesNamespace, "vector"))
                    {
                        _ = DocPropertiesXml.ReadText(_reader);
                        continue;
                    }

                    int vectorDepth = _reader.Depth;
                    if (_reader.IsEmptyElement)
                    {
                        continue;
                    }

                    while (DocPropertiesXml.NextChild(_reader, vectorDepth))
                    {
                        bool isTitle = string.Equals(_reader.NamespaceURI, DocPropertiesXml.VariantTypesNamespace, StringComparison.Ordinal)
                            && _reader.LocalName is "lpstr" or "lpwstr";
                        string text = DocPropertiesXml.ReadText(_reader);
                        if (isTitle)
                        {
                            titles.Add(OoxmlValues.DecodeXstring(text).Value);
                        }
                    }
                }
            }

            _target.SetTitlesOfParts(titles);
        }
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Writes the part.</summary>
    /// <param name="source">The extended properties, as the save policy prepared them (statistics, application version).</param>
    /// <param name="scope">The operation, which receives the diagnostics of the writer.</param>
    /// <param name="output">The stream that receives the part. The method does not close it.</param>
    /// <param name="conformance">The conformance class that the values are formatted for; Transitional, Strict or the first edition of ECMA-376.</param>
    /// <param name="partName">The part name that diagnostics name.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    public static void Write(
        ExtendedProperties source,
        OperationScope scope,
        Stream output,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        string partName = DefaultPartName)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(partName);

        bool signed = source.HasDigitalSignature == true;
        bool usesVariantTypes = source.HeadingPairs.Count > 0 || source.TitlesOfParts.Count > 0 || signed;
        var emitter = new PreservedXmlEmitter(scope, null, partName);
        var unknown = new List<PreservedPayload>();
        PreservedPayload? signature = null;
        PreservedContent? preserved = source.PreservedOrNull;
        if (preserved is not null)
        {
            foreach (PreservedPayload payload in preserved.GetOfKind(PreservedAnchorKind.PartLevel))
            {
                if (payload is not { Format: PreservedFormat.Ooxml, Kind: PreservedKind.Element, Text: not null })
                {
                    continue;
                }

                if (string.Equals(payload.NamespaceUri, DocPropertiesXml.ExtendedNamespace, StringComparison.Ordinal))
                {
                    if (string.Equals(payload.LocalName, DigSigName, StringComparison.Ordinal))
                    {
                        signature ??= payload;
                        continue;
                    }

                    if (s_knownNames.Contains(payload.LocalName))
                    {
                        continue;
                    }
                }

                unknown.Add(payload);
            }

            foreach (PreservedPayload payload in preserved.GetOfKind(PreservedAnchorKind.Attributes))
            {
                _ = emitter.Plan(payload);
            }
        }

        // What markup compatibility left out of the part stands between the elements of the model.
        PreservedPayload[] ignored = [.. ((IEnumerable<PreservedPayload>?)preserved ?? []).Where(payload => payload.Anchor.IsChildRelative && emitter.Plan(payload))];
        foreach (PreservedPayload payload in unknown)
        {
            _ = emitter.Plan(payload);
        }

        if (signed && signature is not null)
        {
            _ = emitter.Plan(signature);
        }

        var namespaces = new NamespaceOrder(string.Empty, DocPropertiesXml.ExtendedNamespace);
        if (usesVariantTypes)
        {
            _ = namespaces.Use(DocPropertiesXml.VariantTypesPrefix, DocPropertiesXml.VariantTypesNamespace);
        }

        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        emitter.StartRoot(writer, RootName, namespaces);
        if (preserved is not null)
        {
            _ = emitter.WriteAttributes(writer.Writer, source);
        }

        emitter.IsAhead = true;
        foreach (PreservedPayload payload in ignored)
        {
            _ = emitter.WritePayload(writer.Writer, payload);
        }

        emitter.IsAhead = false;
        WriteString(writer, "Template", source.Template);
        WriteInt(writer, "TotalTime", source.TotalEditingTime is { } time ? ToMinutes(time) : null);
        WriteInt(writer, "Pages", source.Pages);
        WriteInt(writer, "Words", source.Words);
        WriteInt(writer, "Characters", source.Characters);
        WriteString(writer, "Application", source.Application);
        WriteInt(writer, "DocSecurity", source.DocSecurity);
        WriteString(writer, "PresentationFormat", source.PresentationFormat);
        WriteInt(writer, "Lines", source.Lines);
        WriteInt(writer, "Paragraphs", source.Paragraphs);
        WriteInt(writer, "Slides", source.Slides);
        WriteInt(writer, "Notes", source.Notes);
        WriteInt(writer, "HiddenSlides", source.HiddenSlides);
        WriteInt(writer, "MMClips", source.MultimediaClips);
        WriteBoolean(writer, "ScaleCrop", source.ScaleCrop);
        WriteString(writer, "Manager", source.Manager);
        WriteString(writer, "Company", source.Company);
        WriteHeadingPairs(writer, source.HeadingPairs);
        WriteTitlesOfParts(writer, source.TitlesOfParts);
        WriteBoolean(writer, "LinksUpToDate", source.LinksUpToDate);
        WriteInt(writer, "CharactersWithSpaces", source.CharactersWithSpaces);
        WriteBoolean(writer, "SharedDoc", source.SharedDoc);
        WriteString(writer, "HyperlinkBase", source.HyperlinkBase);
        WriteBoolean(writer, "HyperlinksChanged", source.HyperlinksChanged);
        if (signed)
        {
            WriteSignature(writer, emitter, signature);
        }

        WriteString(writer, "AppVersion", source.AppVersion);
        foreach (PreservedPayload payload in unknown)
        {
            _ = emitter.WritePayload(writer.Writer, payload);
        }

        writer.EndElement();
        writer.Complete();
    }

    private static int ToMinutes(TimeSpan time)
    {
        long minutes = time.Ticks / TimeSpan.TicksPerMinute;
        return minutes <= 0 ? 0 : minutes >= int.MaxValue ? int.MaxValue : (int)minutes;
    }

    private static void WriteString(PptxXmlWriter writer, string name, string? value)
    {
        if (value is null)
        {
            return;
        }

        writer.StartElement(string.Empty, name);
        writer.WriteText(OoxmlValues.EncodeXstring(value));
        writer.EndElement();
    }

    private static void WriteInt(PptxXmlWriter writer, string name, int? value)
    {
        if (value is not { } number)
        {
            return;
        }

        writer.StartElement(string.Empty, name);
        writer.WriteText(number.ToString(CultureInfo.InvariantCulture));
        writer.EndElement();
    }

    private static void WriteBoolean(PptxXmlWriter writer, string name, bool? value)
    {
        if (value is not { } flag)
        {
            return;
        }

        writer.StartElement(string.Empty, name);
        writer.WriteText(flag ? "true" : "false");
        writer.EndElement();
    }

    private static void WriteHeadingPairs(PptxXmlWriter writer, IReadOnlyList<HeadingPair> pairs)
    {
        if (pairs.Count == 0)
        {
            return;
        }

        writer.StartElement(string.Empty, "HeadingPairs");
        writer.StartElement(DocPropertiesXml.VariantTypesPrefix, "vector", s_vectorOrder);
        writer.WriteInt64("size", (long)pairs.Count * 2);
        writer.WriteAttribute("baseType", "variant");
        foreach (HeadingPair pair in pairs)
        {
            writer.StartElement(DocPropertiesXml.VariantTypesPrefix, "variant");
            writer.StartElement(DocPropertiesXml.VariantTypesPrefix, "lpstr");
            writer.WriteText(OoxmlValues.EncodeXstring(pair.Name));
            writer.EndElement();
            writer.EndElement();
            writer.StartElement(DocPropertiesXml.VariantTypesPrefix, "variant");
            writer.StartElement(DocPropertiesXml.VariantTypesPrefix, "i4");
            writer.WriteText(pair.Count.ToString(CultureInfo.InvariantCulture));
            writer.EndElement();
            writer.EndElement();
        }

        writer.EndElement();
        writer.EndElement();
    }

    private static void WriteTitlesOfParts(PptxXmlWriter writer, IReadOnlyList<string> titles)
    {
        if (titles.Count == 0)
        {
            return;
        }

        writer.StartElement(string.Empty, "TitlesOfParts");
        writer.StartElement(DocPropertiesXml.VariantTypesPrefix, "vector", s_vectorOrder);
        writer.WriteInt64("size", titles.Count);
        writer.WriteAttribute("baseType", "lpstr");
        foreach (string title in titles)
        {
            writer.StartElement(DocPropertiesXml.VariantTypesPrefix, "lpstr");
            writer.WriteText(OoxmlValues.EncodeXstring(title));
            writer.EndElement();
        }

        writer.EndElement();
        writer.EndElement();
    }

    private static void WriteSignature(PptxXmlWriter writer, PreservedXmlEmitter emitter, PreservedPayload? signature)
    {
        if (signature is not null)
        {
            _ = emitter.WritePayload(writer.Writer, signature);
            return;
        }

        writer.StartElement(string.Empty, DigSigName);
        writer.StartElement(DocPropertiesXml.VariantTypesPrefix, "blob");
        writer.EndElement();
        writer.EndElement();
    }
}
