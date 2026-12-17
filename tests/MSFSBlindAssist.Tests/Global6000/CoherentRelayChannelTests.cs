using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The relay channel: a second reader behind one Coherent view's socket (the Global's EMS beside its FMS,
/// DBG-9). It evaluates only its own global, and raises the same pushes the EFB client raises for the same
/// scrape, so the window code reads both the same way.
/// </summary>
public class CoherentRelayChannelTests
{
    private const string Global = "__MSFSBA_G6000_EMS";

    private const string Page = "{\"ok\":true,\"page\":\"TEST CONTROL\",\"elements\":["
        + "{\"idx\":1,\"kind\":\"heading\",\"key\":\"title\",\"text\":\"TEST CONTROL\",\"value\":\"\",\"controlType\":\"\",\"clickable\":false,\"disabled\":false,\"level\":0,\"live\":\"\",\"tag\":\"\",\"role\":\"\"},"
        + "{\"idx\":2,\"kind\":\"row\",\"key\":\"row:1\",\"text\":\"FIRE TEST\",\"value\":\"OFF\",\"controlType\":\"\",\"clickable\":true,\"disabled\":false,\"level\":0,\"live\":\"\",\"tag\":\"selected\",\"role\":\"row\"}]}";

    private sealed class Fake
    {
        public readonly List<string> Evaluated = new();
        public Queue<string> Answers = new();
        // Locked: a started channel evaluates from its loop and from a press's task.
        public Task<string> Evaluate(string expr)
        {
            lock (Evaluated)
            {
                Evaluated.Add(expr);
                return Task.FromResult(expr.Contains(".scrape()") && Answers.Count > 0 ? Answers.Dequeue() : "");
            }
        }
    }

    // The channel posts its pushes to the context it was built on; xUnit's would deliver them later, so
    // build it on none and the pushes arrive inline.
    private static CoherentRelayChannel New(Func<string, Task<string>> eval, Func<bool> open, Action? missing = null)
    {
        var saved = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try { return new CoherentRelayChannel(eval, Global, open, missing); }
        finally { SynchronizationContext.SetSynchronizationContext(saved); }
    }

    private static (CoherentRelayChannel ch, Fake fake, List<EFBStateUpdateEventArgs> pushes) Make(params string[] answers)
    {
        var fake = new Fake { Answers = new Queue<string>(answers) };
        var ch = New(fake.Evaluate, () => true);
        var pushes = new List<EFBStateUpdateEventArgs>();
        ch.StateUpdated += (_, e) => pushes.Add(e);
        ch.SetActive(true);
        return (ch, fake, pushes);
    }

    [Fact]
    public async Task PollOnce_EvaluatesOnlyItsOwnGlobal()
    {
        var (ch, fake, _) = Make(Page);
        await ch.PollOnceAsync();
        Assert.Single(fake.Evaluated);
        Assert.Contains(Global, fake.Evaluated[0]);
        Assert.DoesNotContain("__MSFSBA_G6000_FMS", fake.Evaluated[0]);
    }

    [Fact]
    public async Task PollOnce_RaisesTheSameElementsPushAsTheClient()
    {
        var (ch, _, pushes) = Make(Page);
        await ch.PollOnceAsync();
        var elements = pushes.Where(p => p.Type == "fbw_efb_elements").ToList();
        Assert.Single(elements);
        var expected = CoherentPmdgEfbClient.ElementsData(CoherentPmdgEfbClient.ParseScrape(Page)!);
        Assert.Equal(expected, elements[0].Data);
        Assert.Equal("FIRE TEST", elements[0].Data["items.1.text"]);
        Assert.Equal("selected", elements[0].Data["items.1.tag"]);
        Assert.Equal("row:1", elements[0].Data["items.1.key"]);
        Assert.Contains(pushes, p => p.Type == "fbw_efb_connected");
    }

    [Fact]
    public async Task PollOnce_Unchanged_RaisesNothing()
    {
        var (ch, _, pushes) = Make(Page, "{\"ok\":true,\"unchanged\":true}", Page);
        await ch.PollOnceAsync();
        int after = pushes.Count;
        await ch.PollOnceAsync();
        await ch.PollOnceAsync();                       // the same page in full again is no change either
        Assert.Equal(after, pushes.Count);
    }

    // The EMS marks its selected row with the tag alone: the same rows with the selection moved.
    private const string PageSelectionMoved = "{\"ok\":true,\"page\":\"TEST CONTROL\",\"elements\":["
        + "{\"idx\":1,\"kind\":\"heading\",\"key\":\"title\",\"text\":\"TEST CONTROL\",\"value\":\"\",\"controlType\":\"\",\"clickable\":false,\"disabled\":false,\"level\":0,\"live\":\"\",\"tag\":\"selected\",\"role\":\"\"},"
        + "{\"idx\":2,\"kind\":\"row\",\"key\":\"row:1\",\"text\":\"FIRE TEST\",\"value\":\"OFF\",\"controlType\":\"\",\"clickable\":true,\"disabled\":false,\"level\":0,\"live\":\"\",\"tag\":\"\",\"role\":\"row\"}]}";

