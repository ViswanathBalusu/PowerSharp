// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>
/// The payloads, the traps and the measuring helpers of the safe XML attack suite (T06.06.09, <see cref="XmlAttackTests"/>): the classic
/// XML attacks as strings and streams, a canary file and a loopback listener that show whether anything was fetched, a resolver that
/// proves the payloads are real attacks, and a probe that reports the outcome, the allocation and the time of one read.
/// </summary>
internal static class XmlAttackFixtures
{
    /// <summary>The part name that failures name.</summary>
    public const string PartName = "/ppt/slides/slide1.xml";

    /// <summary>The content of the canary file; it must never show up in a trace, a message or a diagnostic.</summary>
    public const string Secret = "PS-CANARY-SECRET-7f3a91";

    /// <summary>The names of the targets that an external reference can point at (see <see cref="CanaryTrap.Target"/>).</summary>
    public static readonly string[] Targets = ["file", "file-localhost", "file-unc", "unc-path", "http", "ftp"];

    /// <summary>The shapes of an external reference (see <see cref="Payload"/>).</summary>
    public static readonly string[] Shapes = ["general-entity", "external-subset", "public-subset", "public-id-as-path", "parameter-entity", "attribute-entity", "unparsed-entity"];

    /// <summary>The most that a read of a small attack payload may take; the payloads are a few kilobytes and a read takes milliseconds.</summary>
    public static readonly TimeSpan MaxElapsed = TimeSpan.FromSeconds(5);

    /// <summary>The most that a read of a payload that fails early may allocate: far below what any expansion would need.</summary>
    public const long EarlyFailureAllocation = 1024L * 1024;

