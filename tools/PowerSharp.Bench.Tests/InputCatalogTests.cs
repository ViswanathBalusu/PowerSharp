// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class InputCatalogTests
{
    // The SHA-256 of the three bytes "abc" (FIPS 180-4).
    private const string Abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private static readonly InputCatalog s_catalog = new([new BenchmarkInput("a", Abc, 3, "generated", "MIT"), new BenchmarkInput("real", Abc, 3, "https://example.invalid/deck", "CC0-1.0", "no-such-file.pptx")]);

    [TestMethod]
    public void Check_SameBytes_IsRegistered()
    {
        Assert.AreEqual(new InputCheck("a", Abc, InputState.Registered), s_catalog.Check("a", "abc"u8));
    }

    [TestMethod]
    public void Check_OtherBytes_IsChangedAndCarriesTheNewHash()
    {
        InputCheck check = s_catalog.Check("a", "abd"u8);

        Assert.AreEqual(InputState.Changed, check.State);
        Assert.AreNotEqual(Abc, check.Sha256);
    }

    [TestMethod]
    public void Check_UnknownId_IsUnregistered()
    {
        Assert.AreEqual(InputState.Unregistered, s_catalog.Check("b", "abc"u8).State);
    }

    [TestMethod]
    public void Read_MissingFile_SaysSo()
    {
        Assert.ThrowsExactly<FileNotFoundException>(() => s_catalog.Read("real", AppContext.BaseDirectory));
        Assert.ThrowsExactly<KeyNotFoundException>(() => s_catalog.Read("a", AppContext.BaseDirectory));
        Assert.ThrowsExactly<KeyNotFoundException>(() => s_catalog.Read("b", AppContext.BaseDirectory));
    }

    [TestMethod]
    public void Load_Manifest_ReadsTheEntries()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"inputs\":[{\"id\":\"a\",\"sha256\":\"" + Abc + "\",\"bytes\":3,\"source\":\"generated\",\"license\":\"MIT\"}]}");

            Assert.AreEqual(new BenchmarkInput("a", Abc, 3, "generated", "MIT"), InputCatalog.Load(path).Find("a"));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
