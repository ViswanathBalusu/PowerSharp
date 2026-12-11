// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security;

/// <summary>
/// <c>IRandomSource</c> and <c>RandomSource</c> (T32.03.06, IR-SEC-004, FR-SEC-057): the system source draws from the operating system,
/// the deterministic source is a reproducible byte stream that does not depend on how requests are split, the interface is not part
/// of the public API, and no other file of the security namespace draws randomness.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SEC-004")]
public sealed class RandomSourceTests
{
    // The 64-bit finalizer of SplitMix64 applied to seed + (index + 1) * gamma, written out here independently of the code under test.
    private static byte[] ReferenceStream(ulong seed, int byteCount)
    {
        byte[] result = new byte[byteCount];
        ulong state = seed;
        for (int offset = 0; offset < byteCount; offset += 8)
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                for (int i = 0; i < 8 && offset + i < byteCount; i++)
                {
                    result[offset + i] = (byte)(z >> (8 * i));
                }
            }
        }

        return result;
    }

    [TestMethod]
    [Requirement("FR-SEC-057")]
    [DataRow(0UL, "AFCD1D7B39A820E2F465B9A16A9E786E4F450980185DC406")]
    [DataRow(0x0123456789ABCDEFUL, "9DAA8FA407387A1593D0A1349B5273D5BECC6D992EB7902F")]
    [DataRow(ulong.MaxValue, "202C651B7771D9E4C982F6DB67F89FE9E98172B24CF82F38")]
    public void Deterministic_GivesTheSplitMix64BytesOfTheSeed(ulong seed, string expectedHex)
    {
        // The first expected line is the published SplitMix64 output for seed 0 (0xE220A8397B1DCDAF, 0x6E789E6AA1B965F4,
        // 0x06C45D188009454F), little-endian; the others come from an independent implementation.
        IRandomSource source = RandomSource.CreateDeterministic(seed);

        byte[] bytes = RandomSource.GetBytes(source, 24);

        Assert.AreEqual(expectedHex, Convert.ToHexString(bytes));
        CollectionAssert.AreEqual(ReferenceStream(seed, 24), bytes);
    }

    [TestMethod]
    [Requirement("FR-SEC-057")]
    public void Deterministic_SameSeedGivesTheSameStream_AndOtherSeedsGiveOtherStreams()
    {
        byte[] first = RandomSource.GetBytes(RandomSource.CreateDeterministic(7), 1000);
        byte[] again = RandomSource.GetBytes(RandomSource.CreateDeterministic(7), 1000);
        byte[] other = RandomSource.GetBytes(RandomSource.CreateDeterministic(8), 1000);

        CollectionAssert.AreEqual(first, again);
        CollectionAssert.AreNotEqual(first, other);
        CollectionAssert.AreEqual(ReferenceStream(7, 1000), first);
    }

    [TestMethod]
    [Requirement("FR-SEC-057")]
    public void Deterministic_SplittingRequestsDoesNotChangeTheStream()
    {
        IRandomSource source = RandomSource.CreateDeterministic(42);
        byte[] pieces = new byte[100];
        int[] sizes = [3, 5, 0, 1, 16, 7, 24, 44];
        int offset = 0;
        foreach (int size in sizes)
        {
            source.Fill(pieces.AsSpan(offset, size));
            offset += size;
        }

        Assert.AreEqual(100, offset);
        CollectionAssert.AreEqual(ReferenceStream(42, 100), pieces);
    }

    [TestMethod]
    [Requirement("FR-SEC-057")]
    public void Deterministic_EmptyRequest_ConsumesNothing()
    {
        IRandomSource source = RandomSource.CreateDeterministic(1);

        source.Fill([]);
        byte[] bytes = RandomSource.GetBytes(source, 8);

        CollectionAssert.AreEqual(ReferenceStream(1, 8), bytes);
    }

    [TestMethod]
    [Requirement("FR-SEC-057")]
    public void Deterministic_ConcurrentRequests_EachByteIsHandedOutOnce()
    {
        const int Threads = 32;
        const int BlockBytes = 8;
        IRandomSource source = RandomSource.CreateDeterministic(99);
        byte[][] blocks = new byte[Threads][];

        Parallel.For(0, Threads, new ParallelOptions { MaxDegreeOfParallelism = Threads }, i =>
        {
            blocks[i] = RandomSource.GetBytes(source, BlockBytes);
        });

        // The requests are 8 bytes each, so every block is one whole value of the stream, in whatever order the threads ran.
        byte[] reference = ReferenceStream(99, Threads * BlockBytes);
        string[] expected = [.. Enumerable.Range(0, Threads).Select(i => Convert.ToHexString(reference.AsSpan(i * BlockBytes, BlockBytes))).Order(StringComparer.Ordinal)];
        string[] actual = [.. blocks.Select(Convert.ToHexString).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void System_FillsWithRandomBytes_ThatDifferBetweenCalls()
    {
        byte[] first = RandomSource.GetBytes(RandomSource.System, 64);
        byte[] second = RandomSource.GetBytes(RandomSource.System, 64);

        CollectionAssert.AreNotEqual(first, second);
        Assert.IsTrue(first.Any(b => b != 0), "64 random bytes are not all zero.");
        Assert.AreEqual(0, RandomSource.GetBytes(RandomSource.System, 0).Length);
    }

    [TestMethod]
    public void Resolve_WithoutASeed_GivesTheSystemSource_AndWithOneTheDeterministicSource()
    {
        Assert.AreSame(RandomSource.System, RandomSource.Resolve(null));

        byte[] bytes = RandomSource.GetBytes(RandomSource.Resolve(5UL), 16);

        CollectionAssert.AreEqual(ReferenceStream(5, 16), bytes);
    }

    [TestMethod]
    public void GetBytes_RejectsNullSourceAndNegativeCount()
    {
        Assert.Throws<ArgumentNullException>(() => RandomSource.GetBytes(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => RandomSource.GetBytes(RandomSource.System, -1));
    }

    [TestMethod]
    [Requirement("IR-SEC-004")]
    public void TheRandomSourceTypes_AreNotPartOfThePublicApi()
    {
        Assembly assembly = typeof(Presentation).Assembly;

        Assert.IsFalse(typeof(IRandomSource).IsVisible, "IRandomSource is internal.");
        Assert.IsFalse(typeof(IRandomSource).IsPublic);
        Assert.IsFalse(typeof(RandomSource).IsVisible);

        // No public or protected member of an exported type takes or returns an IRandomSource or a RandomSource.
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        List<string> leaks = [];
        foreach (Type type in assembly.GetExportedTypes())
        {
            foreach (MemberInfo member in type.GetMembers(All))
            {
                bool visible = member switch
                {
                    MethodBase method => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly,
                    FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
                    PropertyInfo property => (property.GetMethod?.IsPublic ?? false) || (property.GetMethod?.IsFamily ?? false) || (property.SetMethod?.IsPublic ?? false),
                    _ => false,
                };
                if (!visible)
                {
                    continue;
                }

                IEnumerable<Type> used = member switch
                {
                    MethodBase method => method.GetParameters().Select(p => p.ParameterType).Append((method as MethodInfo)?.ReturnType ?? typeof(void)),
                    FieldInfo field => [field.FieldType],
                    PropertyInfo property => [property.PropertyType],
                    _ => [],
                };
                if (used.Any(t => t == typeof(IRandomSource) || t == typeof(RandomSource)))
                {
                    leaks.Add(type.FullName + "." + member.Name);
                }
            }
        }

        CollectionAssert.AreEqual(Array.Empty<string>(), leaks);
    }

    [TestMethod]
    [Requirement("IR-SEC-004")]
    public void OnlyRandomSource_DrawsRandomnessInTheSecurityNamespace()
    {
        string directory = Path.Combine(FindRepositoryRoot(), "src", "PowerSharp", "Security");
        string[] banned = ["RandomNumberGenerator", "new Random(", "Random.Shared", "Guid.NewGuid", "Environment.TickCount", "Stopwatch.GetTimestamp"];
        List<string> violations = [];
        foreach (string file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(file);
            if (name == "RandomSource.cs")
            {
                continue;
            }

            int lineNumber = 0;
            foreach (string line in File.ReadLines(file))
            {
                lineNumber++;
                string code = line.TrimStart();
                if (code.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (string token in banned)
                {
                    if (code.Contains(token, StringComparison.Ordinal))
                    {
                        violations.Add(name + ":" + lineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) + " uses " + token);
                    }
                }
            }
        }

        CollectionAssert.AreEqual(Array.Empty<string>(), violations);
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found above the test directory.");
    }
}
