#!/usr/bin/env dotnet
// CountTokens: counts the samples of corpus/tokens with reference tokenizers and writes the counts into their sidecars (T36.08.02, FR-TST-391, FR-TST-393).
//
//   dotnet run tools/tokens/CountTokens.cs -- [--check] [--root <dir>] [--cache <dir>]
//
// The tokenizers are byte pair encodings with the published vocabularies of the suite token-vocabularies of tests/external-suites.json, which have to be in the cache
// (dotnet run tools/suites/FetchSuites.cs -- --only token-vocabularies). Nothing here uses the estimator of PowerSharp. Run it after tools/tokens/GenerateSamples.cs.
//
//   --check        write nothing; exit 1 when the committed counts differ from new ones
//   --root <dir>   the repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//   --cache <dir>  the cache of the external suites (default: docs/standards/cache of the repository)
//
// Exit codes: 0 success, 1 a difference, a missing vocabulary or a text without its sidecar, 2 usage error.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:include BytePairTokenizer.cs
#:include TokenCounts.cs
using PowerSharp.Tools.Tokens;

return TokenCounts.Run(args, Console.Out, Console.Error);
