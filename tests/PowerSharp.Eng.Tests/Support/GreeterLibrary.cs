// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>A library whose versions differ in the number of public methods, for the package validation against a baseline (FR-PLT-041).</summary>
internal static class GreeterLibrary
{
    /// <summary>The method <c>A</c> only.</summary>
    public const int One = 1;

    /// <summary>The methods <c>A</c> and <c>B</c>, which the baseline has.</summary>
    public const int Two = 2;

    /// <summary>The methods <c>A</c>, <c>B</c> and <c>C</c>.</summary>
    public const int Three = 3;

    /// <summary>Adds the library with the first <paramref name="methods"/> methods and returns the project path.</summary>
    public static string Add(PackableRepository repository, int methods)
    {
        string project = repository.AddPackage(name: SharedPacks.LibraryName);
        string directory = Path.GetDirectoryName(project)!;
        char[] names = [.. "ABC".Take(methods)];
        string members = string.Join("\n\n", names.Select(static name => $"    /// <summary>Returns {name}.</summary>\n    public static string {name}() => \"{name}\";"));
        File.WriteAllText(Path.Combine(directory, "Greeter.cs"), "namespace Fixture;\n\n/// <summary>Greets.</summary>\npublic static class Greeter\n{\n" + members + "\n}\n");
        File.WriteAllText(
            Path.Combine(directory, "PublicAPI.Unshipped.txt"),
            "#nullable enable\nFixture.Greeter\n" + string.Concat(names.Select(static name => $"static Fixture.Greeter.{name}() -> string!\n")));
        return project;
    }
}
