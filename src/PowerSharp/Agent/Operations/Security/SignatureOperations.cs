// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Operations.Security;

/// <summary>Signs the deck at the next save with a certificate of the host (<c>signPresentation</c>, spec 32 section 12.2). The operation names the certificate and never has it.</summary>
public sealed record SignPresentationOperation() : DeckOperation("signPresentation")
{
    /// <summary>Gets the name of the certificate that the host holds.</summary>
    public required string CertificateRef { get; init; }

    /// <summary>Gets the purpose of the signature, at most 1,024 characters.</summary>
    public string? Comments { get; init; }

    /// <summary>Gets <c>baselineB</c>, the default, or <c>baselineT</c> with a time stamp, which needs a service of the host.</summary>
    public string? XadesLevel { get; init; }

    /// <summary>Gets <c>auto</c>, the default, which goes by the key; <c>rsaPss</c> or <c>ecdsa</c>.</summary>
    public string? Algorithm { get; init; }
}

/// <summary>Removes signatures at the next save (<c>removeSignatures</c>).</summary>
public sealed record RemoveSignaturesOperation() : DeckOperation("removeSignatures")
{
    /// <summary>Gets the IDs of the signatures, which the deck view and <c>verifySignatures</c> give.</summary>
    public IReadOnlyList<string>? SignatureIds { get; init; }

    /// <summary>Gets whether all signatures are removed, those that wait for the next save too.</summary>
    public bool? All { get; init; }
}

/// <summary>Verifies the signatures of the loaded document (<c>verifySignatures</c>) without the network.</summary>
public sealed record VerifySignaturesOperation() : DeckOperation("verifySignatures");

internal static class SignatureOperations
{
    internal const string NoTimestamps = "PSA3207";
    internal const int MaxComments = 1_024;

    private const string BaselineT = "baselineT";
    private const string RsaPss = "rsaPss";
    private const string Ecdsa = "ecdsa";
    private const int MaxListed = 100;

    internal static readonly string[] Levels = ["baselineB", BaselineT];
    internal static readonly string[] Algorithms = ["auto", RsaPss, Ecdsa];

