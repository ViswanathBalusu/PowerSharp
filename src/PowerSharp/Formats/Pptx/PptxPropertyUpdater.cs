// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The property updater of the PPTX family (spec 21 section 6.12, FR-PPTX-261): every ZIP entry is copied with its compressed bytes, in the
/// order of the archive, except the property parts that the edit changed and, when a property part is added, <c>[Content_Types].xml</c> and
/// <c>_rels/.rels</c>. New parts follow the last <c>docProps/</c> entry. A flat OPC document has no entries; it is saved by the package.
/// </summary>
internal sealed class PptxPropertyUpdater : IPropertyUpdater
{
    private const string ContentTypesItem = "[Content_Types].xml";
    private const string PackageRelationshipsItem = "_rels/.rels";
    private const string PropertiesFolder = "docProps/";

    /// <summary>Gets the instance; it has no state.</summary>
    internal static PptxPropertyUpdater Instance { get; } = new();

    public IReadOnlyList<DocumentFormat> Formats => PptxInspector.Instance.Formats;

    public void Update(InspectionContext context, DocumentProperties properties, Stream output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(output);
        if (context.Encryption.IsEncrypted)
        {
            UpdateEncrypted(context, properties, output);
            return;
        }

        var replaced = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var added = new List<(string Item, byte[] Content)>();
        using (OpcPackage package = PptxInspector.Open(context))
        {
            Plan(context, package, properties, replaced, added);
            if (context.Format == DocumentFormat.PptxFlatXml)
            {
                SaveFlat(context, package, replaced, added, output);
                return;
            }
        }

        ZipPatcher.Rewrite(
            context.Source,
            output,
            replaced.ToDictionary(static entry => entry.Key, static entry => new ReadOnlyMemory<byte>(entry.Value), StringComparer.OrdinalIgnoreCase),
            [.. added.Select(static entry => KeyValuePair.Create(entry.Item, new ReadOnlyMemory<byte>(entry.Content)))],
            PropertiesFolder,
            context.Scope);
    }

    // FR-DOM-308: the package is decrypted with the password that the dispatcher verified, updated like any other, and encrypted again with the kind and the parameters it had (FR-SEC-008). The plain
    // package follows the policy of a blob store (FR-SEC-009).
    private void UpdateEncrypted(InspectionContext context, DocumentProperties properties, Stream output)
    {
        SecretValue password = context.Password ?? throw new ArgumentException("The context of an encrypted document has no password.", nameof(context));
        using var blobs = new BlobStore(BlobStoreOptions.Default, context.Scope.Diagnostics);
        using DecryptedPackage decrypted = EncryptedPackageOpener.TryDecrypt(context.Source, new LoadOptions { Password = password }, context.Format, blobs, context.Scope)
            ?? throw new ArgumentException("The document is not an encrypted OOXML package.", nameof(context));
        using Stream plain = blobs.Get(decrypted.Package).OpenRead();
        var format = PresentationInspection.ToDocumentFormat(FormatDetector.Detect(plain, fileName: null, context.Scope).Format, EncryptedContainerInfo.NotEncrypted);
        plain.Position = 0;
        InspectionContext inner = context with { Source = plain, Format = format, Encryption = EncryptedContainerInfo.NotEncrypted, Password = null };
        using (OpcPackage package = PptxInspector.Open(inner))
        {
            if (PptxInspector.IsSigned(package))
            {
                PropertyUpdater.ReportSignatureInvalidated(context.Scope.Diagnostics);
            }
        }

        plain.Position = 0;
        using var updated = new PackageSpool(blobs);
        Update(inner, properties, updated);
        var security = new SecuritySettings();
        security.RecordLoaded(decrypted.Encryption, decrypted.Password);
        try
        {
            EncryptedContainerWriter.Write(updated, format, security, output, context.Scope);
        }
        finally
        {
            security.Release();
        }
    }

