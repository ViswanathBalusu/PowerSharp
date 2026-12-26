// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Media;

internal sealed class MediaOperationModule : IOperationModule
{
    private MediaOperationModule()
    {
    }

    internal static MediaOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new MediaOperationModule());

    public string Name => "PowerSharp.Media";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<AddMediaOperation>(
            "addMedia", "Media", OperationFlags.None, MediaOperationJsonContext.Default.AddMediaOperation,
            static () => Schema("addMedia"), AddMediaOperations.Validate, AddMediaOperations.Apply),
        new OperationDescriptor<ReplaceMediaOperation>(
            "replaceMedia", "Media", OperationFlags.Destructive, MediaOperationJsonContext.Default.ReplaceMediaOperation,
            static () => Schema("replaceMedia"), ReplaceMediaOperations.Validate, ReplaceMediaOperations.Apply),
        new OperationDescriptor<SetPosterFrameOperation>(
            "setPosterFrame", "Media", OperationFlags.Idempotent, MediaOperationJsonContext.Default.SetPosterFrameOperation,
            static () => Schema("setPosterFrame"), SetPosterFrameOperations.Validate, SetPosterFrameOperations.Apply),
        new OperationDescriptor<SetMediaPlaybackOperation>(
            "setMediaPlayback", "Media", OperationFlags.Idempotent, MediaOperationJsonContext.Default.SetMediaPlaybackOperation,
            static () => Schema("setMediaPlayback"), SetMediaPlaybackOperations.Validate, SetMediaPlaybackOperations.Apply),
        new OperationDescriptor<SetMediaTrimOperation>(
            "setMediaTrim", "Media", OperationFlags.Idempotent, MediaOperationJsonContext.Default.SetMediaTrimOperation,
            static () => Schema("setMediaTrim"), SetMediaTrimOperations.Validate, SetMediaTrimOperations.Apply),
        new OperationDescriptor<SetMediaBookmarksOperation>(
            "setMediaBookmarks", "Media", OperationFlags.Idempotent, MediaOperationJsonContext.Default.SetMediaBookmarksOperation,
            static () => Schema("setMediaBookmarks"), SetMediaBookmarksOperations.Validate, SetMediaBookmarksOperations.Apply),
        new OperationDescriptor<AddCaptionsOperation>(
            "addCaptions", "Media", OperationFlags.None, MediaOperationJsonContext.Default.AddCaptionsOperation,
            static () => Schema("addCaptions"), AddCaptionsOperations.Validate, AddCaptionsOperations.Apply),
        new OperationDescriptor<RemoveCaptionsOperation>(
            "removeCaptions", "Media", OperationFlags.Destructive, MediaOperationJsonContext.Default.RemoveCaptionsOperation,
            static () => Schema("removeCaptions"), RemoveCaptionsOperations.Validate, RemoveCaptionsOperations.Apply),
        new OperationDescriptor<GenerateCaptionsOperation>(
            "generateCaptions", "Media", OperationFlags.None, MediaOperationJsonContext.Default.GenerateCaptionsOperation,
            static () => Schema("generateCaptions"), GenerateCaptionsOperations.Validate, GenerateCaptionsOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddMediaOperation))]
[JsonSerializable(typeof(ReplaceMediaOperation))]
[JsonSerializable(typeof(SetPosterFrameOperation))]
[JsonSerializable(typeof(SetMediaPlaybackOperation))]
[JsonSerializable(typeof(SetMediaTrimOperation))]
[JsonSerializable(typeof(SetMediaBookmarksOperation))]
[JsonSerializable(typeof(AddCaptionsOperation))]
[JsonSerializable(typeof(RemoveCaptionsOperation))]
[JsonSerializable(typeof(GenerateCaptionsOperation))]
internal sealed partial class MediaOperationJsonContext : JsonSerializerContext;

internal static class MediaSchemaConstraints
{
    private const string Time = """{ "minimum": 0, "description": "Milliseconds." }""";

    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new("mediaVolume", typeof(MediaVolumeJson), """{ "description": "0 to 1, or mute, low, medium or loud.", "anyOf": [ { "type": "number", "minimum": 0, "maximum": 1 }, { "enum": [ "mute", "low", "medium", "loud" ] } ] }"""),
            new("slideCount", typeof(SlideCountJson), """{ "description": "The number of slides, or all.", "anyOf": [ { "type": "integer", "minimum": 1 }, { "const": "all" } ] }"""),
            new("captionSelector", typeof(CaptionSelectorJson), """{ "description": "The index of the track from 0, or its label.", "anyOf": [ { "type": "integer", "minimum": 0 }, { "type": "string" } ] }"""),
        ];

        SchemaConstraint[] constraints =
        [
            new(typeof(AddMediaOperation), null, """{ "examples": [ { "op": "addMedia", "parent": "slide:256", "kind": "video", "source": { "path": "intro.mp4" }, "bounds": { "x": "10%", "y": "10%", "width": "80%", "height": "80%" } } ] }"""),
            new(typeof(ReplaceMediaOperation), null, """{ "examples": [ { "op": "replaceMedia", "target": "slide:256/shape:2", "source": { "path": "intro-2.mp4" } } ] }"""),
            new(typeof(SetPosterFrameOperation), null, """{ "examples": [ { "op": "setPosterFrame", "target": "slide:256/shape:2", "image": { "path": "poster.png" } } ] }"""),
            new(typeof(SetMediaPlaybackOperation), null, """{ "examples": [ { "op": "setMediaPlayback", "target": "slide:256/shape:2", "start": "automatically", "volume": "low" } ] }"""),
            new(typeof(SetMediaTrimOperation), null, """{ "examples": [ { "op": "setMediaTrim", "target": "slide:256/shape:2", "start": 1500, "fadeOut": 500 } ] }"""),
            new(typeof(SetMediaBookmarksOperation), null, """{ "examples": [ { "op": "setMediaBookmarks", "target": "slide:256/shape:2", "bookmarks": [ { "name": "Demo", "time": 12000 } ] } ] }"""),
            new(typeof(AddCaptionsOperation), null, """{ "examples": [ { "op": "addCaptions", "target": "slide:256/shape:2", "source": { "path": "intro.vtt" }, "format": "vtt", "label": "English", "language": "en" } ] }"""),
            new(typeof(RemoveCaptionsOperation), null, """{ "examples": [ { "op": "removeCaptions", "target": "slide:256/shape:2", "caption": "English" } ] }"""),
            new(typeof(GenerateCaptionsOperation), null, """{ "description": "Lets the caption generator of the host write a caption track. A dry run never calls the generator: it checks the operation and warns PSA1517 that a real run generates the captions.", "examples": [ { "op": "generateCaptions", "target": "slide:256/shape:2", "label": "English", "language": "en" } ] }"""),
            new(typeof(SetMediaTrimOperation), "start", Time),
            new(typeof(SetMediaTrimOperation), "end", """{ "minimum": 0, "description": "Milliseconds left out at the end." }"""),
            new(typeof(SetMediaTrimOperation), "fadeIn", Time),
            new(typeof(SetMediaTrimOperation), "fadeOut", Time),
            new(typeof(MediaTrimJson), "end", """{ "minimum": 0, "description": "Milliseconds left out at the end." }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }
}
