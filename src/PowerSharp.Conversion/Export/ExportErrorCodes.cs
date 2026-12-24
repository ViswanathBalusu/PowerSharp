// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Conversion.Export;

/// <summary>The error codes of export requests (spec 27 section 12.4). The catalog of the codes has their texts.</summary>
internal static class ExportErrorCodes
{
    /// <summary>The format does not exist, or its package is not there.</summary>
    internal const string UnknownFormat = "PSA2701";

    /// <summary>The selection is not valid or has no slide.</summary>
    internal const string Selection = "PSA2702";

    /// <summary>Options do not go with the profile or with each other.</summary>
    internal const string OptionConflict = "PSA2703";

    /// <summary>The target of the output is missing, or the host refuses it.</summary>
    internal const string OutputRefused = "PSA2704";

    /// <summary>A request has a secret in it, or the host has no secret for a reference.</summary>
    internal const string Secret = "PSA2705";

    /// <summary>An accessible file needs a language, a title or alternative texts that the presentation does not have.</summary>
    internal const string AccessibilityPrerequisite = "PSA2706";

    /// <summary>A font may not be embedded, and the request says that this is an error.</summary>
    internal const string FontNotEmbeddable = "PSA2707";

    /// <summary>The export failed while it wrote.</summary>
    internal const string Failed = "PSA2708";

    /// <summary>The export took more time or room than the host allows.</summary>
    internal const string OverBudget = "PSA2709";

    /// <summary>The host has nothing to sign with.</summary>
    internal const string NoSigning = "PSA2710";
}
