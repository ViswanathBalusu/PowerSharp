#!/usr/bin/env dotnet
// ExtensionScan: lists the extensions (extLst/ext) of the corpus and whether the extension table of the PPTX reader knows them (T21.17.03, TR-PPTX-008).
//
//   dotnet run tools/ExtensionScan/ExtensionScan.cs -- [--root <dir>] [--input <deck>]... [--output <file>]
//
// It reads every cached corpus file of the PPTX family that is neither hostile nor malformed, and every --input deck, and prints a Markdown table: the
// element that has the extension list, the URI, what the extension holds, how often and in how many files it occurs, and the row of the table (spec 21
// section 5.6): "mapped" (the row has a reader), "listed" (a row without a reader: the mapper of the element reads the extension, or it is preserved),
// "other parent" (the URI is listed for another element only) or "unknown". A run without the corpus says so in the report.
//
// Exit codes: 0 report written, 1 a file could not be read, 2 usage error. The tool reads local files; it never uses the network and starts no process.
//
// The scan is ExtensionScanner.cs, which tests/PowerSharp.Tests compiles too. It reads the internal extension table of the PowerSharp assembly
// (InternalsVisibleTo ExtensionScan in src/PowerSharp/PowerSharp.csproj). File-based apps publish with NativeAOT by default, which would restore the
// ILCompiler packages, so it is off (spec 02 section 2).
#:property PublishAot=false
#:property InvariantGlobalization=true
#:project ../../src/PowerSharp/PowerSharp.csproj
#:include ExtensionScanner.cs
using PowerSharp.Tools;

return ExtensionScanner.Run(args, Console.Out, Console.Error);
