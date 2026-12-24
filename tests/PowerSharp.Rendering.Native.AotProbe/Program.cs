// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Native.Interop;

var api = NativeApi.TryCreate(out PsStatus status, out string? failure, out string? offered);
if (api is null)
{
    Console.WriteLine($"native core unavailable: {status} {failure} {offered}");
    return 2;
}

PsStatus created = api.CreateContext(default, out nint context);
api.DestroyContext(context);
Console.WriteLine($"native core {api.LibraryVersion}: context_create {created}");
return created == PsStatus.Ok ? 0 : 1;
