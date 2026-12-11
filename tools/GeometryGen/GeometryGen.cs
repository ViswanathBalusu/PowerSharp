#!/usr/bin/env dotnet
// GeometryGen: compiles the ECMA-376 preset shape and preset text warp definitions into the tables of the preset geometry engine
// (T09.03.01, spec 09 FR-SHP-080, FR-SHP-081, FR-SHP-082, FR-SHP-091, FR-SHP-153, IR-SHP-004, NFR-SHP-005).
//
//   dotnet run tools/GeometryGen/GeometryGen.cs -- <presetShapeDefinitions.xml> <presetTextWarpDefinitions.xml> [--check] [--partial] [--out <dir>]
//   dotnet run tools/GeometryGen/GeometryGen.cs -- generate [--check]
//   dotnet run tools/GeometryGen/GeometryGen.cs -- verify
//   dotnet run tools/GeometryGen/GeometryGen.cs -- fetch
//
// Inputs are the two electronic attachments of ECMA-376 Part 1 (archive OfficeOpenXML-DrawingMLGeometries.zip of the Part 1
// download), pinned with their SHA-256 in eng/ecma376/versions.json and committed byte-exact under eng/ecma376/<directory>/.
// Outputs, under src/PowerSharp/Shapes/Geometry/Generated/ (or --out):
//   PresetShapeTable.g.cs      enum PresetShape (187 ST_ShapeType tokens in schema order, then Unknown), the token data of
//                              PresetShapeTokens, PresetShapeTable (the compiled definitions) and PresetGeometryBuiltIns
//   PresetTextWarpTable.g.cs   enum PresetTextWarp (41 ST_TextShapeType tokens, then Unknown), the token data of
//                              PresetTextWarpTokens and PresetTextWarpTable
// The output depends only on the bytes of the inputs (whose SHA-256 the header records), so a regeneration is byte-identical: LF
// line ends, no byte order mark, invariant culture, ordinal ordering. The byte format of the tables is described on
// DefinitionCodec in GeometryDefinitions.cs.
//
// The generator fails (exit 2) when a definition references a guide that is neither built in (spec 09 section 6.6) nor defined
// earlier in the definition, uses an unknown operator, a wrong number of operands or an unknown path command, has an unknown
// element or attribute, or has a token outside ST_ShapeType / ST_TextShapeType; and, unless --partial is given (samples and
// tests), when a token has no definition.
//
//   files      the two definition files given on the command line
//   generate   verifies the pinned files against eng/ecma376/versions.json, then generates from them
//   verify     checks the SHA-256 of the pinned files
//   fetch      downloads the ECMA-376 Part 1 archive from ecma-international.org (the URL in the manifest), checks the SHA-256 of
//              the archive, of the attachment archive inside it and of both files, and writes the files; nothing is executed
//   --check    write nothing; exit 1 when a committed file differs from a regeneration
//   --partial  allow definition files that define only some tokens (the others get an empty definition)
//   --out      output directory (default: src/PowerSharp/Shapes/Geometry/Generated under the repository root)
//   --root     repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch or verification failure, 2 usage or input error. The tool uses the network only for
// fetch. It is a repository tool, never library code.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include GeometryDefinitions.cs
#:include GeometryGenerator.cs
using PowerSharp.GeometryGen;

return GeometryGenerator.Run(args, Console.Out, Console.Error);
