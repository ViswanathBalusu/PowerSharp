#!/usr/bin/env dotnet
// PresetCompiler: compiles the sources of the effect presets into the static catalog of the library (T20.10.01, spec 20 FR-ANI-181,
// FR-ANI-280, FR-ANI-281). docs/animation/preset-format.md describes the sources.
//
//   dotnet run tools/PresetCompiler/PresetCompiler.cs -- [--check] [--root <dir>]
//
// Reads src/PowerSharp/Animation/Presets/*.xml, checks them against presets.xsd beside them and against the rules that a schema cannot
// state (placeholders, parameters, variables, the attributes of each behavior), and writes EffectPresets.g.cs into the same folder. The
// output depends on the sources only: LF line ends, no byte order mark, invariant culture. --check writes nothing.
//
// Exit codes: 0 success, 1 the committed file differs from a new one, 2 wrong usage or a wrong source. No network. A repository tool.
//
// File-based apps publish with NativeAOT by default, which would restore packages that this repository does not allow (spec 02 section 2).
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include PresetSourceCompiler.cs
using PowerSharp.PresetCompiler;

return PresetSourceCompiler.Run(args, Console.Out, Console.Error);
