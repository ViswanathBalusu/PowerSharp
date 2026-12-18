// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Xps;

/// <summary>The edition of the XPS format that an export writes (spec 28 section 6.1, FR-XPS-012).</summary>
public enum XpsVariant
{
    /// <summary>XPS 1.0 as Microsoft published it (namespace <c>http://schemas.microsoft.com/xps/2005/06</c>, package media type <c>application/vnd.ms-xpsdocument</c>, extension <c>.xps</c>). This is the default.</summary>
    MsXps = 0,

    /// <summary>OpenXPS, ECMA-388 (namespace <c>http://schemas.openxps.org/oxps/v1.0</c>, package media type <c>application/oxps</c>, extension <c>.oxps</c>).</summary>
    OpenXps = 1,
}
