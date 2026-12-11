// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Unicode;

/// <summary>
/// A Unicode normalization form (UAX #15). It is not <c>System.Text.NormalizationForm</c> so that the result never depends on the
/// platform's ICU or NLS data.
/// </summary>
public enum UnicodeNormalizationForm
{
    /// <summary>Canonical decomposition followed by canonical composition.</summary>
    Nfc = 0,

    /// <summary>Canonical decomposition.</summary>
    Nfd = 1,

    /// <summary>Compatibility decomposition followed by canonical composition.</summary>
    Nfkc = 2,

    /// <summary>Compatibility decomposition.</summary>
    Nfkd = 3,
}
