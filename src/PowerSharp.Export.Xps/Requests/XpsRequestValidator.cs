// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Xps.Writer;

namespace PowerSharp.Export.Xps.Requests;

/// <summary>Checks an XPS request against its target, and says which fonts stop an export (spec 28 section 12.2, FR-XPS-111).</summary>
internal static class XpsRequestValidator
{
    /// <summary>The variant is not the one of the extension.</summary>
    internal const string VariantCode = "PSA2801";

    /// <summary>A font may not be embedded, and the request says that this is an error.</summary>
    internal const string FontCode = "PSA2802";

    /// <summary>Sets the variant of the extension of the target when the request has none, and refuses one that the extension contradicts (FR-XPS-002, FR-XPS-102).</summary>
    /// <param name="options">The options of the request.</param>
    /// <param name="target">The target, or <see langword="null"/> for a dry run without one.</param>
    /// <param name="errors">Gets the error.</param>
    /// <returns>The options with their variant.</returns>
    public static XpsExportOptions ResolveVariant(XpsExportOptions options, string? target, ICollection<OpError> errors)
    {
        if (VariantOf(target) is not { } implied)
        {
            return options;
        }

        if (!options.IsVariantSet)
        {
            return options with { Variant = implied };
        }

        if (options.Variant != implied)
        {
            string name = NameOf(implied);
            errors.Add(ExportRequestJson.Error(
                VariantCode, "/xps/variant", "The extension of the target is the one of the other variant.", [name], NameOf(options.Variant),
                "The extension " + XpsVariantInfo.Get(implied).FileExtension + " stands for " + name + ". Leave variant out, or use a target that ends in " + XpsVariantInfo.Get(options.Variant).FileExtension + "."));
        }

        return options;
    }

    /// <summary>Gets the media type and the extension of the files of a variant (FR-XPS-113).</summary>
    public static (string MediaType, string Extension) FileOf(XpsVariant variant)
    {
        var info = XpsVariantInfo.Get(variant);
        return (info.PackageMediaType, info.FileExtension);
    }

    private static XpsVariant? VariantOf(string? target)
    {
        foreach ((_, XpsVariant variant) in XpsRequestMapper.Variants)
        {
            if (target?.EndsWith(XpsVariantInfo.Get(variant).FileExtension, StringComparison.OrdinalIgnoreCase) == true)
            {
                return variant;
            }
        }

        return null;
    }

    private static string NameOf(XpsVariant variant)
    {
        return XpsRequestMapper.Variants.First(item => item.Value == variant).Name;
    }
}