    /// <summary>Creates an operation over the limits with a collecting sink.</summary>
    public static OperationScope NewScope(CollectingDiagnosticsSink sink, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    /// <summary>Gets the UTF-8 bytes of a document without a byte order mark.</summary>
    public static MemoryStream Utf8(string xml)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(xml));
    }

    /// <summary>Gets the codes of the diagnostics that a sink collected.</summary>
    public static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    /// <summary>Gets the display name of a data row of two names (shape and target).</summary>
    public static string DisplayName(System.Reflection.MethodInfo method, object?[]? data)
    {
        return method.Name + "(" + string.Join(", ", data ?? []) + ")";
    }

    /// <summary>Creates the classic billion-laughs document: <paramref name="levels"/> levels that each repeat the one below ten times.</summary>
    public static string BillionLaughs(int levels = 9)
    {
        var builder = new StringBuilder("<?xml version=\"1.0\"?>\n<!DOCTYPE lolz [\n<!ENTITY lol \"lol\">\n");
        for (int level = 1; level <= levels; level++)
        {
            string below = level == 1 ? "lol" : "lol" + (level - 1).ToString(CultureInfo.InvariantCulture);
            builder.Append("<!ENTITY lol").Append(level.ToString(CultureInfo.InvariantCulture)).Append(" \"");
            for (int i = 0; i < 10; i++)
            {
                builder.Append('&').Append(below).Append(';');
            }

            builder.Append("\">\n");
        }

        return builder.Append("]>\n<lolz>&lol").Append(levels.ToString(CultureInfo.InvariantCulture)).Append(";</lolz>").ToString();
    }

    /// <summary>
    /// Creates the quadratic blow-up document: one entity of <paramref name="entityLength"/> characters referenced <paramref name="references"/>
    /// times, so that a few hundred kilobytes expand to billions of characters without any nesting.
    /// </summary>
    public static string QuadraticBlowup(int entityLength, int references)
    {
        StringBuilder builder = new StringBuilder("<!DOCTYPE a [<!ENTITY x \"").Append('x', entityLength).Append("\">]><a>");
        for (int i = 0; i < references; i++)
        {
            builder.Append("&x;");
        }

        return builder.Append("</a>").ToString();
    }

    /// <summary>Creates a document of <paramref name="depth"/> nested elements, closed or not.</summary>
    public static string Nested(int depth, bool closed)
    {
        var builder = new StringBuilder(depth * (closed ? 7 : 3));
        for (int i = 0; i < depth; i++)
        {
            builder.Append("<e>");
        }

        if (closed)
        {
            for (int i = 0; i < depth; i++)
            {
                builder.Append("</e>");
            }
        }

        return builder.ToString();
    }

    /// <summary>Creates the document of one external reference of a shape that points at a target.</summary>
    /// <param name="shape">One of <see cref="Shapes"/>.</param>
    /// <param name="uri">The system identifier.</param>
    public static string Payload(string shape, string uri)
    {
        return shape switch
        {
            "general-entity" => "<!DOCTYPE a [<!ENTITY xxe SYSTEM \"" + uri + "\">]><a>&xxe;</a>",
            "external-subset" => "<!DOCTYPE a SYSTEM \"" + uri + "\"><a/>",
            "public-subset" => "<!DOCTYPE a PUBLIC \"-//PS//DTD Attack//EN\" \"" + uri + "\"><a/>",
            "public-id-as-path" => "<!DOCTYPE a PUBLIC \"" + uri + "\" \"" + uri + "\"><a/>",
            "parameter-entity" => "<!DOCTYPE a [<!ENTITY % p SYSTEM \"" + uri + "\"> %p;]><a/>",
            "attribute-entity" => "<!DOCTYPE a [<!ENTITY xxe SYSTEM \"" + uri + "\">]><a v=\"&xxe;\"/>",
            "unparsed-entity" => "<!DOCTYPE a [<!NOTATION n SYSTEM \"x\"><!ENTITY u SYSTEM \"" + uri + "\" NDATA n>]><a/>",
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown shape."),
        };
    }

    /// <summary>Reads a document and returns what happened, how much it allocated and how long it took.</summary>
    /// <remarks>
    /// Only the exceptions that the readers document are caught: <see cref="XmlException"/>, <see cref="ResourceLimitExceededException"/>
    /// and <see cref="CorruptDocumentException"/>. Any other exception escapes and fails the test, so an attack that finds an unexpected
    /// failure mode is seen.
    /// </remarks>
    public static AttackOutcome Attack(Stream input, OperationScope scope, SafeXmlReaderOptions? options = null)
    {
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        var trace = new StringBuilder();
        long valueChars = 0;
        int nodes = 0;
        Exception? failure = null;
        try
        {
            using XmlReader reader = SafeXml.CreateReader(input, options ?? SafeXmlReaderOptions.Default, scope, PartName);
            while (reader.Read())
            {
                nodes++;
                if (trace.Length < 4096)
                {
                    trace.Append(reader.NodeType).Append(':').Append(reader.Name);
                }

                if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
                {
                    string value = reader.Value;
                    valueChars += value.Length;
                    if (trace.Length < 4096)
                    {
                        trace.Append('=').Append(value.Length <= 64 ? value : value[..64] + "...");
                    }
                }

                if (trace.Length < 4096)
                {
                    trace.Append('|');
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or ResourceLimitExceededException or CorruptDocumentException)
        {
            failure = exception;
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(started);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        return new AttackOutcome(failure, trace.ToString(), nodes, valueChars, allocated, elapsed);
    }

    /// <summary>What one read of an attack payload did.</summary>
    /// <param name="Failure">The documented exception that ended the read, or <see langword="null"/> when the read ran to the end.</param>
    /// <param name="Trace">The nodes that were read, up to a few kilobytes of them.</param>
    /// <param name="Nodes">The number of nodes that were read.</param>
    /// <param name="ValueChars">The total length of the text, CDATA and whitespace nodes that were read.</param>
    /// <param name="AllocatedBytes">The bytes that the calling thread allocated during the read.</param>
    /// <param name="Elapsed">The time that the read took.</param>
    internal sealed record AttackOutcome(Exception? Failure, string Trace, int Nodes, long ValueChars, long AllocatedBytes, TimeSpan Elapsed)
    {
        /// <summary>Asserts that the read failed with <typeparamref name="TException"/>, within the time bound and the allocation bound.</summary>
        public TException AssertFailed<TException>(long maxAllocatedBytes)
            where TException : Exception
        {
            Assert.IsNotNull(Failure, "The read was expected to fail; its trace was: " + Trace);
            Assert.IsInstanceOfType<TException>(Failure);
            AssertBounded(maxAllocatedBytes);
            return (TException)Failure;
        }

        /// <summary>Asserts that the read ran to the end, within the time bound and the allocation bound.</summary>
        public void AssertRead(long maxAllocatedBytes)
        {
            Assert.IsNull(Failure, "The read was expected to succeed but failed with: " + Failure);
            AssertBounded(maxAllocatedBytes);
        }

        /// <summary>Asserts the time bound and the allocation bound.</summary>
        public void AssertBounded(long maxAllocatedBytes)
        {
            Assert.IsLessThan(maxAllocatedBytes, AllocatedBytes, "The read allocated " + AllocatedBytes + " bytes.");
            Assert.IsLessThan(MaxElapsed, Elapsed, "The read took " + Elapsed + ".");
        }
    }

    /// <summary>
    /// Everything that an external reference could reach, and a way to see whether it was reached: a canary file that no reader may
    /// open, held open with no sharing so that an attempt shows as a sharing violation, and a listener on the loopback address that no
    /// reader may connect to. The UNC targets name the loopback address, so a resolver that followed them would fail or hang visibly.
    /// </summary>
    internal sealed class CanaryTrap : IDisposable
    {
        private readonly TestTempDirectory _temp = new();
        private readonly FileStream _lock;
        private readonly TcpListener _listener;

        /// <summary>Initializes a new instance: creates the canary, locks it and starts listening.</summary>
        public CanaryTrap()
        {
            FilePath = _temp.WriteAllText("canary.txt", Secret);
            _lock = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None);
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        }

        /// <summary>Gets the path of the canary file.</summary>
        public string FilePath { get; }

        /// <summary>Gets the port that the listener is on.</summary>
        public int Port { get; }

        /// <summary>Gets a value indicating whether anything connected to the listener, which a connection attempt does before it is accepted.</summary>
        public bool WasContacted => _listener.Pending();

        /// <summary>Gets the system identifier of a target.</summary>
        /// <param name="name">One of <see cref="Targets"/>.</param>
        public string Target(string name)
        {
            string forwardSlashes = FilePath.Replace('\\', '/');
            return name switch
            {
                "file" => new Uri(FilePath).AbsoluteUri,
                "file-localhost" => "file://localhost" + (forwardSlashes.StartsWith('/') ? forwardSlashes : "/" + forwardSlashes),
                "file-unc" => "file://127.0.0.1/ps-share/canary.xml",
                "unc-path" => "\\\\127.0.0.1\\ps-share\\canary.xml",
                "http" => "http://127.0.0.1:" + Port.ToString(CultureInfo.InvariantCulture) + "/evil.dtd",
                "ftp" => "ftp://127.0.0.1:" + Port.ToString(CultureInfo.InvariantCulture) + "/evil.dtd",
                _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown target."),
            };
        }

        /// <summary>Asserts that nothing connected to the listener and that nothing of the canary reached the outcome.</summary>
        public void AssertUntouched(AttackOutcome outcome)
        {
            Assert.IsFalse(WasContacted, "The loopback listener was contacted.");
            Assert.DoesNotContain(Secret, outcome.Trace);
            if (outcome.Failure is { } failure)
            {
                // A resolver that tried the canary would have failed on the sharing violation, and said so.
                Assert.DoesNotContain(Secret, failure.ToString());
                Assert.DoesNotContain("used by another process", failure.ToString());
                Assert.DoesNotContain(FilePath, failure.Message);
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _listener.Stop();
            _lock.Dispose();
            _temp.Dispose();
        }
    }

    /// <summary>
    /// A resolver that records what it is asked for and, for the targets that the trap watches, does what a careless resolver does:
    /// connects to the listener and opens the canary. It proves that the payloads are attacks (a permissive reader asks for the
    /// target) and that the trap sees them.
    /// </summary>
    internal sealed class ProbingResolver : XmlResolver, IDisposable
    {
        private readonly List<TcpClient> _clients = [];

        /// <summary>Gets the addresses that were asked for, in order.</summary>
        public List<Uri> Requests { get; } = [];

        /// <summary>Gets the number of times that the canary could not be opened because the trap holds it, which is an attempt to open it.</summary>
        public int CanaryOpenAttempts { get; private set; }

        /// <inheritdoc />
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            Requests.Add(absoluteUri);
            if (absoluteUri.Scheme == Uri.UriSchemeHttp)
            {
                // Kept open until the resolver is disposed, so that the connection is still pending when the trap is asked.
                var client = new TcpClient();
                _clients.Add(client);
                client.Connect(absoluteUri.Host, absoluteUri.Port);
            }
            else if (absoluteUri.IsFile && !absoluteUri.IsUnc)
            {
                try
                {
                    using FileStream stream = File.Open(absoluteUri.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                }
                catch (IOException)
                {
                    CanaryOpenAttempts++;
                }
            }

            // Both a general entity and a DTD can read a comment.
            return new MemoryStream(Encoding.UTF8.GetBytes("<!-- probe -->"));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            foreach (TcpClient client in _clients)
            {
                client.Dispose();
            }
        }
    }

    /// <summary>A stream that serves a head and then an endless repetition of a pattern, and counts what it served; a reader that does not stop reads for ever.</summary>
    internal sealed class EndlessStream(byte[] head, byte[] pattern) : Stream
    {
        private long _served;

        /// <summary>Gets the number of bytes that reads returned.</summary>
        public long BytesServed => Interlocked.Read(ref _served);

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        /// <inheritdoc />
        public override int Read(Span<byte> buffer)
        {
            long position = Interlocked.Read(ref _served);
            int count = Math.Min(buffer.Length, 8192);
            for (int i = 0; i < count; i++)
            {
                long at = position + i;
                buffer[i] = at < head.Length ? head[at] : pattern[(at - head.Length) % pattern.Length];
            }

            _ = Interlocked.Add(ref _served, count);
            return count;
        }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
