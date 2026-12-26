// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Security.Signatures;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The fields of the deck node about the file that it was read from: <c>format</c> and <c>loadReport</c> at <see cref="DetailLevel.Outline"/> (spec 21 section 12.1, FR-PPTX-300)
/// and <c>package</c> at <see cref="DetailLevel.Full"/> (spec 06 section 12.1, FR-PKG-500).
/// </summary>
/// <remarks>
/// <para>
/// <c>format</c> is there only when it says something: a deck that was created, and one from an ordinary transitional <c>.pptx</c> without macros, encryption and signatures, have none, and in
/// the object a flag that is false is left out. The field <c>sourceFormat</c> says it for a file of another format, so that it has <c>format</c> only for a flag. <c>loadReport</c> is there when the load repaired something, <c>package</c> when the deck comes from an Office Open XML package.
/// </para>
/// <para>Names of parts, content types and targets are written by whoever made the file, so they are document text (spec 38 section 5.4).</para>
/// </remarks>
internal sealed class PackageViewContributor : DeckViewContributor<Presentation>
{
    /// <summary>How many external targets are listed; the count says how many there are.</summary>
    internal const int MaxExternalRelationships = 50;

    private static readonly DeckViewField s_format = new("format", DetailLevel.Outline);
    private static readonly DeckViewField s_loadReport = new("loadReport", DetailLevel.Outline, DeckViewFieldKind.DocumentText);
    private static readonly DeckViewField s_package = new("package", DetailLevel.Full, DeckViewFieldKind.DocumentText);

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_format, s_loadReport, s_package];

    /// <summary>Gets whether the presentation has a VBA project; one that was not opened stays so.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>Whether it has one.</returns>
    internal static bool HasVbaProject(Presentation presentation)
    {
        return presentation.IsVbaProjectUntouched || presentation.VbaProject is not null;
    }

    /// <summary>Gets whether a save encrypts the presentation, or refuses to write it without a decision.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>Whether the document is protected.</returns>
    internal static bool IsEncrypted(Presentation presentation)
    {
        return presentation.ExistingSecurity is { HasPassword: true } or { WasEncryptedToOpenPgp: true };
    }

    /// <summary>Gets whether the file that the presentation was read from is signed and its signatures were not removed.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>Whether it has signatures.</returns>
    internal static bool IsSigned(Presentation presentation)
    {
        Security.SignatureCollection? signatures = presentation.ExistingSecurity?.Signatures;
        if (presentation.OdfSource is { SignatureFiles: > 0 } || presentation.PptSource is { HasSignatures: true })
        {
            return signatures?.LeavesFileSignatures != false;
        }

        return signatures is not { IsCleared: true }
            && presentation.SourcePackage is { } source
            && SignatureSaveStage.IsSigned(source.Package)
            && (signatures is not { RemovesParts: true } || signatures.Any(static signature => signature.Part is not null));
    }

    protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
    {
        Format(node, builder);
        if (node.LoadReport.Repairs is { Count: > 0 } repairs)
        {
            _ = builder.Set(s_loadReport, DeckViewValue.FromObject(new DeckViewObject([new("repairs", DeckViewValue.FromArray(repairs.Select(Repair)))])));
        }

        if (builder.Includes(s_package) && node.SourcePackage is { } source)
        {
            _ = builder.Set(s_package, Package(node, source));
        }
    }

    private static void Format(Presentation node, DeckViewNodeBuilder builder)
    {
        if (node.SourceFormat is not { } format || format == DocumentFormat.Unknown)
        {
            return;
        }

        var members = new List<KeyValuePair<string, DeckViewValue>> { new("sourceFormat", DeckViewValue.FromToken(NameOf(format))) };
        if (node.SourceConformance is { } conformance and not OoxmlConformance.Transitional)
        {
            members.Add(new("conformance", DeckViewValue.FromToken(JsonNamingPolicy.CamelCase.ConvertName(conformance.ToString()))));
        }

        Flag("macroEnabled", format is DocumentFormat.Pptm or DocumentFormat.Ppsm or DocumentFormat.Potm);
        Flag("hasVba", HasVbaProject(node));
        Flag("encrypted", IsEncrypted(node));
        Flag("signed", IsSigned(node));
        if (members.Count > 1 || format is DocumentFormat.Pptm or DocumentFormat.Ppsx or DocumentFormat.Ppsm or DocumentFormat.Potx or DocumentFormat.Potm or DocumentFormat.PptxFlatXml)
        {
            _ = builder.Set(s_format, DeckViewValue.FromObject(new DeckViewObject(members)));
        }

        void Flag(string name, bool value)
        {
            if (value)
            {
                members.Add(new(name, DeckViewValue.FromBoolean(true)));
            }
        }
    }

    // The names are the extensions of the files, as sourceFormat has them.
    private static string NameOf(DocumentFormat format)
    {
        return format == DocumentFormat.PptxFlatXml ? "xml" : JsonNamingPolicy.CamelCase.ConvertName(format.ToString());
    }

    private static DeckViewValue Repair(LoadRepair repair)
    {
        return DeckViewValue.FromObject(new DeckViewObject(
        [
            new("code", DeckViewValue.FromToken(repair.Code.Value)),
            new("part", DeckViewValue.FromText(repair.PartName)),
            new("count", DeckViewValue.FromInteger(repair.Occurrences)),
        ]));
    }

    private static DeckViewValue Package(Presentation node, PptxSourcePackage source)
    {
        OpcPackage package = source.Package;
        long bytes = 0;
        foreach (OpcPart part in package.Parts)
        {
            bytes += part.Length ?? 0;
        }

        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            new("format", DeckViewValue.FromToken(NameOf(node.SourceFormat ?? DocumentFormat.Unknown))),
            new("conformance", DeckViewValue.FromToken(JsonNamingPolicy.CamelCase.ConvertName((node.SourceConformance ?? OoxmlConformance.Transitional).ToString()))),
            new("parts", DeckViewValue.FromInteger(package.Parts.Count)),
            new("uncompressedBytes", DeckViewValue.FromInteger(bytes)),
        };
        if (node.PreservedContent.Parts is { Count: > 0 } preserved)
        {
            // The inventory follows the relationships, whose order differs between the editions a package is saved in.
            members.Add(new("preservedParts", DeckViewValue.FromArray(preserved.OrderBy(static part => part.PartName, StringComparer.Ordinal).Select(static part =>
                DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("name", DeckViewValue.FromText(part.PartName)),
                    new("contentType", DeckViewValue.FromText(part.ContentType)),
                    new("bytes", part.Bytes is { } size ? DeckViewValue.FromInteger(size) : DeckViewValue.Null),
                ]))))));
        }

        // The list is that of the presentation now: a link that an edit removed is not in it, one that an edit added is.
        IReadOnlyList<ExternalResourceInfo> external = node.GetExternalResources();
        if (external.Count > 0)
        {
            members.Add(new("externalRelationshipCount", DeckViewValue.FromInteger(external.Count)));
            members.Add(new("externalRelationships", DeckViewValue.FromArray(external.Take(MaxExternalRelationships).Select(External))));
        }

        Flag("signed", IsSigned(node));
        Flag("zip64", package.UsesZip64);
        Flag("recovered", package.WasRecovered);
        return DeckViewValue.FromObject(new DeckViewObject(members));

        void Flag(string name, bool value)
        {
            if (value)
            {
                members.Add(new(name, DeckViewValue.FromBoolean(true)));
            }
        }
    }

    private static DeckViewValue External(ExternalResourceInfo resource)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>();
        if (resource.OwnerRef is { } owner && ElementRef.TryParse(owner, out ElementRef? reference))
        {
            members.Add(new("sourceRef", DeckViewValue.FromRef(reference)));
        }
        else if (resource.SourcePartName is { } part)
        {
            members.Add(new("part", DeckViewValue.FromText(part)));
        }

        members.Add(new("type", DeckViewValue.FromToken(resource.IsHyperlink ? "hyperlink" : JsonNamingPolicy.CamelCase.ConvertName(resource.Kind.ToString()))));
        members.Add(new("target", DeckViewValue.FromText(resource.Target)));
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }
}
