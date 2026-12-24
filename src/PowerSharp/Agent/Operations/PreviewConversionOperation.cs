// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The save options of a <see cref="PreviewConversionOperation"/> (<c>pptSaveOptions</c>, spec 22 section 12.2). A member that is left out keeps the default of
/// <see cref="PptSaveOptions"/>.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PreviewConversionOptions
{
    /// <summary>Gets <see cref="PptSaveOptions.RootStorageClassId"/> as the text of a GUID.</summary>
    public string? RootStorageClassId { get; init; }

    /// <summary>Gets <see cref="PptSaveOptions.WriteRoundTripRecords"/>.</summary>
    public bool? WriteRoundTripRecords { get; init; }

    /// <summary>Gets <see cref="PptSaveOptions.WriteLegacyAnimation"/>.</summary>
    public bool? WriteLegacyAnimation { get; init; }

    /// <summary>Gets <see cref="PptSaveOptions.CompressMetafiles"/>.</summary>
    public bool? CompressMetafiles { get; init; }

    /// <summary>Gets <see cref="PptSaveOptions.CompressEmbeddedStorages"/>.</summary>
    public bool? CompressEmbeddedStorages { get; init; }

    /// <summary>Gets <see cref="PptSaveOptions.WriteThumbnail"/>.</summary>
    public bool? WriteThumbnail { get; init; }

    /// <summary>Gets <see cref="PptSaveOptions.EmbedFonts"/>.</summary>
    public bool? EmbedFonts { get; init; }

    /// <summary>Gets <see cref="PptSaveOptions.PreserveDowngradedOoxml"/>.</summary>
    public bool? PreserveDowngradedOoxml { get; init; }

    /// <summary>Gets <see cref="PptSaveOptions.LossPolicy"/>: <c>approximateAndReport</c>, <c>dropAndReport</c> or <c>fail</c>. An OpenDocument format takes only this option.</summary>
    public string? LossPolicy { get; init; }
}

/// <summary>
/// Returns the report of what a save to an old PowerPoint or an OpenDocument format would lose or approximate, as <see cref="PptConversion.Preview(Presentation, DocumentFormat, PptSaveOptions, System.Threading.CancellationToken)"/>
/// gives it (spec 22 section 12.2, FR-PPT-501). It writes nothing and changes nothing; the report is the data of the result.
/// </summary>
public sealed record PreviewConversionOperation() : DeckOperation("previewConversion")
{
    /// <summary>Gets the format: <c>ppt</c>, <c>pps</c>, <c>pot</c>, <c>odp</c>, <c>otp</c> or <c>fodp</c>.</summary>
    public required string Format { get; init; }

    /// <summary>Gets the options of the save, or <see langword="null"/> for the defaults.</summary>
    public PreviewConversionOptions? Options { get; init; }
}

internal static class PreviewConversionOperations
{
    private const string UnknownFormat = "PSA2201";
    private const string InvalidPptOption = "PSA2202";
    private const string InvalidOdpOption = "PSA2301";

    internal static readonly string[] FormatNames = ["ppt", "pps", "pot", "odp", "otp", "fodp"];
    internal static readonly string[] PolicyNames = ["approximateAndReport", "dropAndReport", "fail"];
    private static readonly DocumentFormat[] s_formats = [DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot, DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp];

    public static void Validate(PreviewConversionOperation operation, ValidationContext context)
    {
        int format = Array.IndexOf(FormatNames, operation.Format);
        if (format < 0)
        {
            string found = MessageText.Sanitize(operation.Format);
            context.Report(UnknownFormat, "/format", "'" + found + "' is not a format that a conversion can be previewed for.", null, FormatNames, found, "Use one of the listed formats.");
        }

        if (operation.Options is not { } options)
        {
            return;
        }

        bool isOpenDocument = format >= 3;
        if (options.LossPolicy is { } policy && !PolicyNames.Contains(policy, StringComparer.Ordinal))
        {
            string found = MessageText.Sanitize(policy);
            context.Report(isOpenDocument ? InvalidOdpOption : InvalidPptOption, "/options/lossPolicy", "'" + found + "' is not a loss policy.", null, PolicyNames, found, "Use one of the listed policies.");
        }

        if (isOpenDocument)
        {
            foreach (string name in PptOnly(options))
            {
                context.Report(InvalidOdpOption, "/options/" + name, "The option " + name + " is one of the PowerPoint 97-2003 formats; the format " + operation.Format + " does not have it.", null, ["lossPolicy"], name, "Remove the option.");
            }
        }
        else if (options.RootStorageClassId is { } id && !Guid.TryParse(id, out _))
        {
            context.Report(InvalidPptOption, "/options/rootStorageClassId", "The class identifier of the root storage is not a GUID.", null, ["a GUID, such as 64818d10-4f9b-11cf-86ea-00aa00b929e8"], MessageText.Sanitize(id), "Give a GUID, or leave the option out.");
        }
    }

    public static void Apply(PreviewConversionOperation operation, ApplyContext context)
    {
        ConversionReport report = PptConversion.Preview(
            context.Presentation,
            s_formats[Array.IndexOf(FormatNames, operation.Format)],
            ToOptions(operation.Options),
            context.Scope.Cancellation);
        context.ReportData(JsonElement.Parse(report.ToJson()));
    }

    internal static PptSaveOptions ToOptions(PreviewConversionOptions? options)
    {
        var defaults = new PptSaveOptions();
        return options is null
            ? defaults
            : defaults with
            {
                RootStorageClassId = options.RootStorageClassId is { } id ? Guid.Parse(id) : defaults.RootStorageClassId,
                WriteRoundTripRecords = options.WriteRoundTripRecords ?? defaults.WriteRoundTripRecords,
                WriteLegacyAnimation = options.WriteLegacyAnimation ?? defaults.WriteLegacyAnimation,
                CompressMetafiles = options.CompressMetafiles ?? defaults.CompressMetafiles,
                CompressEmbeddedStorages = options.CompressEmbeddedStorages ?? defaults.CompressEmbeddedStorages,
                WriteThumbnail = options.WriteThumbnail ?? defaults.WriteThumbnail,
                EmbedFonts = options.EmbedFonts ?? defaults.EmbedFonts,
                PreserveDowngradedOoxml = options.PreserveDowngradedOoxml ?? defaults.PreserveDowngradedOoxml,
                LossPolicy = Array.IndexOf(PolicyNames, options.LossPolicy) switch
                {
                    1 => ConversionLossPolicy.DropAndReport,
                    2 => ConversionLossPolicy.Fail,
                    _ => ConversionLossPolicy.ApproximateAndReport,
                },
            };
    }

    private static IEnumerable<string> PptOnly(PreviewConversionOptions options)
    {
        (string Name, bool IsSet)[] members =
        [
            ("rootStorageClassId", options.RootStorageClassId is not null),
            ("writeRoundTripRecords", options.WriteRoundTripRecords is not null),
            ("writeLegacyAnimation", options.WriteLegacyAnimation is not null),
            ("compressMetafiles", options.CompressMetafiles is not null),
            ("compressEmbeddedStorages", options.CompressEmbeddedStorages is not null),
            ("writeThumbnail", options.WriteThumbnail is not null),
            ("embedFonts", options.EmbedFonts is not null),
            ("preserveDowngradedOoxml", options.PreserveDowngradedOoxml is not null),
        ];
        return members.Where(static member => member.IsSet).Select(static member => member.Name);
    }
}
