// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Numerics;
using System.Runtime.Intrinsics;
using PowerSharp.Architecture.Tests.Determinism;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests
{
    /// <summary>Scene code follows the rules of spec 24 section 6.19 (T24.19.06, NFR-SCN-009): see <see cref="DeterminismScans"/>.</summary>
    [TestClass]
    [TestCategory(TestCategories.Unit)]
    [Requirement("NFR-SCN-009")]
    public sealed class SceneDeterminismRulesTests
    {
        private const string Rendering = "PowerSharp.Rendering";
        private const string SceneFolder = "src/PowerSharp.Rendering/Scene";
        private const string Fixtures = "PowerSharp.Architecture.Tests.Fixtures.SceneDeterminism.";

        /// <summary>The sites that break no rule although the scan finds them, with the reason. One that is not found any more fails the test.</summary>
        private static readonly Dictionary<string, string> s_exceptions = new(StringComparer.Ordinal)
        {
            [Rendering + ".Scene.AnimatedSceneBuilder::GetBoxes"] = "It replaces the value of every key by one that depends on that value only.",
            [Rendering + ".SceneOverrides::FromAnimationState"] = "It makes another dictionary, which is looked up by key.",
            [Rendering + ".SceneOverrides::With"] = "It makes another dictionary, which is looked up by key.",
        };

        [TestMethod]
        public void SceneCode_FollowsTheRules()
        {
            string path = RepositoryReader.ReadCompiledAssemblies().Single(static assembly => assembly.Name == Rendering).Path;
            HashSet<string> published = ReadPublicTypesOfTheFolder();

            (IReadOnlyList<DeterminismSite> sites, int methods) = DeterminismScans.Find(
                File.ReadAllBytes(path), type => type.StartsWith(Rendering + ".Scene.", StringComparison.Ordinal) || published.Contains(type));

            Assert.IsGreaterThan(1_000, methods, "Too few methods were found; the check would pass without checking anything.");
            string[] violations = [.. sites.Where(static site => !s_exceptions.ContainsKey(site.Name)).Select(static site => site.Name + " uses " + site.Use)];
            Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
            string[] unused = [.. s_exceptions.Keys.Where(name => sites.All(site => site.Name != name)).Order(StringComparer.Ordinal)];
            Assert.IsEmpty(unused, "These exceptions are not needed: " + string.Join(", ", unused));
        }

        [TestMethod]
        [DataRow("DictionaryEmitter", "the order of Dictionary`2.GetEnumerator")]
        [DataRow("KeysEmitter", "the order of Dictionary`2.get_Keys")]
        [DataRow("StoredValuesEmitter", "the order of IReadOnlyDictionary`2.get_Values")]
        [DataRow("InterfaceEmitter", "the order of the pairs of a dictionary in IEnumerable`1.GetEnumerator")]
        [DataRow("LambdaEmitter", "the order of HashSet`1.GetEnumerator")]
        [DataRow("LinqPairsEmitter", "the order of the pairs of a dictionary in Enumerable.Select")]
        [DataRow("LinqSetEmitter", "the order of HashSet`1 in Enumerable.Select")]
        [DataRow("AddRangeEmitter", "the order of FrozenSet`1 in List`1.AddRange")]
        [DataRow("ConcurrentEmitter", "the order of ConcurrentDictionary`2.GetEnumerator")]
        [DataRow("FusedEmitter", "the arithmetic Single.FusedMultiplyAdd")]
        [DataRow("EstimateEmitter", "the arithmetic Vector2.MultiplyAddEstimate")]
        [DataRow("VectorEmitter", "the arithmetic Vector128.Create")]
        [DataRow("WideVectorEmitter", "the arithmetic Vector`1.get_Count")]
        public void AFixtureThatBreaksARule_IsFound(string type, string use)
        {
            IReadOnlyList<DeterminismSite> sites = Scan(type);

            Assert.Contains(new DeterminismSite(Fixtures + type, "Emit", use), sites, string.Join(Environment.NewLine, sites));
        }

        [TestMethod]
        [DataRow("LookupEmitter")]
        [DataRow("SortingEmitter")]
        [DataRow("ListEmitter")]
        public void AFixtureThatFollowsTheRules_IsNotFound(string type)
        {
            IReadOnlyList<DeterminismSite> sites = Scan(type);

            Assert.IsEmpty(sites, string.Join(Environment.NewLine, sites));
        }

        private static IReadOnlyList<DeterminismSite> Scan(string type)
        {
            (IReadOnlyList<DeterminismSite> sites, int methods) = DeterminismScans.Find(File.ReadAllBytes(typeof(SceneDeterminismRulesTests).Assembly.Location), name => name == Fixtures + type);
            Assert.IsGreaterThan(0, methods, type);
            return sites;
        }

        // The folder also holds types of the namespace PowerSharp.Rendering, one or more in a file.
        private static HashSet<string> ReadPublicTypesOfTheFolder()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (string path in Directory.EnumerateFiles(Path.Combine(RepositoryReader.Root, SceneFolder), "*.cs", SearchOption.AllDirectories))
            {
                string text = Security.CodeMasker.Mask(File.ReadAllText(path));
                if (text.Contains("\nnamespace " + Rendering + ";", StringComparison.Ordinal))
                {
                    foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(text, @"^(?:\w+ )+(?:class|struct|record) (\w+)", System.Text.RegularExpressions.RegexOptions.Multiline))
                    {
                        _ = names.Add(Rendering + "." + match.Groups[1].Value);
                    }
                }
            }

            Assert.Contains(Rendering + ".SceneMetrics", names);
            return names;
        }
    }
}

