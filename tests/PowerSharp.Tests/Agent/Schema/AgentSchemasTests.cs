// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent.Schema;

/// <summary>
/// The embedded schemas of the agent interface (T38.10.02, FR-AIX-201): every file of <c>schemas/agent</c> is embedded in the
/// PowerSharp assembly, under a resource name that follows its path, with the bytes that are checked in.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-201")]
public sealed class AgentSchemasTests
{
    [TestMethod]
    public void Names_AreTheCheckedInFilesBelowSchemasAgent()
    {
        string directory = RepositoryFiles.Path("schemas/agent");
        string[] expected =
        [
            .. Directory.EnumerateFiles(directory, "*.schema.json", SearchOption.AllDirectories)
                .Select(file => System.IO.Path.GetRelativePath(directory, file).Replace(System.IO.Path.DirectorySeparatorChar, '/')[..^".schema.json".Length])
                .Order(StringComparer.Ordinal),
        ];

        Assert.IsNotEmpty(expected);
        CollectionAssert.AreEqual(expected, AgentSchemas.Names.ToArray());
    }

    [TestMethod]
    public void TryGetText_EveryName_ReturnsTheCheckedInBytes()
    {
        foreach (string name in AgentSchemas.Names)
        {
            string file = RepositoryFiles.Path("schemas/agent/" + name + ".schema.json");

            Assert.IsTrue(AgentSchemas.TryGetText(name, out string? text), name);

            // Byte for byte: the embedded text is UTF-8 without a byte order mark and has the LF line ends of the file.
            CollectionAssert.AreEqual(File.ReadAllBytes(file), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text), name);
        }
    }

    [TestMethod]
    public void TryGetText_EmbeddedDocument_IsJsonWithAVersionedIdThatNamesTheDocument()
    {
        Assert.IsTrue(AgentSchemas.TryGetText("deck-view", out string? text));

        using var document = JsonDocument.Parse(text);

        Assert.AreEqual("https://json-schema.org/draft/2020-12/schema", document.RootElement.GetProperty("$schema").GetString());
        Assert.StartsWith("https://schemas.powersharp.dev/agent/deck-view/", document.RootElement.GetProperty("$id").GetString()!, StringComparison.Ordinal);
    }

    [TestMethod]
    public void TryGetText_TheHandWrittenSchemaIsEmbeddedToo()
    {
        Assert.Contains("presentation-text", AgentSchemas.Names.ToArray());
        Assert.IsTrue(AgentSchemas.TryGetText("presentation-text", out string? text));
        Assert.Contains("\"$id\": \"https://schemas.powersharp.dev/agent/presentation-text/1.0/presentation-text.schema.json\"", text);
    }

    [TestMethod]
    [DataRow("unknown")]
    [DataRow("operations/unknown")]
    [DataRow("codes")]
    [DataRow("")]
    public void TryGetText_UnknownName_ReturnsFalse(string name)
    {
        Assert.IsFalse(AgentSchemas.TryGetText(name, out string? text));
        Assert.IsNull(text);
    }

    [TestMethod]
    public void Names_DoNotListTheCodeCatalogThatSharesThePrefix()
    {
        // PowerSharp.Agent.Schemas.codes.json is a resource of the same namespace but not a schema document.
        Assert.DoesNotContain("codes", AgentSchemas.Names.ToArray());
    }

    [TestMethod]
    [DataRow("deck-view", "PowerSharp.Agent.Schemas.deck-view.schema.json")]
    [DataRow("operations/setTitle", "PowerSharp.Agent.Schemas.operations.setTitle.schema.json")]
    public void GetResourceName_ReplacesTheDirectorySeparatorWithADot(string name, string expected)
    {
        Assert.AreEqual(expected, AgentSchemas.GetResourceName(name));
    }

    [TestMethod]
    public void GetResourceName_NullName_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(() => AgentSchemas.GetResourceName(null!));
    }
}
