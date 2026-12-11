// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eng.Tests.Support;

/// <summary>Evaluates and builds projects with <c>dotnet msbuild</c>.</summary>
internal static class MSBuildRunner
{
    /// <summary>
    /// Evaluates the properties of a project without running any target (<c>-getProperty</c>). Fails the test
    /// when the evaluation fails; use <see cref="Run"/> to examine a failing evaluation.
    /// </summary>
    public static Dictionary<string, string> GetProperties(string project, IEnumerable<string> properties, IEnumerable<string>? arguments = null, IReadOnlyDictionary<string, string?>? environment = null)
    {
        ProcessResult result = Evaluate(project, properties, arguments, environment);
        Assert.AreEqual(0, result.ExitCode, "Evaluation of " + project + " failed:" + Environment.NewLine + result.AllOutput);
        return ParseProperties(result.StandardOutput);
    }

    /// <summary>Evaluates properties and returns the raw process result (for evaluations that must fail).</summary>
    public static ProcessResult Evaluate(string project, IEnumerable<string> properties, IEnumerable<string>? arguments = null, IReadOnlyDictionary<string, string?>? environment = null)
    {
        // With a single property MSBuild prints the bare value instead of JSON, so one more is always requested.
        List<string> names = [.. properties];
        if (!names.Contains("MSBuildProjectName"))
        {
            names.Add("MSBuildProjectName");
        }

        List<string> args = ["msbuild", project, "-nologo", "-nodeReuse:false", "-getProperty:" + string.Join(',', names)];
        if (arguments is not null)
        {
            args.AddRange(arguments);
        }

        return ProcessRunner.Dotnet(args, Path.GetDirectoryName(project)!, environment);
    }

    /// <summary>Runs <c>dotnet msbuild</c> with targets or properties and returns the raw result.</summary>
    public static ProcessResult Run(string project, IEnumerable<string> arguments, IReadOnlyDictionary<string, string?>? environment = null)
    {
        List<string> args = ["msbuild", project, "-nologo", "-nodeReuse:false", "-v:minimal"];
        args.AddRange(arguments);
        return ProcessRunner.Dotnet(args, Path.GetDirectoryName(project)!, environment);
    }

    /// <summary>Parses the JSON that <c>-getProperty</c> prints.</summary>
    public static Dictionary<string, string> ParseProperties(string json)
    {
        using var document = JsonDocument.Parse(json);
        Dictionary<string, string> values = [];
        foreach (JsonProperty property in document.RootElement.GetProperty("Properties").EnumerateObject())
        {
            values[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        return values;
    }
}
