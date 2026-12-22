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
}
