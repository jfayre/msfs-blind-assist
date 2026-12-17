using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect
{
    /// <summary>
    /// A second reader behind one Coherent view's socket: the Global 6000's EMS relay
    /// (<c>__MSFSBA_G6000_EMS</c>), which BA's FMS relay script builds in the same view (DBG-9 allows one socket
    /// per view). It owns no socket: <see cref="CoherentPmdgEfbClient.CreateChannel"/> hands it the client's
    /// evaluate, and it polls its own global and raises the client's pushes ("fbw_efb_connected",
    /// "fbw_efb_elements") in the client's shape, so a window reads it as it reads the client.
    /// Docs: docs/global-6000.md, "The EMS window".
    /// </summary>
    internal sealed class CoherentRelayChannel : IMcduBridge, IDisposable
    {
        private const int PollIntervalMs = 600;

        private readonly Func<string, Task<string>> _evaluate;
        private readonly string _agentGlobal;
        private readonly Func<bool> _socketOpen;
        private readonly Action? _agentMissing;
        private readonly SynchronizationContext? _syncContext;

        private volatile bool _active;
        private DateTime _lastGoodScrapeUtc = DateTime.MinValue;
        private bool _connectedPushSent;
        private string _lastElementsHash = "";
        private bool _forceNextPush = true;
        private Dictionary<string, string>? _lastElementsData;
        private readonly SemaphoreSlim _pollLock = new(1, 1);
        private CancellationTokenSource? _cts;

        public event EventHandler<EFBStateUpdateEventArgs>? StateUpdated;

        /// <param name="evaluate">Runs an expression on the shared socket; "" when it cannot.</param>
        /// <param name="agentGlobal">The reader global this channel reads and presses.</param>
        /// <param name="socketOpen">Whether the shared socket is up with its script installed.</param>
        /// <param name="agentMissing">Called when the global is gone (the view reloaded): the owner reinstalls.</param>
        public CoherentRelayChannel(Func<string, Task<string>> evaluate, string agentGlobal, Func<bool> socketOpen,
                                    Action? agentMissing = null)
        {
            _evaluate = evaluate;
            _agentGlobal = agentGlobal;
            _socketOpen = socketOpen;
            _agentMissing = agentMissing;
            _syncContext = SynchronizationContext.Current;
        }

        public bool IsBridgeConnected => _socketOpen() && (DateTime.UtcNow - _lastGoodScrapeUtc).TotalSeconds < 5;

        /// <summary>Polls only while active; reactivation re-pushes the last page so the window fills at once.</summary>
        public void SetActive(bool active)
        {
            _active = active;
            if (active) { _lastElementsHash = ""; _forceNextPush = true; }
        }

        public void Start()
        {
            if (_cts != null) return;
            var cts = new CancellationTokenSource();
            _cts = cts;
            _ = Task.Run(() => RunLoop(cts.Token));
        }

        public void Stop()
        {
            var cts = _cts;
            _cts = null;
            if (cts == null) return;
            try { cts.Cancel(); } catch { }
            cts.Dispose();
        }

        public void Dispose() => Stop();

        private async Task RunLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await PollOnceAsync();
                    await Task.Delay(PollIntervalMs, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    Log.Debug("SimConnect", $"CoherentRelayChannel {_agentGlobal}: {ex.Message}");
                    try { await Task.Delay(PollIntervalMs, ct); } catch { break; }
                }
            }
        }

        /// <summary>One read of the reader's global: a changed page raises "fbw_efb_elements".</summary>
        public async Task PollOnceAsync()
        {
            if (!_active) return;
            if (!await _pollLock.WaitAsync(0)) return;
            try
            {
                string raw = await _evaluate($"window.{_agentGlobal} ? {_agentGlobal}.scrape() : ''");
                if (string.IsNullOrEmpty(raw))
                {
                    // The socket is up but the global is gone: the view reloaded, so the script needs installing again.
                    if (_socketOpen()) _agentMissing?.Invoke();
                    return;
                }
                var result = CoherentPmdgEfbClient.ParseScrape(raw);
                if (result == null || !result.ok) return;

                _lastGoodScrapeUtc = DateTime.UtcNow;
                if (!_connectedPushSent)
                {
                    _connectedPushSent = true;
                    Raise("fbw_efb_connected", new Dictionary<string, string>());
                }
                if (result.unchanged)
                {
                    if (_forceNextPush && _lastElementsData != null)
                    {
                        Raise("fbw_efb_elements", _lastElementsData);
                        _forceNextPush = false;
                    }
                    return;
                }
                string hash = CoherentPmdgEfbClient.ElementsSignature(result.page,
                    result.elements ?? new List<CoherentPmdgEfbClient.ScrapeElement>());
                if (hash == _lastElementsHash) return;
                _lastElementsHash = hash;
                var data = CoherentPmdgEfbClient.ElementsData(result);
                _lastElementsData = data;
                _forceNextPush = false;
                Raise("fbw_efb_elements", data);
            }
            finally { _pollLock.Release(); }
        }

        public void EnqueueCommand(string command, Dictionary<string, string>? payload = null)
        {
            if (command == "get_display_elements") { _lastElementsHash = ""; _forceNextPush = true; return; }
            string? expr = CoherentPmdgEfbClient.CommandExpression(_agentGlobal, command, payload);
            if (expr == null) return;
            _ = Task.Run(async () =>
            {
                try { await _evaluate(expr); }
                catch { /* a dropped press self-heals: the pilot hears no change and presses again */ }
            });
        }

        private void Raise(string type, Dictionary<string, string> data)
        {
            var args = new EFBStateUpdateEventArgs { Type = type, Data = data };
            if (_syncContext != null) _syncContext.Post(_ => StateUpdated?.Invoke(this, args), null);
            else StateUpdated?.Invoke(this, args);
        }
    }
}
