// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.Objects;
using PowerSharp.Security;
using PowerSharp.Security.Protection;
using PowerSharp.Security.Signatures;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The <c>security</c> object of the deck and the <c>oleRisk</c> list of an OLE frame (spec 32 section 12.1, FR-SEC-300): flags and the number of labels at <see cref="DetailLevel.Outline"/>;
/// the encryption, the write protection, the signatures and the labels at <see cref="DetailLevel.Full"/>.
/// </summary>
/// <remarks>
/// A deck without protection, signature and label has no object, and what is not there is left out. No password, salt, key or hash value is in it. A signature is verified without the network,
/// against the trust store and the clock of this computer. The names in certificates and labels are document text (spec 38 section 5.4): anybody can sign with any name.
/// </remarks>
internal static class SecurityDeckViewContributor
{
    /// <summary>How many signatures and how many of the problems of one are listed.</summary>
    internal const int MaxListed = 20;

    /// <summary>Gets the contributors: one for the deck and one for OLE frames.</summary>
    public static IReadOnlyList<IDeckViewContributor> All { get; } = [new DeckContributor(), new OleContributor()];

    /// <summary>Describes one signature, as the view has it.</summary>
    /// <param name="signature">The signature.</param>
    /// <param name="id">The name by which it is removed, or <see langword="null"/>.</param>
    /// <param name="isChanged">Whether the document changed since the load, so that the next save invalidates it.</param>
    /// <returns>The members.</returns>
    internal static DeckViewValue Describe(DigitalSignature signature, string? id, bool isChanged)
    {
        return DeckContributor.Signature(signature, id, isChanged);
    }

