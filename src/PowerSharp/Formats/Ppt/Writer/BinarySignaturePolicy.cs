// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Resources;
using PowerSharp.Security;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// What a save in the binary format does with the signatures of the loaded file, the <c>_xmlsignatures</c> storage and the <c>_signatures</c> stream (T32.09.03, FR-SEC-172):
/// they are kept only when every signed stream is written byte for byte, which is the case when the loaded file itself is written again; otherwise they are left out and PS3203
/// is reported.
/// </summary>
/// <remarks>
/// <para>
/// A signature of a binary document covers every stream of the file ([MS-OFFCRYPTO] 2.5.2.4), and a save makes the streams anew. So one changed text invalidates it, and there is no
/// form of a save between "the file as it was" and "no signature". The file is written again only when nothing asks for anything else: the presentation has the version that it had
/// after the load, the format is a binary one, whose three forms have the same bytes (FR-PPT-338), and no option names slides, properties, a signature of the VBA project or other content.
/// </para>
/// <para>Writing the file again says nothing about the signature: one that was not valid before is not valid afterwards.</para>
/// </remarks>
internal static class BinarySignaturePolicy
{
    private static readonly PptSaveOptions s_defaults = new();

    /// <summary>Finds the loaded file when a save may write it again as it is.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the save.</param>
    /// <returns>The file, or <see langword="null"/> when there is no signature to keep or the save has to make the document anew.</returns>
    internal static IBlobSource? FindUnchangedFile(Presentation presentation, SaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        return presentation.PptSource?.SignedFile is { } file
            && presentation.LoadedVersion == presentation.Version
            && presentation.ExistingSecurity is not { Signatures.KeepsFileSignatures: false }
            && !PropertyUpdatePolicy.RemovesPersonalInfo(presentation)
            && !ChangesContent(options)
            && (options.Vba.Signature is null || presentation.VbaProject is null)
            ? presentation.Blobs.Get(file)
            : null;
    }

    /// <summary>Gets whether a save that makes the document anew leaves out signatures that the caller did not remove.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>Whether it does.</returns>
    internal static bool LosesSignatures(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return presentation.PptSource is { HasSignatures: true } && presentation.ExistingSecurity?.Signatures.LeavesFileSignatures != false;
    }

    /// <summary>Ends a save that would leave out a signature when the caller asked for that (<see cref="SignatureSavePolicy.Fail"/>).</summary>
    /// <param name="report">What the save loses.</param>
    /// <param name="options">The options of the save.</param>
    /// <exception cref="InvalidOperationException">A signature would be left out.</exception>
    internal static void RequireKept(ConversionReport report, SaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Security.Signatures != SignatureSavePolicy.Fail)
        {
            return;
        }

        foreach (ConversionLoss loss in report.Losses)
        {
            if (loss.Code == DiagnosticDescriptors.SignaturesRemovedOrKeptInvalidBecause.Code.Value)
            {
                throw new InvalidOperationException("Saving would invalidate the digital signatures of the binary file, and SaveOptions.Security.Signatures is Fail. Nothing was written.");
            }
        }
    }

    // What does not change the file: the loss policy and the collector, because a copy loses nothing.
    private static bool ChangesContent(SaveOptions options)
    {
        PptSaveOptions ppt = options.Ppt with { LossPolicy = s_defaults.LossPolicy, ReportCollector = null };
        return options.Slides is not null || options.UpdateModifiedTime || options.IncrementRevision || options.Statistics == StatisticsPolicy.Always
            || options.LinkedResources != LinkedResourceSavePolicy.KeepLinks || ppt != s_defaults;
    }
}