    [Fact]
    public async Task PollOnce_ASelectionMovedAlone_IsAChange()
    {
        var (ch, _, pushes) = Make(Page, PageSelectionMoved);
        await ch.PollOnceAsync();
        await ch.PollOnceAsync();
        var elements = pushes.Where(p => p.Type == "fbw_efb_elements").ToList();
        Assert.Equal(2, elements.Count);
        Assert.Equal("", elements[1].Data["items.1.tag"]);
        Assert.Equal("selected", elements[1].Data["items.0.tag"]);
    }

    [Fact]
    public void NextDelay_IsShortOnlyInsideTheFastWindow()
    {
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(CoherentRelayChannel.FastPollIntervalMs, CoherentRelayChannel.NextDelayMs(now, now.AddMilliseconds(1)));
        Assert.Equal(CoherentRelayChannel.PollIntervalMs, CoherentRelayChannel.NextDelayMs(now, now));
        Assert.Equal(CoherentRelayChannel.PollIntervalMs, CoherentRelayChannel.NextDelayMs(now, DateTime.MinValue));
        Assert.True(CoherentRelayChannel.FastPollIntervalMs < CoherentRelayChannel.PollIntervalMs);
    }

    [Fact]
    public async Task APress_PollsAgainWithoutWaitingTheSlowInterval()
    {
        var fake = new Fake { Answers = new Queue<string>(Enumerable.Repeat("{\"ok\":true,\"unchanged\":true}", 100)) };
        var ch = New(fake.Evaluate, () => true);
        ch.SetActive(true);
        int Scrapes() { lock (fake.Evaluated) return fake.Evaluated.Count(e => e.Contains(".scrape()")); }
        ch.Start();
        try
        {
            for (int i = 0; i < 100 && Scrapes() == 0; i++) await Task.Delay(10);
            int before = Scrapes();
            Assert.True(before >= 1);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            ch.EnqueueCommand("press_key", new Dictionary<string, string> { ["value"] = "SYS" });
            while (Scrapes() == before && sw.ElapsedMilliseconds < 2000) await Task.Delay(5);
            Assert.True(Scrapes() > before);
            // The slow wait is 600 ms; a press ends it at once.
            Assert.True(sw.ElapsedMilliseconds < CoherentRelayChannel.PollIntervalMs - 100,
                $"the next read came {sw.ElapsedMilliseconds} ms after the press");
        }
        finally { ch.Stop(); }
    }

    [Fact]
    public async Task Reactivating_PushesTheLastPageAgain()
    {
        var (ch, _, pushes) = Make(Page, "{\"ok\":true,\"unchanged\":true}");
        await ch.PollOnceAsync();
        ch.SetActive(false);
        ch.SetActive(true);
        await ch.PollOnceAsync();
        Assert.Equal(2, pushes.Count(p => p.Type == "fbw_efb_elements"));
    }

    [Fact]
    public async Task PressKey_EvaluatesItsGlobalsPressKey()
    {
        var (ch, fake, _) = Make();
        ch.EnqueueCommand("press_key", new Dictionary<string, string> { ["value"] = "TEST" });
        for (int i = 0; i < 50 && fake.Evaluated.Count == 0; i++) await Task.Delay(10);
        Assert.Equal("window.__MSFSBA_G6000_EMS && __MSFSBA_G6000_EMS.pressKey && __MSFSBA_G6000_EMS.pressKey(\"TEST\")",
            Assert.Single(fake.Evaluated));
    }

    [Fact]
    public async Task Inactive_DoesNotPoll()
    {
        var (ch, fake, pushes) = Make(Page);
        ch.SetActive(false);
        await ch.PollOnceAsync();
        Assert.Empty(fake.Evaluated);
        Assert.Empty(pushes);
    }

    [Fact]
    public async Task IsBridgeConnected_OnlyAfterAGoodScrapeOnAnOpenSocket()
    {
        bool open = true;
        var fake = new Fake { Answers = new Queue<string>(new[] { Page }) };
        var ch = New(fake.Evaluate, () => open);
        ch.SetActive(true);
        Assert.False(ch.IsBridgeConnected);
        await ch.PollOnceAsync();
        Assert.True(ch.IsBridgeConnected);
        open = false;
        Assert.False(ch.IsBridgeConnected);
    }

    [Fact]
    public async Task AMissingRelay_AsksForAReinstall()
    {
        int missing = 0;
        var fake = new Fake();
        var ch = New(fake.Evaluate, () => true, () => missing++);
        ch.SetActive(true);
        await ch.PollOnceAsync();                       // the view reloaded: the relay's global is gone
        Assert.Equal(1, missing);
    }
}
