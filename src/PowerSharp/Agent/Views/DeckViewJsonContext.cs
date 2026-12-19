// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The source-generated JSON contract of <see cref="DeckView"/> (spec 38 section 5.1, FR-AIX-011, NFR-AIX-003): it writes views without
/// reflection, so it is safe for NativeAOT and trimming.
/// </summary>
/// <remarks>
/// <para>
/// The root properties are camelCase in a fixed order; <see cref="DetailLevel"/> is its camelCase name. Nodes, values and objects are
/// written by the converters of this class, which the types name in their <see cref="JsonConverterAttribute"/>: a node as an object with
/// <c>ref</c> first and then its fields in node order, a token or document text as a string, a ref as its canonical string, a number in the
/// shortest round-trip form. The output has no insignificant white space, so the same view always gives the same text.
/// </para>
/// <para>
/// Views are written, never read: describing a deck is the only way to make one, so the converters reject reading. The writer allows a
/// nesting depth of <see cref="MaxDepth"/>, which covers the deepest group nesting the resource limits allow (spec 05, <c>MaxGroupDepth</c>).
/// The context is internal, like the other contracts of the library; <see cref="DeckView.ToJson"/> is its public door, and its type
/// information goes to the schema generator of the agent interface (FR-AIX-090).
/// </para>
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    MaxDepth = MaxDepth,
    Converters = [typeof(DetailLevelConverter)])]
[JsonSerializable(typeof(DeckView))]
internal sealed partial class DeckViewJsonContext : JsonSerializerContext
{
    /// <summary>The deepest JSON nesting a view may have.</summary>
    internal const int MaxDepth = 1024;

    // Letters of every script stay readable (token budgets count them, spec 38 section 5.3); controls, bidirectional formatting
    // characters (spec 38 section 5.4), supplementary-plane characters and HTML-sensitive characters are escaped.
    private static readonly JavaScriptEncoder s_encoder = CreateEncoder();

    private static readonly JsonEncodedText s_ref = JsonEncodedText.Encode("ref");

    /// <summary>Gets the encoder of the agent interface: the lint findings (<c>LintJsonContext</c>) write text with the same escaping as views.</summary>
    internal static JavaScriptEncoder Encoder => s_encoder;

    /// <summary>Creates the type information that <see cref="DeckView.ToJson"/> writes with: the generated metadata, with the view encoder.</summary>
    /// <returns>The type information.</returns>
    internal static JsonTypeInfo<DeckView> CreateOutputTypeInfo()
    {
        var options = new JsonSerializerOptions(Default.Options) { Encoder = s_encoder };
        options.MakeReadOnly();
        return (JsonTypeInfo<DeckView>)options.GetTypeInfo(typeof(DeckView));
    }

    /// <summary>Writes one value as compact JSON with the view encoder.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The JSON text.</returns>
    internal static string Write(DeckViewValue value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = s_encoder, MaxDepth = MaxDepth }))
        {
            WriteValue(writer, value);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Writes a value.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value.</param>
    internal static void WriteValue(Utf8JsonWriter writer, DeckViewValue value)
    {
        switch (value.Kind)
        {
            case DeckViewValueKind.Null:
                writer.WriteNullValue();
                break;
            case DeckViewValueKind.Boolean:
                writer.WriteBooleanValue(value.AsBoolean());
                break;
            case DeckViewValueKind.Integer:
                writer.WriteNumberValue(value.AsInteger());
                break;
            case DeckViewValueKind.Number:
                writer.WriteNumberValue(value.AsNumber());
                break;
            case DeckViewValueKind.Token:
            case DeckViewValueKind.Text:
                writer.WriteStringValue(value.AsString());
                break;
            case DeckViewValueKind.Ref:
                writer.WriteStringValue(value.AsRef().ToString());
                break;
            case DeckViewValueKind.Array:
                writer.WriteStartArray();
                foreach (DeckViewValue item in value.AsArray())
                {
                    WriteValue(writer, item);
                }

                writer.WriteEndArray();
                break;
            case DeckViewValueKind.Object:
                WriteObject(writer, value.AsObject());
                break;
            default:
                WriteNode(writer, value.AsNode());
                break;
        }
    }

    /// <summary>Writes an object with its members in order.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The object.</param>
    internal static void WriteObject(Utf8JsonWriter writer, DeckViewObject value)
    {
        writer.WriteStartObject();
        foreach (KeyValuePair<string, DeckViewValue> member in value.Members)
        {
            writer.WritePropertyName(member.Key);
            WriteValue(writer, member.Value);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes a node: <c>ref</c>, then its fields in node order.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="node">The node.</param>
    internal static void WriteNode(Utf8JsonWriter writer, DeckViewNode node)
    {
        writer.WriteStartObject();
        writer.WriteString(s_ref, node.Ref.ToString());
        foreach (KeyValuePair<DeckViewField, DeckViewValue> field in node.Fields)
        {
            writer.WritePropertyName(field.Key.EncodedName);
            WriteValue(writer, field.Value);
        }

        writer.WriteEndObject();
    }

    private static JavaScriptEncoder CreateEncoder()
    {
        var settings = new TextEncoderSettings(UnicodeRanges.All);
        settings.ForbidCharacter('\u061C');
        settings.ForbidCharacters('\u200E', '\u200F');
        settings.ForbidRange(new UnicodeRange(0x202A, 5));
        settings.ForbidRange(new UnicodeRange(0x2066, 4));
        return JavaScriptEncoder.Create(settings);
    }

    private static NotSupportedException ReadingNotSupported()
    {
        return new NotSupportedException("A DeckView is written, never read: describe the presentation to get one.");
    }

    /// <summary>Writes a <see cref="DetailLevel"/> as its camelCase name.</summary>
    internal sealed class DetailLevelConverter : JsonStringEnumConverter<DetailLevel>
    {
        /// <summary>Creates the converter.</summary>
        public DetailLevelConverter()
            : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        {
        }
    }

    /// <summary>Writes a <see cref="DeckViewNode"/>.</summary>
    internal sealed class NodeConverter : JsonConverter<DeckViewNode>
    {
        /// <inheritdoc/>
        public override DeckViewNode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw ReadingNotSupported();
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, DeckViewNode value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(value);
            WriteNode(writer, value);
        }
    }

    /// <summary>Writes a <see cref="DeckViewValue"/>.</summary>
    internal sealed class ValueConverter : JsonConverter<DeckViewValue>
    {
        /// <inheritdoc/>
        public override DeckViewValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw ReadingNotSupported();
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, DeckViewValue value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(value);
            WriteValue(writer, value);
        }
    }

    /// <summary>Writes a <see cref="DeckViewObject"/>.</summary>
    internal sealed class ObjectConverter : JsonConverter<DeckViewObject>
    {
        /// <inheritdoc/>
        public override DeckViewObject Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw ReadingNotSupported();
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, DeckViewObject value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(value);
            WriteObject(writer, value);
        }
    }
}
