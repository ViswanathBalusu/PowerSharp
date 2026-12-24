// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Agents;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentServer.Api;

/// <summary>An RFC 9457 problem document (FR-AGT-352).</summary>
internal sealed record ProblemDocument(string Type, string Title, int Status)
{
    public string? Detail { get; init; }

    /// <summary>Gets the PS or PSA code, or <see langword="null"/> when the server itself refused the request.</summary>
    public string? Code { get; init; }

    public string? Hint { get; init; }

    /// <summary>Gets the JSON Pointer of what is wrong in the request.</summary>
    public string? Pointer { get; init; }

    /// <summary>Gets the errors of the operations (spec 38 section 6.3).</summary>
    public JsonElement? Errors { get; init; }

    /// <summary>Gets the version of the deck, when the request was made for another one.</summary>
    public long? DeckVersion { get; init; }
}

internal sealed record TemplateResource(string Id, string Name);

internal sealed record TemplateList(IReadOnlyList<TemplateResource> Templates);

internal sealed record CreateWorkspaceRequest(string? Title = null, string? TemplateId = null);

internal sealed record RenameWorkspaceRequest(string Title);

internal sealed record WorkspaceResource(
    string Id,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long DeckVersion,
    int SlideCount,
    bool IsLoaded,
    bool HasUnsavedChanges,
    bool CanUndo,
    bool CanRedo,
    string? ErrorCode)
{
    internal static WorkspaceResource Of(WorkspaceInfo info)
    {
        return new WorkspaceResource(
            info.Id, info.Title, info.CreatedAt, info.UpdatedAt, info.DeckVersion, info.SlideCount, info.IsLoaded, info.HasUnsavedChanges, info.CanUndo, info.CanRedo, info.ErrorCode);
    }
}

internal sealed record WorkspaceList(IReadOnlyList<WorkspaceResource> Workspaces);

internal sealed record ThreadResource(string Id, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int MessageCount)
{
    internal static ThreadResource Of(ThreadInfo info)
    {
        return new ThreadResource(info.Id, info.CreatedAt, info.UpdatedAt, info.MessageCount);
    }
}

internal sealed record ThreadList(IReadOnlyList<ThreadResource> Threads);

internal sealed record ThreadContent(ThreadResource Thread, IReadOnlyList<ThreadMessage> Messages);

/// <summary>Undo and redo. Either a number of changes or, for undo, the name of a checkpoint.</summary>
internal sealed record HistoryRequest(long? IfMatchVersion = null, int? Steps = null, string? Checkpoint = null);

internal sealed record HistoryResult(long VersionBefore, long VersionAfter, int Steps);

internal sealed record CheckpointRequest(string Name, long? IfMatchVersion = null);

internal sealed record CheckpointResource(string Name, long Version);

internal sealed record UploadResource(string Id, string Name, UploadType Type, string MediaType, long Size, string Sha256, DateTimeOffset CreatedAt)
{
    internal static UploadResource Of(UploadRecord record)
    {
        return new UploadResource(record.Id, record.Name, record.Type, record.MediaType, record.Size, record.Sha256, record.CreatedAt);
    }
}

internal sealed record ArtifactResource(string Id, string Name, string MediaType, long Size, string Sha256, DateTimeOffset CreatedAt, long? DeckVersion)
{
    internal static ArtifactResource Of(ArtifactRecord record)
    {
        return new ArtifactResource(record.Id, record.Name, record.MediaType, record.Size, record.Sha256, record.CreatedAt, record.DeckVersion);
    }
}

internal sealed record ArtifactList(IReadOnlyList<ArtifactResource> Artifacts);

/// <summary>What an export gave: the file, and what the export tool says about it, such as what the format could not keep.</summary>
internal sealed record ExportResource(ArtifactResource Artifact, JsonElement Result);

/// <summary>The settings that a front end needs, and nothing else (FR-AGT-361).</summary>
internal sealed record ConfigResource(
    string Version, AuthenticationResource Authentication, ModelResource? Model, DoorsResource Doors, LimitsResource Limits, JsonElement ExportFormats);

