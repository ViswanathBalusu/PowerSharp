#!/usr/bin/env dotnet
// CodeRegistry: the tool of the diagnostic code registry (spec 05 section 3.2 and section 4.6, FR-DIA-083 to FR-DIA-085, T05.01.05).
//
//   dotnet run tools/CodeRegistry/CodeRegistry.cs -- [generate] [--check] [--root <dir>]
//
// generate (the default) reads eng/diagnostics/registry.json and writes, only where the content differs:
//   eng/diagnostics/registry.json                       the registry itself in canonical form (SR-DIA-002): two-space indentation,
//                                                       LF line ends, fixed key order, blocks and codes sorted
//   src/<Assembly>/Diagnostics/DiagnosticDescriptors.g.cs
//                                                       one internal static partial class DiagnosticDescriptors per assembly
//                                                       (FR-DIA-083), holding the PS diagnostics of the blocks that the registry's block
//                                                       table assigns to that assembly; only for assemblies that exist as
//                                                       src/<Assembly>/<Assembly>.csproj and reference PowerSharp.Primitives, directly or
//                                                       through other projects (analyzers and assemblies that do not exist yet are skipped
//                                                       and listed); PSA operation errors and PSL lint rules have no severity or no category
//                                                       and are served by the agent catalog instead
//   docs/reference/codes.md                             the human catalog, one section per chapter and one anchored entry per code (FR-DIA-084)
//   src/PowerSharp/Agent/Catalog/codes.json             the agent catalog (FR-DIA-085, SR-DIA-004); embedding it in the PowerSharp
//                                                       assembly belongs to T05.09.02
// A descriptor file of an assembly that has no codes any more is deleted. Running the tool twice changes nothing.
//
// --check writes nothing and exits 1 when a file differs from what generate would write (CI, FR-DIA-086).
// --root <dir> is the repository root (default: the nearest ancestor of the current directory or of this file that holds PowerSharp.slnx).
//
// Exit codes: 0 success, 1 stale files or a registry that cannot be generated from, 2 usage error.
// The full validation of FR-DIA-086 and FR-DIA-087 (duplicates, blocks, removed codes, spec tables, raise sites) is T05.01.06.
// Local files only; no network access.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include RegistryModel.cs
#:include RegistryGenerator.cs
#:include CodeRegistryTool.cs
using System;
using PowerSharp.CodeRegistry;

return CodeRegistryTool.Run(args, Console.Out, Console.Error, CodeRegistryTool.ScriptPath());
