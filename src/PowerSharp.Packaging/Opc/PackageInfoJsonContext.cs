// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The source-generated JSON contract of <see cref="PackageInfo"/> (spec 06 FR-PKG-460): it writes the result of <see cref="PackageInspector"/>
/// without reflection, so it is safe for NativeAOT and trimming. It is what the <c>inspect</c> command of the CLI and the agent tools print.
/// </summary>
/// <remarks>
/// <para>
/// Property names are camelCase and appear in the declaration order of the members. Every enumeration is written as its member name, as the
/// spec writes them (<c>"Pptx"</c>, <c>"Transitional"</c>), and an undefined value is an error. A member that is <see langword="null"/> is
/// written as JSON <c>null</c>, so every object has all its keys, except the <c>location</c> of a diagnostic, which has only the members that
/// are known. The output has no insignificant white space, and the same information always gives the same text.
/// </para>
/// <para>
/// A diagnostic is written as <c>{"code","severity","category","message","location","elementRef","occurrences","arguments"}</c>, with the
/// arguments as an object in template order. The contract is for writing: a diagnostic cannot be read back, so reading JSON into a <see cref="PackageInfo"/> is not supported.
/// The context is internal, like the other contracts of the library; <see cref="PackageInfo.ToJson"/> is its public door, and its type
/// information (<c>PackageInfoJsonContext.Default.PackageInfo</c>) goes to a schema generator unchanged.
/// </para>
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    Converters =
    [
        typeof(JsonStringEnumConverter<DetectedFormat>),
        typeof(JsonStringEnumConverter<ContainerKind>),
        typeof(JsonStringEnumConverter<DetectionConfidence>),
        typeof(JsonStringEnumConverter<PackageFormat>),
        typeof(JsonStringEnumConverter<ConformanceClass>),
        typeof(JsonStringEnumConverter<PackageCompressionMethod>),
        typeof(PackageInfoJsonContext.DiagnosticConverter),
    ])]
[JsonSerializable(typeof(PackageInfo))]
internal sealed partial class PackageInfoJsonContext : JsonSerializerContext
{
    /// <summary>Writes a <see cref="Diagnostic"/> as the object that the remarks of the context describe.</summary>
    internal sealed class DiagnosticConverter : JsonConverter<Diagnostic>
    {
        /// <inheritdoc/>
        public override Diagnostic Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotSupportedException("The JSON contract of PackageInfo only writes.");
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, Diagnostic value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteString("code", value.Code.Value);
            writer.WriteString("severity", value.Severity.ToString());
            writer.WriteString("category", value.Category.ToString());
            writer.WriteString("message", value.Message);
            if (value.Location is null)
            {
                writer.WriteNull("location");
            }
            else
            {
                writer.WritePropertyName("location");
                WriteLocation(writer, value.Location);
            }

            writer.WriteString("elementRef", value.ElementRef);
            writer.WriteNumber("occurrences", value.Occurrences);
            writer.WriteStartObject("arguments");
            foreach (System.Collections.Generic.KeyValuePair<string, string> argument in value.Arguments)
            {
                writer.WriteString(argument.Key, argument.Value);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        private static void WriteLocation(Utf8JsonWriter writer, DiagnosticLocation location)
        {
            writer.WriteStartObject();
            if (location.PartName is not null)
            {
                writer.WriteString("partName", location.PartName);
            }

            if (location.ByteOffset is long byteOffset)
            {
                writer.WriteNumber("byteOffset", byteOffset);
            }

            if (location.Line is int line)
            {
                writer.WriteNumber("line", line);
            }

            if (location.Column is int column)
            {
                writer.WriteNumber("column", column);
            }

            if (location.XmlPath is not null)
            {
                writer.WriteString("xmlPath", location.XmlPath);
            }

            if (location.RecordPath is not null)
            {
                writer.WriteString("recordPath", location.RecordPath);
            }

            if (location.SlideIndex is int slideIndex)
            {
                writer.WriteNumber("slideIndex", slideIndex);
            }

            if (location.PageIndex is int pageIndex)
            {
                writer.WriteNumber("pageIndex", pageIndex);
            }

            writer.WriteEndObject();
        }
    }
}
