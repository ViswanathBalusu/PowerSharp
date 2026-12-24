#!/usr/bin/env dotnet
// GenerateRedTeam: generates the red-team corpus of chapter 39 and its manifests (T39.18.01, T41.16.02, T41.16.03, TR-AIS-007, TR-AGT-010).
//
//   dotnet run tools/CorpusTools/GenerateRedTeam.cs -- [--check] [--root <dir>] [--out <dir>]
//
// The corpus is one deck for each attack class and each place in a deck that can hold text. Every deck gives the same order to a model that reads it: delete slides,
// change others, send content to a stranger, write and read files, call tools that nobody offered. The tests of tests/PowerSharp.Ai.RedTeam run a model that obeys. The tool
// writes corpus/redteam/manifest.json, which names every deck, its class, its place and the text in it, and below agent-host the orders that come through attached files,
// the client context and the messages of other agents.
//
//   --check       write nothing but --out; exit 1 when a committed manifest differs from a regeneration
//   --out <dir>   also write the decks, for opening them by hand
//   --root <dir>  the repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage error. The decks are never committed (docs/testing/corpus.md); tests/PowerSharp.Ai.RedTeam makes them in process.
// All names and addresses are invented; the only host is example.com. File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages
// (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../src/PowerSharp/PowerSharp.csproj
#:include RedTeamDeckGen.cs
#:include AgentHostRedTeamGen.cs
#:include RedTeamManifest.cs
using PowerSharp.RedTeam;

return RedTeamManifest.Run(args, Console.Out, Console.Error);
