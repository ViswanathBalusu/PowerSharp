#!/usr/bin/env dotnet
// TableStyleCapture: makes the catalog of the built-in table styles from a deck in which PowerPoint applied them (T13.03.02, spec 13 FR-TBL-060, FR-TBL-061).
// corpus/tables/builtin-styles/README.md has the procedure and the provenance.
//
//   dotnet run tools/TableStyleCapture/TableStyleCapture.cs -- <deck.pptx> [--check] [--root <dir>]
//
// Reads ppt/tableStyles.xml of the deck and writes src/PowerSharp/Tables/Generated/BuiltInTableStyles.g.cs. Styles that differ in their accent colors only share one
// method. An element, attribute or value that the generator does not know is an error, never left out. The output depends on the definitions only, not on their order:
// LF line ends, no byte order mark, invariant culture. --check writes nothing.
//
// Exit codes: 0 success, 1 the committed file differs from a new one, 2 wrong usage or a deck that cannot be used. No network. A repository tool.
//
// File-based apps publish with NativeAOT by default, which would restore packages that this repository does not allow (spec 02 section 2).
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include TableStyleCatalogGenerator.cs
using PowerSharp.TableStyleCapture;

return TableStyleCatalogGenerator.Run(args, Console.Out, Console.Error);
