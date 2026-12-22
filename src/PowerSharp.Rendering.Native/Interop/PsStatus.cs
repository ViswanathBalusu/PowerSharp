// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Native.Interop;

/// <summary>The status codes of the native core (spec 26 section 6.2, <c>PS_OK</c> and <c>PS_ERR_*</c> of the header).</summary>
internal enum PsStatus
{
    Ok = 0,
    InvalidArgument = -1,
    AbiMismatch = -2,
    Decode = -3,
    UnsupportedVersion = -4,
    Limit = -5,
    OutOfMemory = -6,
    Cancelled = -7,
    Callback = -8,
    Unsupported = -9,
    Internal = -10,
}
