#!/usr/bin/env dotnet
// RasterHashCompare: compares the surface hashes of the managed raster backend that the Tier 1 legs of ci.yml uploaded (T25.13.04; TR-RAS-015, RR-RAS-012).
//
//   dotnet run tools/RasterHashCompare/RasterHashCompare.cs -- <folder> <rid> [<rid> ...]
//
// <folder> holds one <rid>.json per leg, at any depth, as HashCompareTests of tests/PowerSharp.Rendering.Tests writes it; the RIDs are those that must be there. Exit codes: 0 all the same,
// 1 a difference, a missing hash or a missing file (the message names the scene, the resolution and the RIDs), 2 usage error.
//
// PublishAot is off, as for the other tools (spec 02 section 2).
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include SurfaceHashes.cs

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Tools.RasterHashCompare;

if (args.Length < 2 || !Directory.Exists(args[0]))
{
    Console.Error.WriteLine("usage: RasterHashCompare <folder> <rid> [<rid> ...]");
    return 2;
}

List<string> failures = SurfaceHashes.CompareFolder(args[0], args[1..]);
foreach (string failure in failures)
{
    Console.WriteLine(failure);
}

Console.WriteLine(failures.Count == 0 ? "The surfaces of the RIDs are the same." : $"{failures.Count} difference(s).");
return failures.Count == 0 ? 0 : 1;
