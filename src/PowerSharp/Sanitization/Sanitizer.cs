// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.Privacy;
using PowerSharp.Sanitization.Removers;

namespace PowerSharp.Sanitization;

/// <summary>
/// Removes hidden data, personal data and active content from a presentation before it is shared (T40.14.06, FR-ENH-082). It removes the categories that are selected and nothing
/// else, and says what it removed and what it could not remove, never what it was.
/// </summary>
public static class Sanitizer
{
    /// <summary>
    /// Removes the selected categories. All changes are one transaction: when something fails, or the result would be a damaged file, the presentation is as it was.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The categories to remove.</param>
    /// <param name="cancellationToken">A token that stops the run, which then changes nothing.</param>
    /// <returns>What was removed, and what of the selected categories stays (<see cref="SanitizeResult.NotRemoved"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option has an invalid value, or no category is selected.</exception>
    /// <exception cref="InvalidOperationException">The saved result would have a relationship that leads nowhere or a part that nothing uses.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    public static SanitizeResult Sanitize(this Presentation presentation, SanitizeOptions options, CancellationToken cancellationToken = default)
    {
        return Run(presentation, options, isDryRun: false, cancellationToken);
    }

    /// <summary>Removes the selected categories in the transaction that is open, if there is one.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="isDryRun">Whether the caller undoes the changes, so that nothing outside the journal may change.</param>
    /// <param name="cancellationToken">The token.</param>
    /// <returns>The result.</returns>
    internal static SanitizeResult Run(Presentation presentation, SanitizeOptions options, bool isDryRun, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        var context = new SanitizeContext(presentation, options, isDryRun, cancellationToken);
        ImportTransaction.Run(presentation, _ =>
        {
            ContentRemovers.Run(context);
            PackageRemovers.RunContent(context);
            PackageRemovers.RunUnusedPages(context);
            MetadataRemovers.Run(context);
            if (context.Selects(SanitizeCategory.AiGenerationRecords))
            {
                MetadataRemovers.RemoveAiRecords(context);
            }

            if (context.Selects(SanitizeCategory.PiiRedaction))
            {
                Redact(context);
            }

            if (options.VerifySavedFile)
            {
                IntegrityPass.Verify(presentation, cancellationToken);
            }
        });
        PackageRemovers.RunUnusedMedia(context);
        return context.ToResult();
    }

    private static void Redact(SanitizeContext context)
    {
        // The redactor removes the log as well; here it gets into the result.
        MetadataRemovers.RemoveOperationLog(context, SanitizeCategory.PiiRedaction);
        PiiRedactionOptions options = context.Options.PiiRedaction;
        PiiReport report = Redactor.Redact(
            context.Presentation,
            new RedactionOptions
            {
                Kinds = options.Kinds,
                Patterns = [.. options.Patterns.Select(static (pattern, index) => new PiiPattern(FormattableString.Invariant($"pattern{index + 1}"), pattern))],
                Mask = options.Mask,
            },
            context.CancellationToken);
        foreach (PiiFindingSummary finding in report.Findings)
        {
            context.Removed(SanitizeCategory.PiiRedaction, finding.Refs, finding.PartNames);
        }

        foreach (PiiNotCovered place in report.NotCovered)
        {
            context.Stays(SanitizeCategory.PiiRedaction, "Not redacted: " + place + ".", place.Refs, place.PartNames);
        }
    }
}
