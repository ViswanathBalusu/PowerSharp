// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Security;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Objects;
using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// The lint rules on encryption, protection, signatures, labels and risky objects, PSL3201 to PSL3206 (spec 32 section 12.3, FR-SEC-305). A new password is never suggested as an operation: only
/// the host knows the name of the secret.
/// </summary>
internal static class SecurityLintRules
{
    /// <summary>Gets the rules in the order of their codes.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new WeakEncryptionRule(), new SignatureRule(), new MissingLabelRule(), new LegacyLabelRule(), new RiskyObjectRule(), new WeakWriteProtectionRule(),
    ]);

    private sealed class WeakEncryptionRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3201", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            // The encryption of an OpenDocument file is none of the schemes that this rule knows.
            Presentation presentation = context.Presentation;
            if (presentation.SourceFormat is not (DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp)
                && presentation.ExistingSecurity?.Encryption is { } encryption
                && EncryptionStrength.IsWeak(encryption, context.Options.Security.MinSpinCount))
            {
                context.Report(
                    ElementRef.Deck,
                    "Encryption: {kind}, {hash}, {spinCount} iterations.",
                    [new LintValue("kind", encryption.Kind.ToString()), new LintValue("hash", encryption.Hash), new LintValue("spinCount", encryption.SpinCount ?? 0)]);
            }
        }
    }

    private sealed class SignatureRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3202", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            Presentation presentation = context.Presentation;
            if (!PackageViewContributor.IsSigned(presentation))
            {
                return;
            }

            SignatureCollection signatures = presentation.Security.Signatures;
            string[] invalid =
            [
                .. signatures
                    .Where(static signature => IsBroken(signature) && signature.Kind != SignatureKind.VbaProject)
                    .Select(signatures.IdOf)
                    .OfType<string>(),
            ];
            if (invalid.Length > 0)
            {
                context.Report(ElementRef.Deck, "{count} signatures are invalid.", [new LintValue("count", invalid.Length)], [new RemoveSignaturesOperation { SignatureIds = invalid }]);
            }

            if (presentation.LoadedVersion is not null && !presentation.IsContentAsLoaded)
            {
                context.Report(ElementRef.Deck, "The deck was changed since it was signed.", null, [new RemoveSignaturesOperation { All = true }]);
            }
        }

        // Whether this computer trusts the signer says nothing about the file, and a finding must not depend on it. The view of the deck has it.
        private static bool IsBroken(DigitalSignature signature)
        {
            return signature.Validity == SignatureValidity.Invalid
                && (signature.Problems.Count == 0
                    || signature.Problems.Any(static problem => problem.Kind is not (
                        SignatureProblemKind.CertificateUntrusted or SignatureProblemKind.CertificateExpired or SignatureProblemKind.CertificateMissing or SignatureProblemKind.RevocationUnknown
                        or SignatureProblemKind.WeakAlgorithm or SignatureProblemKind.UnsupportedAlgorithm or SignatureProblemKind.TimestampUntrusted)));
        }
    }

    private sealed class MissingLabelRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3203", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            SecurityLintOptions options = context.Options.Security;
            if (options.RequiredLabelSiteId is not { } siteId
                || context.Presentation.ExistingSecurity?.SensitivityLabels.Any(label => label.SiteId == siteId && label is { Enabled: true, Removed: false }) == true)
            {
                return;
            }

            IReadOnlyList<DeckOperation>? fix = options.DefaultLabelId is { } labelId
                ? [new SetSensitivityLabelOperation { LabelId = labelId.ToString("D"), SiteId = siteId.ToString("D") }]
                : null;
            context.Report(ElementRef.Deck, "The site is {siteId}.", [new LintValue("siteId", siteId.ToString("D"))], fix);
        }
    }

    private sealed class LegacyLabelRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3204", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            Presentation presentation = context.Presentation;
            if (presentation.ExistingSecurity?.SensitivityLabels is { Count: > 0 } labels
                && presentation.SourcePackage?.Package is { } package
                && !package.Relationships.Any(static relationship => relationship.Type == OoxmlLabelScanner.ClassificationLabelsRelationshipType))
            {
                context.Report(ElementRef.Deck, "{count} labels.", [new LintValue("count", labels.Count)]);
            }
        }
    }

    private sealed class RiskyObjectRule : ILintRule
    {
        private const OleRiskFlags Risky = OleRiskFlags.Executable | OleRiskFlags.Script | OleRiskFlags.Shortcut | OleRiskFlags.MacroEnabledDocument;

        public LintRuleDescriptor Descriptor { get; } = new("PSL3205", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach (OleObjectFrame frame in context.Slide.Shapes.Descendants().OfType<OleObjectFrame>())
            {
                OleRiskFlags flags = frame.RiskFlagsForReading & Risky;
                if (flags != OleRiskFlags.None && ElementRef.TryOf(frame, out ElementRef? target))
                {
                    context.Report(target, "It has {flags}.", [new LintValue("flags", flags.ToString())], [new DeleteElementOperation { Targets = [target.ToString()] }]);
                }
            }
        }
    }

    private sealed class WeakWriteProtectionRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3206", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            if (context.Presentation.ExistingSecurity?.WriteProtection is { } protection && EncryptionStrength.IsWeak(protection))
            {
                context.Report(ElementRef.Deck, "The hash is {hash}.", [new LintValue("hash", protection.AlgorithmName)]);
            }
        }
    }
}
