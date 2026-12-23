// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>What the import does with the permissions of an encrypted PDF file (spec 31 FR-IMP-087, FR-IMP-088).</summary>
public enum PdfPermissionPolicy
{
    /// <summary>An import that the permissions deny fails.</summary>
    Honor = 0,

    /// <summary>The caller asserts the right to import; the report names the permissions that were overridden.</summary>
    Ignore,
}
