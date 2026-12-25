// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Pipelines;
using System.Text;
using PowerSharp.Mcp.Transports;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Transports;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-120")]
public sealed class InterruptibleInputTests
{
    [TestMethod]
    public async Task ReadAsync_Cancelled_EndsAtOnceAndLosesNothing()
    {
        var pipe = new Pipe();
        using var input = new InterruptibleInput(pipe.Reader.AsStream());
        byte[] buffer = new byte[3];
        using (var stop = new CancellationTokenSource())
        {
            Task<int> waiting = input.ReadAsync(buffer, stop.Token).AsTask();
            Assert.IsFalse(waiting.IsCompleted);
            await stop.CancelAsync();
            _ = await Assert.ThrowsAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(30)));
        }

        _ = await pipe.Writer.WriteAsync("abcde"u8.ToArray());
        var read = new StringBuilder();
        while (read.Length < 5)
        {
            int count = await input.ReadAsync(buffer);
            Assert.IsLessThanOrEqualTo(buffer.Length, count);
            _ = read.Append(Encoding.UTF8.GetString(buffer, 0, count));
        }

        Assert.AreEqual("abcde", read.ToString());
        await pipe.Writer.CompleteAsync();
        Assert.AreEqual(0, await input.ReadAsync(buffer));
    }
}
