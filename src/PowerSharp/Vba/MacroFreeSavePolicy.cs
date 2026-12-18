// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba;

/// <summary>What a save does with the VBA project of the presentation (<see cref="MacroFreeSavePolicy.Decide"/>).</summary>
internal enum MacroFreeSaveAction
{
    /// <summary>The presentation has no VBA project, so there is nothing to write or drop. Saving to a macro-enabled format without a project is allowed (FR-PPTX-162).</summary>
    NoProject = 0,

    /// <summary>The target format carries macros and the project is kept (FR-VBA-102).</summary>
    Keep,

    /// <summary>The target format cannot carry macros: the project, its parts and the macro actions are dropped, and <c>PS3306</c> is reported once (FR-VBA-100).</summary>
    Remove,
}

/// <summary>
/// The one decision of what a save does with a VBA project when the target format cannot hold macros (spec 33 FR-VBA-100, FR-VBA-102;
/// spec 21 FR-PPTX-161, FR-PPTX-162). Every writer asks it, so the drop is reported the same way for every format, and never twice.
/// </summary>
/// <remarks>
/// <para>
/// <b>Formats.</b> PPTX, PPSX, POTX, ODP, OTP and FODP are macro-free (FR-VBA-100). PPTM, PPSM, POTM and the three binary formats PPT, PPS and
/// POT carry a project (FR-VBA-102; the binary formats keep it as the VBA storage, spec 22 FR-PPT-334). Flat OPC XML holds any variant, so its
/// answer is the one of the variant that the writer resolved; PowerPoint 95 is never a target; <see cref="DocumentFormat.Unknown"/> is no format.
/// These three are refused with <see cref="ArgumentException"/> instead of guessed.
/// </para>
/// <para>
/// <b>One policy, one code.</b> Spec 21 FR-PPTX-161 once named <c>PptxSaveOptions.Macros</c>, <c>PS2115</c> and
/// <c>InvalidOperationException</c>, and spec 33 FR-VBA-100 names <c>SaveOptions.Vba.OnMacroFreeFormat</c>, <c>PS3306</c> and
/// <c>FeatureNotSupportedException</c>. Spec 33 wins, because the project is its subject and its rule covers the ODF formats too: the drop is
/// reported as <c>PS3306</c> only, and a refusal raises <see cref="FeatureNotSupportedException"/> with that code before any output exists.
/// <c>PS2115</c> is no longer reported for a drop. The older <see cref="PptxSaveOptions.Macros"/> stays as a stricter switch for the PPTX
/// family only: <see cref="Resolve"/> turns the removal into a refusal when either option says <c>Fail</c>, and never the other way round, so no
/// combination of the two options drops a project that one of them forbids dropping.
/// </para>
/// <para>
/// <b>Hyperlinks.</b> The report is one diagnostic for the project and its macro hyperlinks together (FR-VBA-100, FR-VBA-101); resetting the
/// links is the concern of <c>MacroHyperlinkCleanup</c>, which a writer calls when <see cref="Decide"/> answers
/// <see cref="MacroFreeSaveAction.Remove"/>.
/// </para>
/// </remarks>
internal static class MacroFreeSavePolicy
{
    /// <summary>Tells whether a target format cannot carry a VBA project (FR-VBA-100, FR-VBA-102).</summary>
    /// <param name="target">The target format.</param>
    /// <returns><see langword="true"/> for PPTX, PPSX, POTX, ODP, OTP and FODP; <see langword="false"/> for PPTM, PPSM, POTM, PPT, PPS and POT.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> is <see cref="DocumentFormat.PptxFlatXml"/> (the answer is the one of the variant it holds), <see cref="DocumentFormat.Ppt95"/>
    /// (never written), <see cref="DocumentFormat.Unknown"/> or not a member of <see cref="DocumentFormat"/>.
    /// </exception>
    internal static bool IsMacroFree(DocumentFormat target)
    {
        switch (target)
        {
            case DocumentFormat.Pptx:
            case DocumentFormat.Ppsx:
            case DocumentFormat.Potx:
            case DocumentFormat.Odp:
            case DocumentFormat.Otp:
            case DocumentFormat.Fodp:
                return true;
            case DocumentFormat.Pptm:
            case DocumentFormat.Ppsm:
            case DocumentFormat.Potm:
            case DocumentFormat.Ppt:
            case DocumentFormat.Pps:
            case DocumentFormat.Pot:
                return false;
            default:
                throw new ArgumentException(
                    "The format " + target + " has no fixed answer to whether it carries macros: resolve the variant of a flat OPC document first, and PowerPoint 95 and Unknown are not targets.",
                    nameof(target));
        }
    }

