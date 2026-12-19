#!/usr/bin/env dotnet
// GeneratePresetShadowDeck: generates the deck that the preset shadow table was measured with and its manifest (T10.03.07, FR-FMT-123).
//
//   dotnet run tools/corpus-decks/GeneratePresetShadowDeck.cs -- [--check] [--root <dir>] [--out <dir>]
//
// The deck has one slide for each of the 20 a:prstShdw presets: six shapes with the preset on the left half and the same shapes with the
// a:outerShdw elements of the derived expansion on the right half, so that a render can be compared half against half. The tool writes
// corpus/visual/formatting/manifest.json with the size and SHA-256 of the deck. Corpus files stay out of git (FR-TST-040), so the deck itself is
// written only with --out; every byte comes from literals and is the same on every platform.
//
//   --check       write nothing; exit 1 when the committed manifest differs from a regeneration
//   --out <dir>   also write preset-shadows.pptx to a directory, for opening and rendering it
//   --root <dir>  the repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage error.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj
#:include PresetShadowDeck.cs
#:include DeckManifest.cs
using PowerSharp.CorpusDecks;

return PresetShadowDeck.Run(args, Console.Out, Console.Error);
