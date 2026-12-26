// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// No type initializer of a library takes more than 1 ms or allocates more than 64 KB (NFR-NFR-134, T35.08.04). The types with a static
/// constructor are initialized one after the other in a load context per library, so that nothing of the library has run before; where one
/// triggers another, the work of each still lies in some measurement. The time is that of the calling thread without the time of the JIT
/// compiler. A type over a limit is measured again in new contexts of its own, where the static constructors that it triggers count as part of
/// it, and the smallest values count, so that a garbage collection or the first use of a part of the runtime does not decide.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-134")]
[DoNotParallelize]
public sealed class TypeInitializerTests
{
    private const double MaxMilliseconds = 1.0;
    private const long MaxBytes = 64 * 1024;
    private const int Retries = 6;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void TypeInitializers_OfTheLibraries_StayWithinTimeAndAllocationLimits()
    {
        LayeringManifest manifest = RepositoryReader.ReadManifest();
        CompiledAssembly[] libraries =
        [
            .. RepositoryReader.ReadCompiledAssemblies()
                .Where(assembly => manifest.Assemblies.TryGetValue(assembly.Name, out AssemblyDefinition? definition) && definition.Kind is "library" or "tool"),
        ];
        Assert.IsNotEmpty(libraries, "No compiled assembly was found; see layering-assemblies.txt.");
        Resolver resolver = new(libraries);

        List<string> violations = [];
        int audited = 0;
        foreach (CompiledAssembly library in libraries)
        {
            Context shared = new(resolver);
            try
            {
                Assembly assembly = shared.LoadFromAssemblyPath(library.Path);
                shared.LoadReferences(assembly);
                foreach (Type type in assembly.GetTypes().Where(static type => type.TypeInitializer is not null).OrderBy(static type => type.MetadataToken))
                {
                    audited++;
                    int token = type.MetadataToken;
                    Cost best = MeasureClosed(type);
                    for (int i = 0; i < Retries && best.IsOverTheLimits; i++)
                    {
                        Cost next = Measure(resolver, library.Path, token);
                        best = next with { Milliseconds = Math.Min(best.Milliseconds, next.Milliseconds), Bytes = Math.Min(best.Bytes, next.Bytes) };
                    }

                    if (best.IsOverTheLimits)
                    {
                        violations.Add(string.Create(CultureInfo.InvariantCulture, $"{library.Name}: {best.Type} takes {best.Milliseconds:F2} ms and allocates {best.Bytes} bytes."));
                    }
                }
            }
            finally
            {
                shared.Unload();
            }
        }

        TestContext.WriteLine($"Audited type initializers: {audited}");
        Assert.IsGreaterThan(100, audited);
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Measure_InitializerThatBuildsALargeTable_IsOverTheLimits()
    {
        Assert.IsTrue(MeasureInitializer(typeof(LargeTable)).IsOverTheLimits);
    }

    [TestMethod]
    public void Measure_InitializerOfASmallTable_IsWithinTheLimits()
    {
        Cost cost = MeasureInitializer(typeof(SmallTable));

        Assert.IsLessThanOrEqualTo(MaxBytes, cost.Bytes);
    }

    private static Cost Measure(Resolver resolver, string path, int token)
    {
        Context context = new(resolver);
        try
        {
            Assembly assembly = context.LoadFromAssemblyPath(path);

            // Loading an assembly is no part of an initializer: load what this one refers to before the clock starts.
            context.LoadReferences(assembly);
            Type type = assembly.ManifestModule.ResolveType(token);
            return MeasureClosed(type);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// Measures the initializer of a type; of a generic type that of the first closed form whose initializer runs. A table per enumeration
    /// works only for the enumerations that the library has a table for, so those of its assembly are tried one by one.
    /// </summary>
    private static Cost MeasureClosed(Type type)
    {
        foreach (Type closed in Closings(type))
        {
            try
            {
                return MeasureInitializer(closed);
            }
            catch (TypeInitializationException) when (type.ContainsGenericParameters)
            {
                // Not a type argument that the initializer is made for; try the next one.
            }
        }

        throw new InvalidOperationException($"{type} cannot be closed for the audit; add a candidate type argument.");
    }

    private static IEnumerable<Type> Closings(Type definition)
    {
        if (!definition.ContainsGenericParameters)
        {
            yield return definition;
            yield break;
        }

        Type[] parameters = definition.GetGenericArguments();
        IEnumerable<Type> candidates = new[] { typeof(object), typeof(int), typeof(DayOfWeek) }
            .Concat(definition.Assembly.GetTypes().Where(static type => !type.IsAbstract && !type.ContainsGenericParameters).OrderBy(static type => type.MetadataToken));
        foreach (Type candidate in candidates)
        {
            Type closed;
            try
            {
                closed = definition.MakeGenericType([.. parameters.Select(parameter => Argument(parameter, candidate))]);
            }
            catch (ArgumentException)
            {
                // The candidate breaks a constraint.
                continue;
            }

            yield return closed;
        }
    }

    // The candidate stands for a parameter whose constraints it meets; any other parameter takes its constraint where that names a type.
    private static Type Argument(Type parameter, Type candidate)
    {
        Type[] constraints = parameter.GetGenericParameterConstraints();
        return constraints.All(constraint => constraint.ContainsGenericParameters || constraint.IsAssignableFrom(candidate))
            ? candidate
            : constraints.FirstOrDefault(static c => c != typeof(ValueType) && c != typeof(Enum) && !c.ContainsGenericParameters) ?? candidate;
    }

    private static Cost MeasureInitializer(Type type)
    {
        RuntimeTypeHandle handle = type.TypeHandle;
        TimeSpan compiled = JitInfo.GetCompilationTime(currentThread: true);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        RuntimeHelpers.RunClassConstructor(handle);
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        TimeSpan own = elapsed - (JitInfo.GetCompilationTime(currentThread: true) - compiled);
        return new Cost(type.FullName ?? type.Name, Math.Max(0, own.TotalMilliseconds), bytes);
    }

    private sealed record Cost(string Type, double Milliseconds, long Bytes)
    {
        public bool IsOverTheLimits => Milliseconds > MaxMilliseconds || Bytes > MaxBytes;
    }

    private static class LargeTable
    {
        internal static readonly int[] Values = new int[100_000];
    }

    private static class SmallTable
    {
        internal static readonly int[] Values = new int[16];
    }

    /// <summary>Finds the files of the libraries, of their packages and of the shared frameworks.</summary>
    private sealed class Resolver
    {
        private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);

        public Resolver(IReadOnlyList<CompiledAssembly> libraries)
        {
            foreach (CompiledAssembly library in libraries)
            {
                _files[library.Name] = library.Path;
            }

            string packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            foreach (CompiledAssembly library in libraries)
            {
                AddPackages(Path.ChangeExtension(library.Path, ".deps.json"), packages);
            }

            // The ASP.NET Core framework that some adapters use lies beside the framework that runs the tests.
            var runtime = new DirectoryInfo(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
            string aspNet = Path.Combine(runtime.Parent!.Parent!.FullName, "Microsoft.AspNetCore.App");
            string? version = Directory.Exists(aspNet)
                ? Directory.EnumerateDirectories(aspNet).Where(folder => Path.GetFileName(folder).StartsWith(string.Create(CultureInfo.InvariantCulture, $"{Environment.Version.Major}."), StringComparison.Ordinal)).Order(StringComparer.Ordinal).LastOrDefault()
                : null;
            if (version is not null)
            {
                foreach (string file in Directory.EnumerateFiles(version, "*.dll"))
                {
                    _files.TryAdd(Path.GetFileNameWithoutExtension(file), file);
                }
            }
        }

        public string? Find(string name)
        {
            return _files.GetValueOrDefault(name);
        }

        private void AddPackages(string depsFile, string packages)
        {
            if (!File.Exists(depsFile))
            {
                return;
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(depsFile));
            JsonElement libraries = document.RootElement.GetProperty("libraries");
            foreach (JsonProperty target in document.RootElement.GetProperty("targets").EnumerateObject())
            {
                foreach (JsonProperty library in target.Value.EnumerateObject())
                {
                    if (!library.Value.TryGetProperty("runtime", out JsonElement runtime)
                        || !libraries.TryGetProperty(library.Name, out JsonElement description)
                        || !description.TryGetProperty("path", out JsonElement path))
                    {
                        continue;
                    }

                    foreach (JsonProperty asset in runtime.EnumerateObject())
                    {
                        string file = Path.Combine(packages, path.GetString()!, asset.Name);
                        if (File.Exists(file))
                        {
                            _files.TryAdd(Path.GetFileNameWithoutExtension(file), file);
                        }
                    }
                }
            }
        }
    }

    private sealed class Context(Resolver resolver) : AssemblyLoadContext(isCollectible: true)
    {
        public void LoadReferences(Assembly assembly)
        {
            Queue<Assembly> open = new([assembly]);
            HashSet<string> seen = new(StringComparer.Ordinal);
            while (open.TryDequeue(out Assembly? next))
            {
                foreach (AssemblyName reference in next.GetReferencedAssemblies())
                {
                    if (seen.Add(reference.Name!) && resolver.Find(reference.Name!) is not null)
                    {
                        open.Enqueue(LoadFromAssemblyName(reference));
                    }
                }
            }
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // A framework assembly that the test process has is shared; everything of the libraries is loaded anew.
            string name = assemblyName.Name!;
            string? file = resolver.Find(name);
            if (file is null || (!name.StartsWith("PowerSharp", StringComparison.Ordinal) && Default.Assemblies.Any(loaded => loaded.GetName().Name == name)))
            {
                return null;
            }

            return LoadFromAssemblyPath(file);
        }
    }
}
