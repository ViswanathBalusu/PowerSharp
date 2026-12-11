// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-021")]
public sealed class TestClockTests
{
    private static readonly TimeSpan s_second = TimeSpan.FromSeconds(1);

    [TestMethod]
    public void Constructor_NoArguments_StartsAtTheDefaultStart()
    {
        var clock = new TestClock();

        Assert.AreEqual(TestClock.DefaultStart, clock.GetUtcNow());
        Assert.AreEqual(TimeZoneInfo.Utc, clock.LocalTimeZone);
    }

    [TestMethod]
    public void Advance_Span_MovesUtcNowAndTimestamp()
    {
        var start = new DateTimeOffset(2030, 5, 6, 7, 8, 9, TimeSpan.FromHours(2));
        var clock = new TestClock(start);
        long before = clock.GetTimestamp();

        clock.Advance(TimeSpan.FromMinutes(90));

        Assert.AreEqual(start + TimeSpan.FromMinutes(90), clock.GetUtcNow());
        Assert.AreEqual(TimeSpan.FromMinutes(90), clock.GetElapsedTime(before, clock.GetTimestamp()));
    }

    [TestMethod]
    public void SetUtcNow_LaterTime_JumpsThere()
    {
        var clock = new TestClock();
        DateTimeOffset target = TestClock.DefaultStart.AddDays(400);

        clock.SetUtcNow(target);

        Assert.AreEqual(target, clock.GetUtcNow());
    }