internal sealed record AuthenticationResource(AuthenticationMode Mode, string? Authority, string? ClientId, IReadOnlyList<string> Scopes);

internal sealed record ModelResource(string DisplayName);

internal sealed record DoorsResource(bool AgUi, bool Mcp, bool A2A);

internal sealed record LimitsResource(
    long RequestBytes,
    long DeckUploadBytes,
    long FileUploadBytes,
    int UploadsPerWorkspace,
    long ArtifactBytesPerWorkspace,
    int WorkspacesPerPrincipal,
    int ThreadsPerWorkspace,
    int RunsPerPrincipal,
    int StreamsPerPrincipal,
    int RequestsPerMinute);

/// <summary>Writes and reads the contracts without reflection.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    Converters =
    [
        typeof(UtcTimeConverter), typeof(InteractionKindConverter), typeof(InteractionStatusConverter), typeof(UploadTypeConverter), typeof(AuthenticationModeConverter),
        typeof(SeverityConverter), typeof(ChangeKindConverter), typeof(ChangeStatusConverter), typeof(ChangeOriginKindConverter), typeof(ChangeChannelConverter),
        typeof(SnapshotReasonConverter),
    ])]
[JsonSerializable(typeof(ProblemDocument))]
[JsonSerializable(typeof(TemplateList))]
[JsonSerializable(typeof(CreateWorkspaceRequest))]
[JsonSerializable(typeof(RenameWorkspaceRequest))]
[JsonSerializable(typeof(WorkspaceResource))]
[JsonSerializable(typeof(WorkspaceList))]
[JsonSerializable(typeof(ThreadResource))]
[JsonSerializable(typeof(ThreadList))]
[JsonSerializable(typeof(ThreadContent))]
[JsonSerializable(typeof(HistoryRequest))]
[JsonSerializable(typeof(HistoryResult))]
[JsonSerializable(typeof(CheckpointRequest))]
[JsonSerializable(typeof(CheckpointResource))]
[JsonSerializable(typeof(UploadResource))]
[JsonSerializable(typeof(ArtifactResource))]
[JsonSerializable(typeof(ArtifactList))]
[JsonSerializable(typeof(ExportResource))]
[JsonSerializable(typeof(ConfigResource))]
[JsonSerializable(typeof(LintResource))]
[JsonSerializable(typeof(ChangeListResource))]
[JsonSerializable(typeof(SlideDiffResource))]
[JsonSerializable(typeof(SnapshotList))]
[JsonSerializable(typeof(RestoreRequest))]
internal sealed partial class ApiJsonContext : JsonSerializerContext
{
    internal sealed class InteractionKindConverter() : JsonStringEnumConverter<InteractionKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class InteractionStatusConverter() : JsonStringEnumConverter<InteractionStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class UploadTypeConverter() : JsonStringEnumConverter<UploadType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class SeverityConverter() : JsonStringEnumConverter<DiagnosticSeverity>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class ChangeKindConverter() : JsonStringEnumConverter<ChangeKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class ChangeStatusConverter() : JsonStringEnumConverter<ChangeStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class ChangeOriginKindConverter() : JsonStringEnumConverter<ChangeOriginKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class ChangeChannelConverter() : JsonStringEnumConverter<ChangeChannel>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class SnapshotReasonConverter() : JsonStringEnumConverter<SnapshotReason>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class AuthenticationModeConverter() : JsonStringEnumConverter<AuthenticationMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
}

/// <summary>Writes times in UTC with a 'Z', as the state of a workspace has them.</summary>
internal sealed class UtcTimeConverter : JsonConverter<DateTimeOffset>
{
    internal const string Format = "yyyy-MM-dd'T'HH':'mm':'ss.FFFFFFF'Z'";

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.GetDateTimeOffset().ToUniversalTime();
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.UtcDateTime.ToString(Format, System.Globalization.CultureInfo.InvariantCulture));
    }
}
