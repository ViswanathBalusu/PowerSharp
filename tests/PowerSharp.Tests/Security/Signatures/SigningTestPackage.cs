// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>A small package for the tests that sign, with what they need to sign it, change it and verify it.</summary>
internal static class SigningTestPackage
{
    internal const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    internal const string CoreRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    internal const string OriginRelationship = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    internal const string SlideRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    internal const string LinkRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    internal const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    internal const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    internal const string CoreType = "application/vnd.openxmlformats-package.core-properties+xml";

    internal static readonly DateTimeOffset SigningTime = new(2026, 12, 20, 8, 5, 9, TimeSpan.Zero);

    /// <summary>A presentation with one slide that has an external link, and core properties.</summary>
    internal static byte[] Unsigned()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocument, "ppt/presentation.xml");
        builder.AddPackageRelationship(CoreRelationship, "docProps/core.xml");
        var presentation = new PowerSharp.Testing.Builders.OpcPart("/ppt/presentation.xml", PresentationType, "<p:presentation xmlns:p=\"urn:p\"/>"u8.ToArray());
        presentation.AddRelationship(SlideRelationship, "slides/slide1.xml");
        builder.AddPart(presentation);
        builder.AddPart("/ppt/slides/slide1.xml", SlideType, "<p:sld xmlns:p=\"urn:p\">text</p:sld>");
        builder.AddPart("/docProps/core.xml", CoreType, "<cp:coreProperties xmlns:cp=\"urn:cp\"/>");
        return Replace(
            builder.Build(),
            "ppt/slides/_rels/slide1.xml.rels",
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId7\" Type=\"" + LinkRelationship
                + "\" Target=\"https://example.com/?a=1&amp;b=2\" TargetMode=\"External\"/></Relationships>");
    }

    internal static byte[] Sign(byte[] package, params SignatureRequest[] requests)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), null, new FixedTime());
        var output = new MemoryStream();
        PackageSigner.Instance.Sign(new MemoryStream(package), requests, new ZipWriteOptions(), output, scope);
        return output.ToArray();
    }

    internal static IReadOnlyList<DigitalSignature> Verify(byte[] package, params X509Certificate2[] trusted)
    {
        using OperationScope scope = TestSignatureBuilder.Scope(out _);
        using var opened = OpcPackage.Open(new MemoryStream(package), new PackageReadOptions(), scope);
        return SignatureVerifier.Verify(opened, Trusting(trusted), scope);
    }

    internal static VerificationOptions Trusting(params X509Certificate2[] trusted)
    {
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.AddRange(trusted);
        return new VerificationOptions { ChainPolicy = policy, VerificationTime = new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero) };
    }

    internal static string? Read(byte[] package, string item)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        if (zip.GetEntry(item) is not { } entry)
        {
            return null;
        }

        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    internal static byte[] Replace(byte[] package, string item, string content)
    {
        var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(item)?.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(item).Open());
            writer.Write(content);
        }

        return stream.ToArray();
    }

    internal static XmlDocument Signature(byte[] package, int number = 1)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.LoadXml(Read(package, "_xmlsignatures/sig" + number + ".xml")!);
        return document;
    }

    internal static XmlNamespaceManager Names(XmlDocument document)
    {
        var names = new XmlNamespaceManager(document.NameTable);
        names.AddNamespace("ds", TestSignatureBuilder.Dsig);
        names.AddNamespace("xd", TestSignatureBuilder.Xades);
        names.AddNamespace("m", TestSignatureBuilder.Mdssi);
        names.AddNamespace("o", TestSignatureBuilder.Digsig);
        return names;
    }

    internal static string[] Select(XmlDocument document, string xpath)
    {
        return [.. document.SelectNodes(xpath, Names(document))!.Cast<XmlNode>().Select(static node => node.NodeType == XmlNodeType.Attribute ? node.Value! : node.InnerText)];
    }

    internal sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return SigningTime;
        }
    }
}
