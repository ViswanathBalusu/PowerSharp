#!/usr/bin/env dotnet
// CodeCatalog: writes the agent code catalog docs/agents/codes/README.md from eng/diagnostics/registry.json (T38.10.05, FR-AIX-091).
//
//   dotnet run tools/CodeCatalog/CodeCatalog.cs -- [--check] [--root <dir>]
//
// --check writes nothing and exits 1 when the page differs from what would be written. --root is the repository root (default: the
// current directory). Exit codes: 0 success, 1 stale page, 2 usage error. Local files only.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include CatalogPage.cs
#:include ../CodeRegistry/RegistryModel.cs
using System;
using System.IO;
using PowerSharp.CodeCatalogTool;
using PowerSharp.CodeRegistry;

bool check = false;
string root = Directory.GetCurrentDirectory();
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--check")
    {
        check = true;
    }
    else if (args[i] == "--root" && i + 1 < args.Length)
    {
        root = args[++i];
    }
    else
    {
        Console.Error.WriteLine("usage: CodeCatalog [--check] [--root <dir>]");
        return 2;
    }
}

string page = CatalogPage.Render(RegistryFile.Parse(File.ReadAllText(Path.Combine(root, CatalogPage.RegistryPath))));
string path = Path.Combine(root, CatalogPage.PagePath);
if (File.Exists(path) && string.Equals(File.ReadAllText(path), page, StringComparison.Ordinal))
{
    return 0;
}

if (check)
{
    Console.Error.WriteLine("stale: " + CatalogPage.PagePath);
    return 1;
}

File.WriteAllText(path, page);
Console.WriteLine("wrote " + CatalogPage.PagePath);
return 0;