    [TestMethod]
    public void SetUtcNow_EarlierTime_Throws()
    {
        var clock = new TestClock();

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.SetUtcNow(TestClock.DefaultStart.AddTicks(-1)));
    }

    [TestMethod]
    public void Advance_NegativeSpan_Throws()
    {
        var clock = new TestClock();

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(-s_second));
    }

    [TestMethod]
    public void Advance_PastTheMaximumTime_Throws()
    {
        var clock = new TestClock(DateTimeOffset.MaxValue.AddDays(-1));

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(TimeSpan.FromDays(2)));
    }

    [TestMethod]
    public void CreateTimer_ThreeTimersCreatedOutOfOrder_FireInDueTimeOrder()
    {
        var clock = new TestClock();
        var fired = new List<string>();
        using ITimer third = clock.CreateTimer(_ => fired.Add("third"), null, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan);
        using ITimer first = clock.CreateTimer(_ => fired.Add("first"), null, TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan);
        using ITimer second = clock.CreateTimer(_ => fired.Add("second"), null, TimeSpan.FromSeconds(20), Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromSeconds(25));
        Assert.AreEqual("first,second", string.Join(",", fired));

        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.AreEqual("first,second,third", string.Join(",", fired));
    }

    [TestMethod]
    public void Advance_TimersWithTheSameDueTime_FireInTheOrderTheyWereArmed()
    {
        var clock = new TestClock();
        var fired = new List<int>();
        using ITimer a = clock.CreateTimer(_ => fired.Add(1), null, s_second, Timeout.InfiniteTimeSpan);
        using ITimer b = clock.CreateTimer(_ => fired.Add(2), null, s_second, Timeout.InfiniteTimeSpan);
        using ITimer c = clock.CreateTimer(_ => fired.Add(3), null, s_second, Timeout.InfiniteTimeSpan);

        clock.Advance(s_second);

        Assert.AreEqual("1,2,3", string.Join(",", fired));
    }

    [TestMethod]
    public void Advance_OneShotTimer_FiresOnceAndIsRemoved()
    {
        var clock = new TestClock();
        int count = 0;
        using ITimer timer = clock.CreateTimer(_ => count++, null, s_second, Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromSeconds(10));
        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.AreEqual(1, count);
        Assert.AreEqual(0, clock.ActiveTimerCount);
    }

    [TestMethod]
    public void Advance_TimerNotYetDue_DoesNotFire()
    {
        var clock = new TestClock();
        int count = 0;
        using ITimer timer = clock.CreateTimer(_ => count++, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromMilliseconds(4999));

        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void Callback_Runs_SeesTheDueTimeAndTheCallersState()
    {
        var clock = new TestClock();
        var seen = new List<(object? State, DateTimeOffset Now)>();
        using ITimer timer = clock.CreateTimer(s => seen.Add((s, clock.GetUtcNow())), "state", TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.HasCount(1, seen);
        Assert.AreEqual("state", seen[0].State);
        Assert.AreEqual(TestClock.DefaultStart.AddSeconds(3), seen[0].Now);
        Assert.AreEqual(TestClock.DefaultStart.AddSeconds(10), clock.GetUtcNow());
    }

    [TestMethod]
    public void Advance_PeriodicTimer_FiresOncePerPeriodAtEachDueTime()
    {
        var clock = new TestClock();
        var times = new List<TimeSpan>();
        using ITimer timer = clock.CreateTimer(
            _ => times.Add(clock.GetUtcNow() - TestClock.DefaultStart),
            null,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(3));

        clock.Advance(TimeSpan.FromSeconds(10));

        CollectionAssert.AreEqual(
            new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(8) },
            times);
        Assert.AreEqual(1, clock.ActiveTimerCount);
    }

    [TestMethod]
    public void Advance_TwoPeriodicTimers_InterleaveByDueTime()
    {
        var clock = new TestClock();
        var fired = new List<string>();
        using ITimer every3 = clock.CreateTimer(_ => fired.Add("3"), null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
        using ITimer every2 = clock.CreateTimer(_ => fired.Add("2"), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));

        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.AreEqual("2,3,2", string.Join(",", fired));
    }

    [TestMethod]
    public void Advance_CallbackCreatesTimerWithinTheSpan_FiresItInTheSameCall()
    {
        var clock = new TestClock();
        var fired = new List<string>();
        ITimer? inner = null;
        using ITimer outer = clock.CreateTimer(
            _ =>
            {
                fired.Add("outer");
                inner = clock.CreateTimer(_ => fired.Add("inner"), null, TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
            },
            null,
            TimeSpan.FromSeconds(1),
            Timeout.InfiniteTimeSpan);
        using ITimer late = clock.CreateTimer(_ => fired.Add("late"), null, TimeSpan.FromSeconds(4), Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.AreEqual("outer,inner,late", string.Join(",", fired));
        inner?.Dispose();
    }

    [TestMethod]
    public void Advance_CallbackCreatesTimerBeyondTheSpan_WaitsForALaterAdvance()
    {
        var clock = new TestClock();
        int innerCount = 0;
        ITimer? inner = null;
        using ITimer outer = clock.CreateTimer(
            _ => inner = clock.CreateTimer(_ => innerCount++, null, TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan),
            null,
            TimeSpan.FromSeconds(1),
            Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.AreEqual(0, innerCount);

        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.AreEqual(0, innerCount, "the inner timer is due 10 s after the callback ran, at second 11");

        clock.Advance(s_second);
        Assert.AreEqual(1, innerCount);
        inner?.Dispose();
    }

    [TestMethod]
    public void Advance_ZeroDueTime_FiresAtTheNextAdvanceNotAtCreation()
    {
        var clock = new TestClock();
        int count = 0;
        using ITimer timer = clock.CreateTimer(_ => count++, null, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        Assert.AreEqual(0, count);

        clock.Advance(TimeSpan.Zero);

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void Change_RearmsAndDisablesTheTimer()
    {
        var clock = new TestClock();
        int count = 0;
        using ITimer timer = clock.CreateTimer(_ => count++, null, TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan);

        Assert.IsTrue(timer.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.AreEqual(1, count);

        Assert.IsTrue(timer.Change(s_second, Timeout.InfiniteTimeSpan));
        Assert.IsTrue(timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void Change_CalledFromTheCallback_StopsThePeriodicTimer()
    {
        var clock = new TestClock();
        int count = 0;
        ITimer? timer = null;
        timer = clock.CreateTimer(
            _ =>
            {
                count++;
                if (count == 2)
                {
                    timer!.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                }
            },
            null,
            s_second,
            s_second);

        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.AreEqual(2, count);
        timer.Dispose();
    }

    [TestMethod]
    public void Dispose_Timer_StopsItAndChangeReturnsFalse()
    {
        var clock = new TestClock();
        int count = 0;
        ITimer timer = clock.CreateTimer(_ => count++, null, s_second, s_second);

        timer.Dispose();
        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.AreEqual(0, count);
        Assert.AreEqual(0, clock.ActiveTimerCount);
        Assert.IsFalse(timer.Change(s_second, s_second));
    }

    [TestMethod]
    public async Task DisposeAsync_Timer_StopsIt()
    {
        var clock = new TestClock();
        int count = 0;
        ITimer timer = clock.CreateTimer(_ => count++, null, s_second, s_second);

        await timer.DisposeAsync();
        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void Dispose_TimerFromAnEarlierCallback_DoesNotFireInTheSameAdvance()
    {
        var clock = new TestClock();
        int count = 0;
        ITimer? victim = null;
        using ITimer killer = clock.CreateTimer(_ => victim!.Dispose(), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
        victim = clock.CreateTimer(_ => count++, null, TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public async Task Delay_WithTheClock_CompletesWhenTheTimeHasBeenAdvanced()
    {
        var clock = new TestClock();

        var delay = Task.Delay(TimeSpan.FromSeconds(5), clock);
        Assert.IsFalse(delay.IsCompleted);

        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.IsFalse(delay.IsCompleted);

        clock.Advance(s_second);
        await delay.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsTrue(delay.IsCompletedSuccessfully);
    }

    [TestMethod]
    public async Task Delay_Canceled_DisposesItsTimer()
    {
        var clock = new TestClock();
        using var cts = new CancellationTokenSource();

        var delay = Task.Delay(TimeSpan.FromSeconds(5), clock, cts.Token);
        Assert.AreEqual(1, clock.ActiveTimerCount);
        cts.Cancel();

        await Assert.ThrowsAsync<TaskCanceledException>(() => delay);
        Assert.AreEqual(0, clock.ActiveTimerCount);
    }

    [TestMethod]
    public void CancellationTokenSource_WithTheClock_CancelsWhenTheTimeoutHasBeenAdvanced()
    {
        var clock = new TestClock();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30), clock);

        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.IsFalse(cts.IsCancellationRequested);

        clock.Advance(s_second);
        Assert.IsTrue(cts.IsCancellationRequested);
    }

    [TestMethod]
    public async Task PeriodicTimer_WithTheClock_TicksOncePerAdvancedPeriod()
    {
        var clock = new TestClock();
        using var periodic = new PeriodicTimer(TimeSpan.FromSeconds(10), clock);

        ValueTask<bool> first = periodic.WaitForNextTickAsync();
        Assert.IsFalse(first.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.IsTrue(await first);
    }

    [TestMethod]
    public void CreateTimer_NullCallback_Throws()
    {
        var clock = new TestClock();

        Assert.Throws<ArgumentNullException>(() => clock.CreateTimer(null!, null, s_second, s_second));
    }

    [TestMethod]
    public void CreateTimer_NegativeDueTimeOtherThanInfinite_Throws()
    {
        var clock = new TestClock();

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(-2), Timeout.InfiniteTimeSpan));
    }

    [TestMethod]
    public void Advance_CalledFromACallback_Throws()
    {
        var clock = new TestClock();
        Exception? thrown = null;
        using ITimer timer = clock.CreateTimer(
            _ =>
            {
                try
                {
                    clock.Advance(s_second);
                }
                catch (InvalidOperationException ex)
                {
                    thrown = ex;
                }
            },
            null,
            s_second,
            Timeout.InfiniteTimeSpan);

        clock.Advance(TimeSpan.FromSeconds(2));

        Assert.IsNotNull(thrown);
    }

    [TestMethod]
    public void Advance_CallbackThrows_PropagatesAndKeepsTheRestDueForTheNextCall()
    {
        var clock = new TestClock();
        int count = 0;
        using ITimer bad = clock.CreateTimer(_ => throw new InvalidOperationException("boom"), null, s_second, Timeout.InfiniteTimeSpan);
        using ITimer good = clock.CreateTimer(_ => count++, null, TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => clock.Advance(TimeSpan.FromSeconds(5)));
        Assert.Contains("boom", ex.Message);
        Assert.AreEqual(0, count);
        Assert.AreEqual(TestClock.DefaultStart.AddSeconds(1), clock.GetUtcNow());

        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void SetLocalTimeZone_Zone_IsReported()
    {
        var clock = new TestClock();
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test+5", TimeSpan.FromHours(5), "Test+5", "Test+5");

        clock.SetLocalTimeZone(zone);

        Assert.AreEqual(zone, clock.LocalTimeZone);
        Assert.AreEqual(TimeSpan.FromHours(5), clock.GetLocalNow().Offset);
    }
}
