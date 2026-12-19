#!/usr/bin/env dotnet
// GenerateCameraPresetDeck: generates the deck from whose PowerPoint renders the camera preset definitions of
// src/PowerSharp/Formatting/ThreeD/CameraPresets.data.cs were measured, and its manifest entry (T10.04.04, FR-FMT-185).
//
//   dotnet run tools/corpus-decks/GenerateCameraPresetDeck.cs -- [--check] [--root <dir>] [--out <dir>]
//
// The deck has one slide of 960 x 540 pt per camera preset, in the order of ST_PresetCameraType; the slide and its two shapes are named after the
// preset. Both shapes are rectangles of 280 x 200 pt filled with the same marker picture, centred at (240, 270) pt and (720, 270) pt. The left one
// lies in the plane z = 0; the right one is raised to z = 60 pt and extruded by 60 pt, so that the two marker planes together show the rotation,
// the projection and the direction in which depth is drawn. Light rig and material are "flat". The picture is white with a grid of 7 x 5 discs,
// 40 pt apart, 20 pt from the edges and 14 pt in diameter: black, but red, green, blue and magenta in the top left, top right, bottom left and
// bottom right corner. The tool writes the entry of the deck in corpus/visual/formatting/manifest.json. Corpus files stay out of git (FR-TST-040),
// so the deck itself is written only with --out; every byte comes from literals and is the same on every platform.
//
//   --check       write nothing but --out; exit 1 when the committed manifest entry differs from a regeneration
//   --out <dir>   also write camera-presets.pptx to a directory, for opening and rendering it
//   --root <dir>  the repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage error.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj
#:include CameraPresetDeck.cs
#:include DeckManifest.cs
using PowerSharp.CorpusDecks;

return DeckManifest.Run(args, Console.Out, Console.Error, CameraPresetDeck.FileName, CameraPresetDeck.Generate(), CameraPresetDeck.UpdateManifest);