    // Serializes each property part as the document has it and as the edit left it; only a part whose two forms differ is written. The package
    // gets the added parts and relationships, so that its content types and relationships can be written from it.
    private static void Plan(
        InspectionContext context,
        OpcPackage package,
        DocumentProperties edited,
        Dictionary<string, byte[]> replaced,
        List<(string Item, byte[] Content)> added)
    {
        DocumentProperties original = PptxInspector.ReadProperties(context, package);
        OoxmlConformance conformance = ConformanceDetector.Detect(package);
        ConformanceClass conformanceClass = ConformanceDetector.ToClass(conformance);
        bool relationshipsChanged = false;
        bool partsAdded = false;
        foreach (PartKind kind in (PartKind[])[PartKind.CoreProperties, PartKind.ExtendedProperties, PartKind.CustomProperties])
        {
            PptxPartRow row = PptxPartTable.Get(kind);
            Relationship? relationship = package.Relationships.FirstOrDefault(
                candidate => candidate.TargetMode == TargetMode.Internal && CommentPartsWiring.KindOf(candidate) == kind);
            OpcPart? part = PptxInspector.Target(package, package.Relationships, kind);
            PartName name = part?.Name ?? relationship?.ResolvedTarget ?? Free(package, row.NamePattern!);
            byte[] after = Serialize(kind, edited, context, conformance, name.Value);
            if (part is not null)
            {
                if (!after.AsSpan().SequenceEqual(Serialize(kind, original, context, conformance, name.Value)))
                {
                    replaced[name.ToZipItemName()] = after;
                }

                continue;
            }

            if (after.AsSpan().SequenceEqual(Serialize(kind, new DocumentProperties(), context, conformance, name.Value)))
            {
                continue;
            }

            _ = package.AddPart(name, row.WriteContentType!);
            partsAdded = true;
            added.Add((name.ToZipItemName(), after));
            if (relationship is null)
            {
                _ = package.Relationships.AddInternal(row.GetRelationshipTypes(ConformanceClass.Transitional)[0], name);
                relationshipsChanged = true;
            }
        }

        if (context.Format == DocumentFormat.PptxFlatXml)
        {
            return;
        }

        if (partsAdded)
        {
            using var types = new MemoryStream();
            ContentTypesWriter.Write(package.ContentTypes.Defaults, package.ContentTypes.Overrides, types);
            replaced[ContentTypesItem] = types.ToArray();
        }

        if (relationshipsChanged)
        {
            using var relationships = new MemoryStream();
            _ = RelationshipsWriter.Write(package.Relationships, relationships, conformanceClass);
            replaced[PackageRelationshipsItem] = relationships.ToArray();
        }
    }

    private static PartName Free(OpcPackage package, string pattern)
    {
        var name = PartName.Parse(pattern);
        for (int number = 1; package.GetPart(name) is not null; number++)
        {
            string stem = pattern[..pattern.LastIndexOf('.')];
            name = PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"{stem}{number}.xml"));
        }

        return name;
    }

    private static byte[] Serialize(PartKind kind, DocumentProperties properties, InspectionContext context, OoxmlConformance conformance, string partName)
    {
        using var output = new MemoryStream();
        switch (kind)
        {
            case PartKind.CoreProperties:
                CorePropertiesMapper.Write(properties.Core, output);
                break;
            case PartKind.ExtendedProperties:
                ExtendedPropertiesMapper.Write(properties.Extended, context.Scope, output, conformance, partName);
                break;
            default:
                CustomPropertiesMapper.Write(properties, context.Scope, output, conformance, partName);
                break;
        }

        return output.ToArray();
    }

    private static void SaveFlat(
        InspectionContext context,
        OpcPackage package,
        Dictionary<string, byte[]> replaced,
        List<(string Item, byte[] Content)> added,
        Stream output)
    {
        foreach (OpcPart part in package.Parts.ToArray())
        {
            string item = part.Name.ToZipItemName();
            byte[]? content = replaced.GetValueOrDefault(item) ?? added.Find(entry => string.Equals(entry.Item, item, StringComparison.OrdinalIgnoreCase)).Content;
            if (content is not null)
            {
                using Stream target = part.OpenWrite();
                target.Write(content);
            }
        }

        package.Save(output, new PackageWriteOptions { Conformance = ConformanceDetector.ToClass(ConformanceDetector.Detect(package)) }, null, context.Scope);
    }
}
