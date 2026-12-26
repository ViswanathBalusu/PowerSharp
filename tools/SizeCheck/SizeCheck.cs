#!/usr/bin/env dotnet
// SizeCheck: the sizes of what is built against eng/size-budgets.json (T35.08.05, NFR-NFR-140 to NFR-NFR-144). The size of saved files (NFR-NFR-145) is
// checked by SavedSizeTests of tests/PowerSharp.Conformance, which reads its budget from the same file.
//
//   dotnet run tools/SizeCheck/SizeCheck.cs -- --check <name>[,<name>...] [--root <dir>] [--out <file>]
//   dotnet run tools/SizeCheck/SizeCheck.cs -- --all [--root <dir>] [--out <file>]
//
//   --check <names>  the budgets to check; one whose files are not there fails, so that a job cannot pass because nothing was built
//   --all            every budget whose files are there; the others are listed as not built
//   --root <dir>     repository root (default: the current directory)
//   --out <file>     writes the table as Markdown too, for the summary of a job
//
// Exit codes: 0 within the budgets, 1 above one or files missing, 2 usage error or an unreadable budget file.
#:property PublishAot=false
#:property RestorePackagesWithLockFile=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:include SizeBudgets.cs

return PowerSharp.Tools.Sizes.SizeBudgets.Run(args, Console.Out, Console.Error);
