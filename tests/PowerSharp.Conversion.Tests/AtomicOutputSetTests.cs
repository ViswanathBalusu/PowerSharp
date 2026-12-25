// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AtomicOutputSetTests
{
    // A conversion that ends takes its temporary name away. Another one that was just refused that name has to go on to the next, although nothing has the name any more. One that takes the
    // name afterwards must keep its file when the first is disposed, and the names of replaced files must not meet either.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-LOW-025")]
    [Requirement("FR-LOW-033")]
    public void ManyConversionsIntoOneFolder_DoNotMeet(bool overwrite)
    {
        const int Files = 4_000;
        string folder = Directory.CreateTempSubdirectory("powersharp-outputs-").FullName;
        try
        {
            if (overwrite)
            {
                for (int i = 0; i < Files; i++)
                {
                    File.WriteAllText(Path.Combine(folder, $"{i}.txt"), "old");
                }
            }

            _ = Parallel.For(0, Files, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            {
                using var outputs = new AtomicOutputSet(folder, overwrite);
                using (Stream file = outputs.CreateFile($"{i}.txt", "text/plain"))
                {
                    file.WriteByte((byte)i);
                }

                outputs.Commit();
            });

            string[] files = Directory.GetFiles(folder);
            Assert.HasCount(Files, files);
            Assert.IsTrue(files.All(static file => File.ReadAllBytes(file) is [var value] && value == (byte)int.Parse(Path.GetFileNameWithoutExtension(file), System.Globalization.CultureInfo.InvariantCulture)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
