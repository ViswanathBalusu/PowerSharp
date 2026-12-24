// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Ai.Export;

/// <summary>
/// Runs export requests (spec 27 sections 12.2 and 12.7, FR-PDF-494). <c>ExportOperations</c> of the package <c>PowerSharp.Conversion</c> implements it for every format; this
/// assembly knows only the interface, so that the tools do not need the exporters.
/// </summary>
public interface IPresentationExporter
{
    /// <summary>Checks and runs an <c>exportPresentation</c> request. The presentation is not changed and gets no entry in its history.</summary>
    /// <param name="presentation">The presentation. It must not change during the call.</param>
    /// <param name="request">The request of spec 27 section 12.2.</param>
    /// <param name="host">What the host gives: places for outputs, secrets and limits.</param>
    /// <param name="ct">The token that cancels the export.</param>
    /// <returns>
    /// The <c>ExportResult</c> of spec 27 section 12.6; or an object whose only member <c>error</c> has the code, the place in the request, the message and the hint, when the
    /// request is refused or fails.
    /// </returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    ValueTask<JsonElement> ExecuteAsync(Presentation presentation, JsonElement request, ExportHostServices host, CancellationToken ct = default);

    /// <summary>Describes the formats (spec 27 section 12.3).</summary>
    /// <returns>An object whose member <c>formats</c> lists them.</returns>
    JsonElement DescribeFormats();
}

/// <summary>What a host gives an export: the places that it may write to and the secrets that it may use (spec 27 section 12.7).</summary>
/// <param name="Outputs">Finds the place of an output, or refuses it.</param>
/// <param name="Secrets">Finds the secret of a reference.</param>
public sealed record ExportHostServices(IExportOutputResolver Outputs, IExportSecretResolver Secrets)
{
    /// <summary>The default of <see cref="MaxOutputBytes"/>: 1 GiB.</summary>
    public const long DefaultMaxOutputBytes = 1L << 30;

    /// <summary>Gets a value indicating whether a request may have a password in it instead of a reference (FR-PDF-483). By default it is refused.</summary>
    public bool AllowInlineSecrets { get; init; }

    /// <summary>Gets the greatest size of an output, in bytes. An export that would write more ends with <c>PSA2709</c>, and nothing is written.</summary>
    public long MaxOutputBytes { get; init; } = DefaultMaxOutputBytes;

    /// <summary>Gets the longest time of an export, or <see langword="null"/> for no limit. An export that takes longer ends with <c>PSA2709</c>, and nothing is written.</summary>
    public TimeSpan? MaxDuration { get; init; }

    /// <summary>Gets what receives the progress, page by page, or <see langword="null"/>.</summary>
    public IProgress<ProgressInfo>? Progress { get; init; }
}
