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
//
//   dotnet run tools/CodeRegistry/CodeRegistry.cs -- validate [--previous <path>] [--root <dir>]
//
// validate (T05.01.06, FR-DIA-080 to FR-DIA-082, FR-DIA-086, FR-DIA-087) changes nothing and lists every problem it finds, one line each,
// then exits 1. It fails on malformed codes, duplicate codes and names, codes outside the blocks of their chapter, codes of the previous
// registry that are gone or reused, stale generated files, spec code tables (docs/spec/*.md) that differ from the registry, raise sites in
// src that use an unregistered code or descriptor, and raise sites that pass other arguments than the placeholders of the message template.
// It also scans every docs/spec/*.md file for PS, PSA and PSL codes (T05.01.08, FR-DIA-090) and fails for each code that is not registered,
// is registered twice, or is registered for another chapter than the one whose block holds it; SpecScan.cs describes what it allows.
// It also checks the remediation text (T05.09.04, FR-DIA-088): an active PSA or PSL code whose remediation, trimmed, is shorter than 40
// characters is a finding, and an active PS code without remediation is a warning (warnings are listed and do not fail the run). While the
// text of the seed registry is still being written (due by milestone M2), eng/diagnostics/remediation-debt.json lists the PSA and PSL codes
// that are exempt; an entry that is no longer needed is a warning, so the list only shrinks, and a code that is not listed fails.
// --previous <path> is the registry as it is on the main branch; CI writes it with `git show origin/main:eng/diagnostics/registry.json`
// (the tool itself starts no process). Without it the removed-code rule is skipped and says so. The header of Validate.cs describes what
// the raise-site rules recognise.
// Local files only; no network access.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include RegistryModel.cs
#:include RegistryGenerator.cs
#:include Validate.cs
#:include SpecScan.cs
#:include CodeRegistryTool.cs
using System;
using PowerSharp.CodeRegistry;

return CodeRegistryTool.Run(args, Console.Out, Console.Error, CodeRegistryTool.ScriptPath());
