// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Suites.Ucd;

/// <summary>A line of <c>NormalizationTest.txt</c>: a text and its normalized forms (UAX #15).</summary>
/// <param name="Line">The line number in the file, from 1.</param>
/// <param name="Part">The number of the part of the file: 0 specific cases, 1 every character with a decomposition, 2 canonical order, 3 PRI 29.</param>
/// <param name="Source">The text, column 1.</param>
/// <param name="Nfc">Its NFC, column 2.</param>
/// <param name="Nfd">Its NFD, column 3.</param>
/// <param name="Nfkc">Its NFKC, column 4.</param>
/// <param name="Nfkd">Its NFKD, column 5.</param>
public sealed record NormalizationTestCase(int Line, int Part, string Source, string Nfc, string Nfd, string Nfkc, string Nfkd)
{
    /// <summary>Gets the five columns in the order of the file.</summary>
    public IReadOnlyList<string> Columns => [Source, Nfc, Nfd, Nfkc, Nfkd];
}
