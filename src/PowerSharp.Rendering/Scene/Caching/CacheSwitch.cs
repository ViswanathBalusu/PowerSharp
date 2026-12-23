// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Whether a session keeps what it built for later pages (FR-SCN-264). The commands of a page are the same either way: shared content is a
/// sub-list also when it is built anew for every page.
/// </summary>
internal enum CacheSwitch
{
    Enabled,
    Disabled,

    /// <summary>
    /// The session of an export, which builds each page once: the caches of per-page content are small, so that the memory of an export does not
    /// grow with the number of its pages (spec 27 NFR-PDF-002).
    /// </summary>
    Export,
}
