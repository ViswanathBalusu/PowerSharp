// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Agents;

/// <summary>The part of a store file that every version of the host can read (SR-AGT-042).</summary>
internal sealed record StoreFileHeader(int SchemaVersion);

/// <summary>The content of <c>principal.json</c>.</summary>
internal sealed record PrincipalFile(int SchemaVersion, string Id, string? DisplayName);

/// <summary>The content of <c>workspace.json</c>.</summary>
internal sealed record WorkspaceFile(int SchemaVersion, WorkspaceRecord Workspace);

/// <summary>The content of the file of a thread.</summary>
internal sealed record ThreadFile(int SchemaVersion, ThreadInfo Thread, IReadOnlyList<ThreadMessage> Messages);

/// <summary>The file of a thread for a list: the reader skips the messages.</summary>
internal sealed record ThreadFileInfo(int SchemaVersion, ThreadInfo Thread);

/// <summary>The content of <c>meta.json</c>.</summary>
internal sealed record StoredFileFile(int SchemaVersion, StoredFile File);

/// <summary>The content of the file that makes a stored deck a snapshot.</summary>
internal sealed record SnapshotFile(int SchemaVersion, WorkspaceSnapshot Snapshot);

/// <summary>
/// The JSON contracts of what the stores keep (FR-AGT-003): camelCase, times in ISO 8601 with <c>Z</c>. They depend on no culture (FR-AGT-009). A member that a
/// file has and the contract does not know is skipped; one that has no value is written as null, because a file without it counts as damaged.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowOutOfOrderMetadataProperties = true,
    Converters = [typeof(UtcTimeConverter), typeof(StoredFileKindConverter), typeof(InteractionKindConverter), typeof(InteractionStatusConverter), typeof(ChangeChannelConverter), typeof(SnapshotReasonConverter)])]
[JsonSerializable(typeof(StoreFileHeader))]
[JsonSerializable(typeof(PrincipalFile))]
[JsonSerializable(typeof(WorkspaceFile))]
[JsonSerializable(typeof(ThreadFile))]
[JsonSerializable(typeof(ThreadFileInfo))]
[JsonSerializable(typeof(StoredFileFile))]
[JsonSerializable(typeof(SnapshotFile))]
internal sealed partial class StoreJsonContext : JsonSerializerContext
{
    internal sealed class StoredFileKindConverter() : JsonStringEnumConverter<StoredFileKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class InteractionKindConverter() : JsonStringEnumConverter<InteractionKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class ChangeChannelConverter() : JsonStringEnumConverter<ChangeChannel>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class SnapshotReasonConverter() : JsonStringEnumConverter<SnapshotReason>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class InteractionStatusConverter() : JsonStringEnumConverter<InteractionStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
}

/// <summary>Writes a time in UTC with <c>Z</c>, whatever its offset is.</summary>
internal sealed class UtcTimeConverter : JsonConverter<DateTimeOffset>
{
    private const string Format = "yyyy-MM-dd'T'HH':'mm':'ss.FFFFFFF'Z'";

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.GetDateTimeOffset().ToUniversalTime();
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture));
    }
}