namespace PowerSharp.Architecture.Tests.Fixtures.SceneDeterminism
{
    // Emitters that the scan must tell apart. They are compiled, but never run.
    internal static class DictionaryEmitter
    {
        internal static void Emit(Dictionary<string, int> values, List<int> output)
        {
            foreach (KeyValuePair<string, int> pair in values)
            {
                output.Add(pair.Value);
            }
        }
    }

    internal static class KeysEmitter
    {
        internal static void Emit(Dictionary<string, int> values, List<string> output)
        {
            foreach (string key in values.Keys)
            {
                output.Add(key);
            }
        }
    }

    internal static class StoredValuesEmitter
    {
        internal static int Emit(IReadOnlyDictionary<string, int> values, Func<IEnumerable<int>, int> draw)
        {
            IEnumerable<int> all = values.Values;
            return draw(all) + draw(all);
        }
    }

    internal static class InterfaceEmitter
    {
        internal static void Emit(IReadOnlyDictionary<string, int> values, List<int> output)
        {
            foreach (KeyValuePair<string, int> pair in values)
            {
                output.Add(pair.Value);
            }
        }
    }

    internal static class LambdaEmitter
    {
        internal static Action Emit(HashSet<int> values, List<int> output)
        {
            return () =>
            {
                foreach (int value in values)
                {
                    output.Add(value);
                }
            };
        }
    }

    internal static class LinqPairsEmitter
    {
        internal static int[] Emit(Dictionary<string, int> values)
        {
            return [.. values.Select(static pair => pair.Value)];
        }
    }

    internal sealed class LinqSetEmitter
    {
        private readonly HashSet<int> _values = [];

        internal int[] Emit(int offset)
        {
            _ = _values.Add(offset);
            return [.. _values.Select(value => value + offset)];
        }
    }

    internal static class AddRangeEmitter
    {
        private static readonly FrozenSet<int> s_values = new[] { 1, 2 }.ToFrozenSet();

        internal static void Emit(List<int> output)
        {
            output.AddRange(s_values);
        }
    }

    internal static class ConcurrentEmitter
    {
        internal static void Emit(ConcurrentDictionary<string, int> values, List<int> output)
        {
            foreach (KeyValuePair<string, int> pair in values)
            {
                output.Add(pair.Value);
            }
        }
    }

    internal static class FusedEmitter
    {
        internal static float Emit(float a, float b, float c)
        {
            return float.FusedMultiplyAdd(a, b, c);
        }
    }

    internal static class EstimateEmitter
    {
        internal static Vector2 Emit(Vector2 a, Vector2 b, Vector2 c)
        {
            return Vector2.MultiplyAddEstimate(a, b, c);
        }
    }

    internal static class VectorEmitter
    {
        internal static float Emit(float value)
        {
            return (Vector128.Create(value) * 2).ToScalar();
        }
    }

    internal static class WideVectorEmitter
    {
        internal static int Emit()
        {
            return Vector<float>.Count;
        }
    }

    internal static class LookupEmitter
    {
        internal static int Emit(Dictionary<string, int> values, HashSet<string> seen, string key)
        {
            values[key] = values.GetValueOrDefault(key) + 1;
            return seen.Add(key) && values.TryGetValue(key, out int value) && !values.Keys.Any(static other => other.Length == 0) ? value : values.Count;
        }
    }

    internal static class SortingEmitter
    {
        internal static int[] Emit(HashSet<int> values)
        {
            return values.Any(static value => value > 0) ? [.. values.Order()] : [];
        }
    }

    internal static class ListEmitter
    {
        internal static void Emit(Dictionary<int, int[]> known, int[][] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                known.Add(i, [.. values[i].Select(static value => value + 1)]);
            }
        }

        internal static void Emit(List<KeyValuePair<string, int>> values, List<int> output)
        {
            foreach (KeyValuePair<string, int> pair in values)
            {
                output.Add(pair.Value);
            }
        }
    }
}
