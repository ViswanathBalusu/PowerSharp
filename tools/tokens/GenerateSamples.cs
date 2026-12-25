#!/usr/bin/env dotnet
// GenerateSamples: writes the samples of the token corpus corpus/tokens and their sidecars (T36.08.01, FR-TST-390, SR-TST-008).
//
//   dotnet run tools/tokens/GenerateSamples.cs -- [--check] [--root <dir>]
//
// The samples are the DeckView JSON and prompt text of single slides of the redistributable corpus decks at each detail level, the same of a deck built from the texts of each
// language, and the texts of corpus/tokens/texts, which are written by hand. The decks have to be in corpus/.cache (powersharp-corpus fetch). A change of DeckView changes the
// samples: run this again and then tools/tokens/CountTokens.cs. Spec 36 (SR-TST-008) describes the format.
//
//   --check       write nothing; exit 1 when the committed files differ from a new generation
//   --root <dir>  the repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 a difference, 2 usage error.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../src/PowerSharp/PowerSharp.csproj
#:include TokenSamples.cs
#:include TokenCounts.cs
#:include BytePairTokenizer.cs
using PowerSharp.Tools.Tokens;

return TokenSamples.Run(args, Console.Out, Console.Error);
