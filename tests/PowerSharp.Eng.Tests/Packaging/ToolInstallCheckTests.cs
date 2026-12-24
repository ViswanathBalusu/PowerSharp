// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Eng.Commands;

namespace PowerSharp.Eng.Tests.Packaging;

[TestClass]
public sealed class ToolInstallCheckTests
{
    private static void Add(ZipArchive zip, string name, string text)
    {
        using StreamWriter writer = new(zip.CreateEntry(name).Open());
        writer.Write(text);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 1)]
    public void Command_InstallsAndRunsEveryToolPackage(int versionExit, int expected)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("powersharp-tool-check");
        try
        {
            using (ZipArchive zip = ZipFile.Open(Path.Combine(folder.FullName, "A.Tool.1.0.0.nupkg"), ZipArchiveMode.Create))
            {
                Add(zip, "A.Tool.nuspec", "<package><metadata><id>A.Tool</id><version>1.0.0</version></metadata></package>");
                Add(zip, "tools/net10.0/any/DotnetToolSettings.xml", "<DotNetCliTool><Commands><Command Name=\"a-tool\" /></Commands></DotNetCliTool>");
            }

            using (ZipArchive zip = ZipFile.Open(Path.Combine(folder.FullName, "A.Library.1.0.0.nupkg"), ZipArchiveMode.Create))
            {
                Add(zip, "A.Library.nuspec", "<package />");
            }

            List<string> calls = [];
            VerifyToolsCommand command = new((program, arguments, _, _) =>
            {
                calls.Add(Path.GetFileNameWithoutExtension(program) + " " + arguments[0]);
                return arguments[0] == "--version" ? versionExit : 0;
            });
            using StringWriter output = new();
            using StringWriter error = new();

            Assert.AreEqual(expected, command.Run([folder.FullName], output, error));
            Assert.AreEqual("dotnet tool;a-tool --version", string.Join(';', calls));
            Assert.Contains("A.Tool 1.0.0", output.ToString());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
