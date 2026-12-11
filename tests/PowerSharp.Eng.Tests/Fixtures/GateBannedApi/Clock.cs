// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace GateBannedApi;

internal static class Clock
{
    internal static DateTime Stamp()
    {
        return DateTime.UtcNow;
    }
}
