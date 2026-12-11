#!/usr/bin/env dotnet
// GenerateDamagedZips: generates the damaged ZIP archives for the recovery of spec 06 section 6.4 and their manifest (T06.07.04, FR-PKG-080,
// FR-PKG-083).
//
//   dotnet run tools/bombs/GenerateDamagedZips.cs -- [--check] [--root <dir>] [--manifest <file>] [--out <dir>]
//
// Builds two base decks byte by byte (a PPTX-style package with Deflate parts and data descriptors, an ODP-style package of stored parts) and
// from each: the intact archive, truncations at ten places, the central directory removed (with the end record kept, with it removed, and
// overwritten with zeros), a garbage prefix before the first local header, and one corrupted local header (with the central directory intact and
// without it). It writes corpus/damaged/manifest.json: for every archive its size and SHA-256, the damage and the parts that recovery must find
// with ZipRecoveryMode.OnFailure and with ZipRecoveryMode.Always.
//
//   --check            write nothing; exit 1 when the committed manifest differs from a regeneration (CI)
//   --out <dir>        also write the archives (<deck>-<damage>.pptx or .odp) to a directory, for opening them by hand
//   --manifest <file>  the manifest (default: corpus/damaged/manifest.json below the repository root)
//   --root <dir>       the repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage error. Everything is generated from literals and a fixed pseudo-random sequence, so the
// archives are the same on every platform; no file of any other source is read or copied, and nothing is written but the manifest and --out.
// The archives are not committed: tests/PowerSharp.Conformance/Packaging/DamagedArchiveTests.cs regenerates them in process.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository allows no packages beyond
// the .NET shared framework for tools (spec 02 section 2), so it is off. The ZIP builder is the one of the test utilities (T36.21.01), compiled
// in with #:include, so that the tool and the tests write the same bytes.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:include DamagedZipGenerator.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipBuilder.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipEntrySpec.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipExtraField.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipLayout.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipCrc32.cs
using PowerSharp.Bombs;

return DamagedZipGenerator.Run(args, Console.Out, Console.Error);
