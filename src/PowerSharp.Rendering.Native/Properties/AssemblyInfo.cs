// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;

// Every type that crosses the C ABI is blittable, so no marshalling code is generated (FR-NAT-090).
[assembly: DisableRuntimeMarshalling]

// The NativeAOT probe of T26.04.01 drives the binding the way NativeRenderCore will.
[assembly: InternalsVisibleTo("PowerSharp.Rendering.Native.AotProbe")]