    /// <summary>
    /// Gets the removal policy of a save: <see cref="SaveOptions.Vba"/> <c>OnMacroFreeFormat</c>, made stricter by <see cref="PptxSaveOptions.Macros"/>
    /// when the target belongs to the PPTX family and that option is <see cref="MacroPolicy.Fail"/>.
    /// </summary>
    /// <param name="options">The options of the save.</param>
    /// <param name="target">The target format.</param>
    /// <returns><see cref="VbaRemovalPolicy.Fail"/> when either option forbids dropping the project; otherwise <see cref="VbaRemovalPolicy.RemoveWithWarning"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    internal static VbaRemovalPolicy Resolve(SaveOptions options, DocumentFormat target)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Vba.OnMacroFreeFormat == VbaRemovalPolicy.Fail)
        {
            return VbaRemovalPolicy.Fail;
        }

        bool pptxFamily = target is DocumentFormat.Pptx or DocumentFormat.Pptm or DocumentFormat.Ppsx or DocumentFormat.Ppsm
            or DocumentFormat.Potx or DocumentFormat.Potm or DocumentFormat.PptxFlatXml;
        return pptxFamily && options.Pptx.Macros == MacroPolicy.Fail ? VbaRemovalPolicy.Fail : VbaRemovalPolicy.RemoveWithWarning;
    }

    /// <summary>Decides what the save does with the VBA project, and reports or refuses a removal.</summary>
    /// <param name="target">The target format; see <see cref="IsMacroFree"/>.</param>
    /// <param name="project">The VBA project of the model, or <see langword="null"/> for none.</param>
    /// <param name="policy">What to do with the project when <paramref name="target"/> cannot carry it; see <see cref="Resolve"/>.</param>
    /// <param name="scope">The operation of the save, for the diagnostic.</param>
    /// <param name="partName">The name of the part that holds the project in the source or the target, for the location of the diagnostic, or <see langword="null"/> for a format without one.</param>
    /// <returns>
    /// <see cref="MacroFreeSaveAction.NoProject"/> without a project; <see cref="MacroFreeSaveAction.Keep"/> for a macro-enabled target;
    /// <see cref="MacroFreeSaveAction.Remove"/> for a macro-free target with <see cref="VbaRemovalPolicy.RemoveWithWarning"/>, after
    /// <c>PS3306</c> was reported once.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is not a format this answers for; see <see cref="IsMacroFree"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">
    /// There is a project, the target is macro-free and <paramref name="policy"/> is <see cref="VbaRemovalPolicy.Fail"/> (<c>PS3306</c>, reported
    /// first). Nothing was written yet: the decision comes before the first output.
    /// </exception>
    internal static MacroFreeSaveAction Decide(DocumentFormat target, VbaProject? project, VbaRemovalPolicy policy, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        bool macroFree = IsMacroFree(target);
        if (project is null)
        {
            return MacroFreeSaveAction.NoProject;
        }

        if (!macroFree)
        {
            return MacroFreeSaveAction.Keep;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.VBAProjectAndMacroHyperlinksRemoved;
        DiagnosticLocation? location = partName is null ? null : new DiagnosticLocation(PartName: partName);
        if (policy == VbaRemovalPolicy.Fail)
        {
            string message = "The presentation has a VBA project and the target format " + target
                + " cannot carry macros; save to a macro-enabled format, remove the project, or set the removal policy to remove it with a warning.";
            scope.Diagnostics.ReportAndThrow(descriptor, new FeatureNotSupportedException(descriptor.Code, message, location), location);
        }

        scope.Diagnostics.Report(descriptor, location);
        return MacroFreeSaveAction.Remove;
    }
}
