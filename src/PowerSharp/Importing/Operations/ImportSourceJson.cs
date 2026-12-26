// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.AgentInterface.Operations.Importing;

/// <summary>Where an import operation reads its source from (spec 31 section 12.3, FR-IMP-476). Exactly one member is given. There is no member for a password.</summary>
public sealed record ImportSourceJson
{
    /// <summary>Gets the ref of a file that the host put into the presentation: at least 8 of the hexadecimal digits of its SHA-256 hash, with or without <c>blob:</c> in front.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Blob { get; init; }

    /// <summary>Gets a <c>data:</c> URI that holds the bytes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DataUri { get; init; }

    /// <summary>Gets a path that the resource resolver of the caller understands (<see cref="ApplyOptions.Resources"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Path { get; init; }
}

/// <summary>The bytes of a source and the type that the host or the URI gave them.</summary>
/// <param name="Blob">The bytes, in the blob store of the presentation.</param>
/// <param name="ContentType">The media type, or <see langword="null"/>.</param>
/// <param name="Name">The path, or <see langword="null"/>.</param>
internal sealed record ResolvedImportSource(BlobId Blob, string? ContentType, string? Name);

/// <summary>The error codes of the import operations (spec 31 section 12.4).</summary>
internal static class ImportOperationErrors
{
    internal const string SourceUnavailable = "PSA3101";
    internal const string SourceInvalid = "PSA3102";
    internal const string SourceEncrypted = "PSA3103";
    internal const string PageSelectionInvalid = "PSA3104";
    internal const string PermissionDenied = "PSA3105";
    internal const string SheetNotFound = "PSA3106";
    internal const string RangeInvalid = "PSA3107";
    internal const string RangeTooLarge = "PSA3108";
    internal const string ChartNotFound = "PSA3109";
    internal const string InputTooLarge = "PSA3110";
    internal const string LayoutUnsuitable = "PSA3111";
    internal const string CannotMerge = "PSA3112";
    internal const string ModeUnavailable = "PSA3113";
    internal const string NotRefreshable = "PSA3114";

    internal static void Report(ValidationContext context, string code, string pointer, string? detail = null, System.Collections.Generic.IReadOnlyList<string>? expected = null, string? found = null)
    {
        context.Report(code, pointer, PsaCodes.Format(code, detail), null, expected, found is null ? null : MessageText.Sanitize(found), PsaCodes.DefaultHint(code));
    }
}

/// <summary>
/// Turns an <see cref="ImportSourceJson"/> into bytes. The validator resolves and the applier takes what was resolved, so that the resolver of the host is asked once. Bytes that no
/// operation uses stay in the store and are not saved.
/// </summary>
internal static class ImportSourceResolver
{
    private static readonly ConditionalWeakTable<ImportSourceJson, ResolvedImportSource> s_resolved = [];

    /// <summary>Gets what <see cref="TryResolve"/> found.</summary>
    internal static ResolvedImportSource Take(ImportSourceJson source)
    {
        return s_resolved.TryGetValue(source, out ResolvedImportSource? found) ? found : throw new InvalidOperationException("The source was not resolved by the validator.");
    }

    /// <summary>Finds the bytes of a source, or reports why there are none.</summary>
    /// <param name="context">The context.</param>
    /// <param name="source">The source.</param>
    /// <param name="pointer">The pointer of the source.</param>
    /// <param name="kind">What the resolver is asked for.</param>
    /// <param name="resolved">The bytes.</param>
    internal static bool TryResolve(ValidationContext context, ImportSourceJson source, string pointer, ResourceKind kind, [NotNullWhen(true)] out ResolvedImportSource? resolved)
    {
        resolved = null;
        int given = new[] { source.Blob, source.DataUri, source.Path }.Count(static member => member is not null);
        if (given != 1)
        {
            context.Report(PsaCodes.SchemaViolation, pointer, "A source has exactly one of blob, dataUri and path.", null, ["blob", "dataUri", "path"], given == 0 ? "none" : "more than one", "Give one member.");
            return false;
        }

        resolved = source switch
        {
            { Blob: { } blob } => FromBlob(context, blob, pointer + "/blob"),
            { DataUri: { } data } => data.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                ? FromResolver(context, data, pointer + "/dataUri", kind, null)
                : Unavailable(context, pointer + "/dataUri", "A data URI starts with data:."),
            _ => context.Resources is null
                ? Unavailable(context, pointer + "/path", "No resolver reads paths; the caller sets ApplyOptions.Resources.")
                : FromResolver(context, source.Path!, pointer + "/path", kind, source.Path),
        };
        if (resolved is null)
        {
            return false;
        }

        s_resolved.AddOrUpdate(source, resolved);
        return true;
    }

    private static ResolvedImportSource? Unavailable(ValidationContext context, string pointer, string detail)
    {
        ImportOperationErrors.Report(context, ImportOperationErrors.SourceUnavailable, pointer, detail);
        return null;
    }

    private static ResolvedImportSource? FromBlob(ValidationContext context, string reference, string pointer)
    {
        string digits = reference.StartsWith("blob:", StringComparison.Ordinal) ? reference["blob:".Length..] : reference;
        if (digits.Length is < 8 or > 64 || !digits.All(char.IsAsciiHexDigit))
        {
            return Unavailable(context, pointer, "A blob ref has 8 to 64 hexadecimal digits.");
        }

        BlobId[] found = [.. context.Presentation.Blobs.GetIds().Where(id => id.ToString().StartsWith(digits, StringComparison.OrdinalIgnoreCase)).Take(2)];
        return found.Length == 1
            ? new ResolvedImportSource(found[0], null, null)
            : Unavailable(context, pointer, found.Length == 0 ? "The presentation holds no such blob." : "The digits name more than one blob; give more of them.");
    }

    private static ResolvedImportSource? FromResolver(ValidationContext context, string target, string pointer, ResourceKind kind, string? name)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)), cancellation: context.Scope.Cancellation);
        using var cache = new ResourceCache();
        ResourceResolutionOptions options = context.Resources is { } resolver ? new ResourceResolutionOptions { Resolver = resolver } : new ResourceResolutionOptions();
        var service = new ResourceResolutionService(options, scope, context.Presentation.Blobs, cache);
        try
        {
            ResourceOutcome outcome = service.ResolveAsync(new ResourceReference(kind, ResourcePurpose.Embed, target)).AsTask().GetAwaiter().GetResult();
            return outcome.IsResolved
                ? new ResolvedImportSource(outcome.Blob!.Value, outcome.MediaType, name)
                : Unavailable(context, pointer, "The resolver did not give the content (" + outcome.Status + ").");
        }
        catch (ArgumentException)
        {
            return Unavailable(context, pointer, "The source cannot be read.");
        }
    }
}
