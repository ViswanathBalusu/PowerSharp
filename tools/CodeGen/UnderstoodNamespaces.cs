#!/usr/bin/env dotnet
// UnderstoodNamespaces: generates the default understood-namespace set of PowerSharp.Packaging from the table of spec 06 section 6.8
// (T06.03.06, FR-PKG-260, FR-PKG-261, FR-PKG-263).
//
//   dotnet run tools/CodeGen/UnderstoodNamespaces.cs -- [--check] [--root <dir>] [--input <file>] [--milestone Mn]
//
// Reads eng/data/understood-namespaces.json, the one source of the default set: per namespace the conventional prefix, the Transitional
// name, the Strict name when there is one (spec 06 section 6.9), the owning chapters and the milestone from which the owning chapters
// implement the content (FR-PKG-261). It validates the table and writes
//   src/PowerSharp.Packaging/Mce/UnderstoodNamespaces.g.cs   the entries of UnderstoodNamespaces.Default (every namespace whose milestone
//                                                            is not later than the milestone of the run) and the entries a later
//                                                            milestone adds, each with prefix, owning chapters and milestone
// The output depends only on the table and the milestone, so a regeneration is byte-identical. The hand-written part, with Default,
// IsUnderstood, With and Without, is UnderstoodNamespaces.cs.
//
//   --check          write nothing; exit 1 when the committed file differs from a regeneration
//   --input <file>   the table (default: eng/data/understood-namespaces.json)
//   --milestone Mn   the milestone whose understood set becomes the default (default: "defaultMilestone" of the table); raise the
//                    table's value when a milestone ships, as the owning chapters implement more content
//   --root <dir>     repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage or input error (including an invalid table). This tool reads local files only; it
// never uses the network.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include UnderstoodNamespacesGenerator.cs
using PowerSharp.CodeGen;

return UnderstoodNamespacesGenerator.Run(args, Console.Out, Console.Error);
