// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// What one interpretation shares between the metafile and the metafiles that are embedded in it: the options, the diagnostics, and the
/// counts of records, pixels and nesting that bound its work.
/// </summary>
internal sealed class MetafileSession
{
    private const int CheckInterval = 256;

    private long _records;
    private long _pixels;
    private bool _recordLimitReached;

    internal MetafileSession(MetafileOptions options, DiagnosticsReporter reporter, CancellationToken cancellationToken)
    {
        Limits = options.Limits;
        Fonts = options.Fonts;
        Blobs = options.Blobs;
        Preference = options.Preference;
        Reporter = reporter;
        CancellationToken = cancellationToken;
    }

    internal ImageLimits Limits { get; }

    internal IFontProvider? Fonts { get; }

    internal BlobStore? Blobs { get; }

    internal MetafileRecordPreference Preference { get; }

    internal DiagnosticsReporter Reporter { get; }

    internal CancellationToken CancellationToken { get; }

    /// <summary>Gets or sets the number of metafiles that are open, the outer one included.</summary>
    internal int Nesting { get; set; }

    /// <summary>Counts one record.</summary>
    /// <returns><see langword="false"/> when the limit is reached and playback stops with what is drawn so far.</returns>
    /// <exception cref="ResourceLimitExceededException">The limit is exceeded and its action is <see cref="LimitAction.Fail"/>.</exception>
    internal bool CountRecord(long offset)
    {
        if (++_records % CheckInterval == 0)
        {
            CancellationToken.ThrowIfCancellationRequested();
        }

        if (_records <= Limits.MaxMetafileRecords)
        {
            return true;
        }

        if (Limits.Action == LimitAction.Fail)
        {
            Reporter.ThrowLimitExceeded(LimitIds.MaxMetafileRecords, Limits.MaxMetafileRecords, _records, new DiagnosticLocation(ByteOffset: offset));
        }

        if (!_recordLimitReached)
        {
            _recordLimitReached = true;
            Reporter.Report(DiagnosticDescriptors.ImageLimitReached, new DiagnosticLocation(ByteOffset: offset));
        }

        return false;
    }

    /// <summary>Charges the pixels of a bitmap or of a computed image; all of a metafile together stay within the limit of one image.</summary>
    internal bool ChargePixels(long count)
    {
        CancellationToken.ThrowIfCancellationRequested();
        if (count > Limits.MaxPixels - _pixels)
        {
            Reporter.Report(DiagnosticDescriptors.ImageLimitReached, deduplicationKey: "metafile-pixels");
            return false;
        }

        _pixels += count;
        return true;
    }

    /// <summary>Reports a record that is skipped because it is damaged (PS1408).</summary>
    internal void Malformed(long offset)
    {
        Reporter.Report(DiagnosticDescriptors.MetafileRecordMalformed, new DiagnosticLocation(ByteOffset: offset));
    }

    /// <summary>Reports a feature that is approximated or skipped (PS1409), once per feature.</summary>
    internal void Approximated(string feature)
    {
        Reporter.Report(DiagnosticDescriptors.MetafileFeatureApproximated, arguments: [new("feature", feature)], deduplicationKey: feature);
    }
}