    private static string Name<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        return JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    }

    private static DeckViewValue Object(List<KeyValuePair<string, DeckViewValue>> members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static DeckViewValue Flags<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        long bits = Convert.ToInt64(value, CultureInfo.InvariantCulture);
        return DeckViewValue.FromArray(Enum.GetValues<TEnum>()
            .Where(flag => Convert.ToInt64(flag, CultureInfo.InvariantCulture) is var bit and not 0 && (bits & bit) == bit)
            .Select(static flag => DeckViewValue.FromToken(Name(flag))));
    }

    private sealed class DeckContributor : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_security = new("security", DetailLevel.Outline, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_security];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            SecuritySettings? security = node.ExistingSecurity;
            bool isFull = builder.Detail >= DetailLevel.Full;
            var members = new List<KeyValuePair<string, DeckViewValue>>();
            if (PackageViewContributor.IsEncrypted(node))
            {
                members.Add(new("encrypted", DeckViewValue.FromBoolean(true)));
                if (isFull && security?.Encryption is { } encryption)
                {
                    members.Add(new("encryption", Encryption(encryption)));
                }
            }

            if (isFull)
            {
                WriteProtection(node, members);
            }

            if (PackageViewContributor.IsSigned(node))
            {
                members.Add(new("signed", DeckViewValue.FromBoolean(true)));
                if (isFull)
                {
                    members.Add(new("signatures", Signatures(node)));
                }
            }

            if (security?.Signatures.Queued.Count is > 0 and int queued)
            {
                members.Add(new("signaturesAtSave", DeckViewValue.FromInteger(queued)));
            }

            if (security?.SensitivityLabels is { Count: > 0 } labels)
            {
                members.Add(new("labels", isFull ? DeckViewValue.FromArray(labels.Select(Label)) : DeckViewValue.FromInteger(labels.Count)));
            }

            if (members.Count > 0)
            {
                _ = builder.Set(s_security, Object(members));
            }
        }

        private static DeckViewValue Encryption(EncryptionInfo encryption)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>
            {
                new("kind", DeckViewValue.FromToken(Name(encryption.Kind))),
                new("cipher", DeckViewValue.FromToken(encryption.Cipher)),
                new("keyBits", DeckViewValue.FromInteger(encryption.KeyBits)),
                new("hash", DeckViewValue.FromText(encryption.Hash)),
            };
            if (encryption.SpinCount is { } spinCount)
            {
                members.Add(new("spinCount", DeckViewValue.FromInteger(spinCount)));
            }

            members.Add(new("integrity", DeckViewValue.FromBoolean(encryption.HasIntegrity)));
            members.Add(new("weak", DeckViewValue.FromBoolean(EncryptionStrength.IsWeak(encryption))));
            return Object(members);
        }

        private static void WriteProtection(Presentation node, List<KeyValuePair<string, DeckViewValue>> members)
        {
            if (node.ExistingSecurity?.WriteProtection is { } protection)
            {
                members.Add(new("writeProtection", Object(
                [
                    new("algorithm", DeckViewValue.FromText(protection.AlgorithmName)),
                    new("legacyForm", DeckViewValue.FromBoolean(protection.IsLegacyForm)),
                    new("weak", DeckViewValue.FromBoolean(EncryptionStrength.IsWeak(protection))),
                ])));
            }

            if (node.ExistingProperties is not { } properties)
            {
                return;
            }

            if (DocSecurityMapper.GetReadOnlyRecommended(properties))
            {
                members.Add(new("readOnlyRecommended", DeckViewValue.FromBoolean(true)));
            }

            if (DocSecurityMapper.GetMarkedAsFinal(properties))
            {
                members.Add(new("markedAsFinal", DeckViewValue.FromBoolean(true)));
            }
        }

        private static DeckViewValue Signatures(Presentation node)
        {
            bool isChanged = node.LoadedVersion is not null && !node.IsContentAsLoaded;
            return DeckViewValue.FromArray(node.Security.Signatures
                .Where(static signature => signature.Kind != SignatureKind.VbaProject)
                .Take(MaxListed)
                .Select(signature => Signature(signature, node.Security.Signatures.IdOf(signature), isChanged)));
        }

        internal static DeckViewValue Signature(DigitalSignature signature, string? id, bool isChanged)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>();
            if (id is not null)
            {
                members.Add(new("id", DeckViewValue.FromText(id)));
            }

            members.Add(new("kind", DeckViewValue.FromToken(Name(signature.Kind))));
            if (signature.Certificate is { } certificate)
            {
                members.Add(new("subject", DeckViewValue.FromText(DistinguishedNameText.Format(certificate.SubjectName))));
                members.Add(new("issuer", DeckViewValue.FromText(DistinguishedNameText.Format(certificate.IssuerName))));
                members.Add(new("thumbprint", DeckViewValue.FromToken(certificate.Thumbprint)));
            }

            if (signature.SigningTime is { } time)
            {
                members.Add(new("signingTime", DeckViewValue.FromToken(ContentContributor.TimeToken(time))));
            }

            members.Add(new("validity", DeckViewValue.FromToken(Name(signature.Validity))));
            if (signature.Problems.Count > 0)
            {
                members.Add(new("problems", DeckViewValue.FromArray(
                    signature.Problems.Select(static problem => problem.Kind).Distinct().Take(MaxListed).Select(static kind => DeckViewValue.FromToken(Name(kind))))));
            }

            if (signature.SignatureAlgorithm.Length > 0)
            {
                members.Add(new("signatureAlgorithm", DeckViewValue.FromText(signature.SignatureAlgorithm)));
            }

            if (signature.DigestAlgorithm.Length > 0)
            {
                members.Add(new("digestAlgorithm", DeckViewValue.FromText(signature.DigestAlgorithm)));
            }

            if (signature.XadesLevel is { } level)
            {
                members.Add(new("xadesLevel", DeckViewValue.FromToken(Name(level))));
            }

            if (signature.UncoveredParts.Count > 0)
            {
                members.Add(new("uncoveredParts", DeckViewValue.FromInteger(signature.UncoveredParts.Count)));
            }

            if (isChanged)
            {
                members.Add(new("invalidatedByChanges", DeckViewValue.FromBoolean(true)));
            }

            return Object(members);
        }

        private static DeckViewValue Label(SensitivityLabel label)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>
            {
                new("id", DeckViewValue.FromToken(label.Id.ToString("D"))),
                new("siteId", DeckViewValue.FromToken(label.SiteId.ToString("D"))),
                new("method", DeckViewValue.FromToken(Name(label.Method))),
                new("enabled", DeckViewValue.FromBoolean(label.Enabled)),
            };
            if (label.ContentMarkings != ContentMarkings.None)
            {
                members.Add(new("contentMarkings", Flags(label.ContentMarkings)));
            }

            if (label.Removed)
            {
                members.Add(new("removed", DeckViewValue.FromBoolean(true)));
            }

            if (!string.IsNullOrEmpty(label.Name))
            {
                members.Add(new("name", DeckViewValue.FromText(label.Name)));
            }

            return Object(members);
        }
    }

    private sealed class OleContributor : DeckViewContributor<OleObjectFrame>
    {
        private static readonly DeckViewField s_oleRisk = new("oleRisk", DetailLevel.Full);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_oleRisk];

        protected override void ContributeCore(OleObjectFrame node, DeckViewNodeBuilder builder)
        {
            if (builder.Includes(s_oleRisk) && node.RiskFlagsForReading is not OleRiskFlags.None and OleRiskFlags flags)
            {
                _ = builder.Set(s_oleRisk, Flags(flags));
            }
        }
    }
}
