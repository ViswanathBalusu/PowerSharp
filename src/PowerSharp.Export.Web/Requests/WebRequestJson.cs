// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web.Requests;

/// <summary>What the read-only requests of spec 30 section 12.2 share: finding the target, and the JSON of results and errors.</summary>
internal static class WebRequestJson
{
    /// <summary>Finds what a ref leads to, or says why it leads nowhere.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="target">The ref, with the aliases of requests.</param>
    /// <param name="pointer">The place of the ref in the request.</param>
    /// <param name="errors">Gets the error.</param>
    /// <param name="reference">The ref without aliases.</param>
    /// <param name="node">What it leads to.</param>
    public static bool TryResolve(
        Presentation presentation, string target, string pointer, ICollection<OpError> errors, [NotNullWhen(true)] out ElementRef? reference, [NotNullWhen(true)] out object? node)
    {
        RefAliasResult found = RefAliases.Normalize(presentation, target);
        reference = found.Ref;
        node = null;
        RefError? problem = found.Error;
        if (reference is not null && RefResolver.Default.TryResolve(presentation, reference, out node, out problem))
        {
            return true;
        }

        errors.Add(problem is null
            ? ExportRequestJson.Error(PsaCodes.SchemaViolation, pointer, found.Message ?? "It is not a ref.", ["a ref such as slide:256/shape:4"], MessageText.Sanitize(target), "Copy the ref from the deck view.")
            : ExportRequestJson.Error(
                PsaCodes.UnknownTarget, pointer, problem.Message, problem.ClosestNames, hint: "The nearest element that exists is " + problem.NearestAncestor + ". Read its deck view for the refs inside of it.", target: problem.Ref.ToString()));
        return false;
    }

    /// <summary>Writes an error as the only member of an object, as the errors of <c>exportPresentation</c> are.</summary>
    public static JsonElement Write(OpError error)
    {
        return Write(writer =>
        {
            writer.WriteStartObject("error");
            writer.WriteString("code", error.Code);
            writer.WriteString("jsonPointer", error.JsonPointer);
            writer.WriteString("message", error.Message);
            Optional(writer, "target", error.Target);
            if (error.Expected.Count > 0)
            {
                writer.WriteStartArray("expected");
                foreach (string item in error.Expected)
                {
                    writer.WriteStringValue(item);
                }

                writer.WriteEndArray();
            }

            Optional(writer, "found", error.Found);
            Optional(writer, "hint", error.Hint);
            writer.WriteEndObject();
        });
    }

    /// <summary>Writes an object.</summary>
    public static JsonElement Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    private static void Optional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }
}

/// <summary>The metadata of the read-only requests.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(ConvertTextToHtmlParameters))]
[JsonSerializable(typeof(RenderAnimationFramesParameters))]
internal sealed partial class WebRequestJsonContext : JsonSerializerContext;
