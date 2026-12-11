#!/usr/bin/env dotnet
// Limits: generates ResourceLimits, its presets and the limit identifiers of PowerSharp.Primitives from the limit catalog (T05.02.01,
// T05.02.02, FR-DIA-130, FR-DIA-131, FR-DIA-133, FR-DIA-134, FR-DIA-135, FR-DIA-136, SR-DIA-007).
//
//   dotnet run tools/CodeGen/Limits.cs -- [--check] [--root <dir>] [--input <file>]
//
// Reads eng/limits/limits.json, the one source of the limit catalog of spec 05 section 8.1 (the limits of chapter 05 and the
// limits that chapters 07, 08, 21 and 34 register), validates it and writes
//   src/PowerSharp.Primitives/Limits/ResourceLimits.g.cs   the init properties with their documentation, Get(LimitId) and the
//                                                          per-limit part of Validate
//   src/PowerSharp.Primitives/Limits/LimitIds.g.cs         one LimitId per limit and LimitIds.All
//   src/PowerSharp.Primitives/Limits/ResourceLimits.Presets.g.cs
//                                                          the presets Untrusted, Server and TrustedDesktop (T05.02.02) and
//                                                          the action rules: GetDefaultAction, IsActionAllowed, GetAction
// The output depends only on the catalog, so a regeneration from the same catalog is byte-identical. The hand-written parts are
// ResourceLimits.cs (documentation, the checks that relate limits to each other) and LimitId.cs.
//
// The catalog holds, per limit: name, type (int, long, double, duration), unit, description, the three preset values (integers, or
// strings of an integer and a unit: Ki, Mi, Gi, KiB, MiB, GiB, M for millions, s for seconds; null means no limit and is allowed
// for durations only), the allowed actions with the default action, the owning chapter and the chapters that enforce the limit.
// A limit with derivedFrom has no preset values: unless a caller sets it, it equals the other limit (MaxPerSlideOutputs).
//
//   --check        write nothing; exit 1 when a committed file differs from a regeneration (CI, SR-DIA-007)
//   --input <file> the catalog (default: eng/limits/limits.json)
//   --root <dir>   repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage or input error (including an invalid catalog). This tool reads local
// files only; it never uses the network.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include LimitsGenerator.cs
using PowerSharp.CodeGen;

return LimitsGenerator.Run(args, Console.Out, Console.Error);