    internal static void ValidateSign(SignPresentationOperation operation, ValidationContext context)
    {
        using X509Certificate2? certificate = context.Host.References.ResolveCertificate(context, "/certificateRef", operation.CertificateRef, requirePrivateKey: true);
        if (PasswordOperations.CheckName(operation.Algorithm, Algorithms, "/algorithm", context) && certificate is not null)
        {
            CheckKey(operation.Algorithm, certificate, context);
        }

        if (PasswordOperations.CheckName(operation.XadesLevel, Levels, "/xadesLevel", context) && operation.XadesLevel == BaselineT && context.Host.Timestamps is null)
        {
            context.Report(NoTimestamps, "/xadesLevel", "The host has no time stamp service.", null, [Levels[0]], BaselineT, "Use baselineB.");
        }

        if (operation.Comments is { Length: > MaxComments } comments)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/comments", "The comment is too long.", null, ["at most 1024 characters"], comments.Length.ToString(CultureInfo.InvariantCulture), "Give a shorter comment.");
        }
    }

    internal static void ApplySign(SignPresentationOperation operation, ApplyContext context)
    {
        X509Certificate2 certificate = context.Host.Certificates?.GetCertificate(operation.CertificateRef) ?? throw new InvalidOperationException("The host does not give the certificate any more.");

        // The certificate is needed at the save, and again when an undo brings the request back.
        SecuritySettings security = context.Presentation.Security;
        security.Hold(certificate);
        bool hasTimestamp = operation.XadesLevel == BaselineT;
        security.Signatures.Add(new SignatureRequest(certificate)
        {
            Comments = operation.Comments,
            Algorithm = operation.Algorithm switch
            {
                RsaPss => SignatureAlgorithmChoice.RsaPss,
                Ecdsa => SignatureAlgorithmChoice.Ecdsa,
                _ => SignatureAlgorithmChoice.Auto,
            },
            Level = hasTimestamp ? PowerSharp.Security.XadesLevel.BaselineT : PowerSharp.Security.XadesLevel.BaselineB,
            TimestampClient = hasTimestamp ? context.Host.Timestamps : null,
        });
        context.ReportChanged(ElementRef.Deck);
    }

    internal static void ValidateRemove(RemoveSignaturesOperation operation, ValidationContext context)
    {
        if (operation.All == true == operation.SignatureIds is { Count: > 0 })
        {
            context.Report(
                PsaCodes.ValueOutOfRange,
                "/signatureIds",
                "Name signatures, or set all to true, and not both.",
                null,
                ["signatureIds", "all: true"],
                null,
                "Give one of the two.");
            return;
        }

        if (operation.SignatureIds is not { Count: > 0 } ids)
        {
            return;
        }

        string[] known = [.. OfFile(context.Presentation).Select(static item => item.Id)];
        for (int i = 0; i < ids.Count; i++)
        {
            if (!known.Contains(ids[i], StringComparer.Ordinal))
            {
                context.Report(
                    PsaCodes.UnknownTarget,
                    "/signatureIds/" + i.ToString(CultureInfo.InvariantCulture),
                    "The document has no signature with this ID.",
                    null,
                    [.. known.Take(MaxListed).Select(static id => MessageText.Sanitize(id))],
                    MessageText.Sanitize(ids[i]),
                    "Take the ID from verifySignatures.");
            }
        }
    }

    internal static void ApplyRemove(RemoveSignaturesOperation operation, ApplyContext context)
    {
        SignatureCollection signatures = context.Presentation.Security.Signatures;
        (string Id, DigitalSignature Signature)[] present = [.. OfFile(context.Presentation)];
        if (operation.All == true)
        {
            // A signature that cannot be read is in no list, so nothing decides here whether there is one.
            signatures.Clear();
        }
        else
        {
            foreach (string id in operation.SignatureIds!.Distinct(StringComparer.Ordinal))
            {
                signatures.Remove(present.First(item => item.Id == id).Signature);
            }
        }

        context.ReportChanged(ElementRef.Deck);
    }

    internal static void ApplyVerify(VerifySignaturesOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        SignatureCollection signatures = presentation.Security.Signatures;
        bool isChanged = presentation.LoadedVersion is not null && !presentation.IsContentAsLoaded;
        IReadOnlyList<DigitalSignature> results = signatures.Verify();
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            new("signatures", DeckViewValue.FromArray(results
                .Take(MaxListed)
                .Select(signature => SecurityDeckViewContributor.Describe(signature, signatures.IdOf(signature), isChanged && signature.Kind != SignatureKind.VbaProject)))),
        };
        if (results.Count > MaxListed)
        {
            members.Add(new("omitted", DeckViewValue.FromInteger(results.Count - MaxListed)));
        }

        if (signatures.Queued.Count > 0)
        {
            members.Add(new("signaturesAtSave", DeckViewValue.FromInteger(signatures.Queued.Count)));
        }

        context.ReportData(JsonElement.Parse(DeckViewJsonContext.Write(DeckViewValue.FromObject(new DeckViewObject(members)))));
    }

    // The signature of the VBA project belongs to the project, which the operations on macros change.
    private static IEnumerable<(string Id, DigitalSignature Signature)> OfFile(Presentation presentation)
    {
        SignatureCollection signatures = presentation.Security.Signatures;
        foreach (DigitalSignature signature in signatures)
        {
            if (signature.Kind != SignatureKind.VbaProject && signatures.IdOf(signature) is { } id)
            {
                yield return (id, signature);
            }
        }
    }

    private static void CheckKey(string? algorithm, X509Certificate2 certificate, ValidationContext context)
    {
        using RSA? rsa = certificate.GetRSAPublicKey();
        using ECDsa? ecdsa = certificate.GetECDsaPublicKey();
        string? found = rsa is not null ? "RSA" : ecdsa is not null ? "ECDSA" : null;
        string? expected = algorithm switch
        {
            RsaPss => "RSA",
            Ecdsa => "ECDSA",
            _ => null,
        };
        if (found is null || (expected is not null && expected != found))
        {
            context.Report(
                SecretReferenceResolver.UnknownCertificate,
                "/certificateRef",
                "The key of the certificate does not fit the algorithm.",
                null,
                expected is null ? ["RSA", "ECDSA"] : [expected],
                found,
                found is null ? "Name a certificate with an RSA or ECDSA key." : "Use auto.");
        }
    }
}
