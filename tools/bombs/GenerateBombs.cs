#!/usr/bin/env dotnet
// GenerateBombs: generates the bomb corpus of chapter 05 and its manifest (T05.13.01, TR-DIA-006, TR-PKG-005; spec 05 section 10).
//
//   dotnet run tools/bombs/GenerateBombs.cs -- [--check] [--root <dir>] [--manifest <file>] [--out <dir>]
//
// Writes one hostile file for each attack shape: a ZIP entry with a ratio of 1,000 to 1 and more, overlapping ZIP entries, a Zip64 end record with absurd
// counts, XML nested 10,000 levels deep, an element with one million attributes, an image header that declares 1,000,000 by 1,000,000 pixels, a compound
// file whose FAT chain loops, a compound file whose directory has cycles, an SVG whose references run in circles, a timing tree of 10 million nodes and an
// agile encryption header with a spin count of 2^31. It writes corpus/bombs/manifest.json: for every file its size and SHA-256, the measure of the attack
// for each limit it is aimed at, and what each preset of ResourceLimits must do with it.
//
//   --check            write nothing but --out; exit 1 when the committed manifest differs from a regeneration (CI)
//   --out <dir>        also write the files (<id>.<format>) to a directory, for the preset matrix (T05.13.02) and for opening them by hand
//   --manifest <file>  the manifest (default: corpus/bombs/manifest.json below the repository root)
//   --root <dir>       the repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage error. Everything is generated from literals and counters, so the files are the same on every platform
// and runtime version; no file of any other source is read or copied, and nothing is written but the manifest and --out. The files are hostile: they are
// never committed (docs/testing/corpus.md), and tests/PowerSharp.Conformance/Bombs/BombCorpusTests.cs regenerates them in process.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository allows no packages beyond the .NET
// shared framework for tools (spec 02 section 2), so it is off. The ZIP and compound file builders are those of the test utilities (T36.21.01,
// T36.21.03), compiled in with #:include, so that the tool and the tests write the same bytes.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:include BombDeflate.cs
#:include BombGenerator.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipBuilder.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipEntrySpec.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipExtraField.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipLayout.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/ZipCrc32.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/CfbBuilder.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/CfbEntrySpec.cs
#:include ../../tests/PowerSharp.TestUtilities/Builders/CfbLayout.cs
using PowerSharp.Bombs;

return BombGenerator.Run(args, Console.Out, Console.Error);
