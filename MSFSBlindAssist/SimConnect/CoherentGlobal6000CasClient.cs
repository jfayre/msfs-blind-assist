using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect
{
    /// <summary>
    /// CAS message reader for the iniBuilds Global 6000 (G6K-7). Installs
    /// <c>coherent-g6000-cas-agent.js</c> into a non-EFB Global view over the Coherent debugger; the
    /// aircraft's EventBus is synced across its views, so that view hears the displayed CAS list
    /// (<c>proline_cas_active_set</c>). Polls every 500 ms and raises <see cref="ListReceived"/> each
    /// time the aircraft publishes; <see cref="Aircraft.Global6000CasTracker"/> decides what is spoken.
    ///
    /// Never connects to an EFB view: the Global's EFB windows hold those sockets, and Coherent allows
    /// one inspector socket per view (DBG-9). Views are tried in <see cref="ViewNeedles"/> order, and
    /// one whose agent finds no bus is passed over. Connection plumbing mirrors
    /// <see cref="CoherentHS787CasClient"/> (A380C-2: reinstall on a still-open socket first).
    /// </summary>
    public sealed class CoherentGlobal6000CasClient : IDisposable
    {
        private const string DebuggerBase = "http://127.0.0.1:19999";
        private const int PollIntervalMs = 500;
        private const int ReconnectDelayMs = 3000;
        private const int EvalTimeoutMs = 5000;
        private const int ConnectTimeoutMs = 4000;
        private const string InstallMarker = "MSFSBA_G6000_CAS_INSTALLED";
        private const string AgentFile = "coherent-g6000-cas-agent.js";

        /// <summary>The views tried, in order. None draws the CAS; each hears the synced bus.</summary>
        internal static readonly string[] ViewNeedles =
        {
            "INI_G6000_FUEL_PANEL", "INI_G6000_HUD", "INI_G6000_CABIN", "INI_G6000_CTP", "INI_G6000_EMS", "INI_G6000_MKP",
        };

        /// <summary>True for a Global view this client may use: one of <see cref="ViewNeedles"/>, never an EFB.</summary>
        internal static bool IsUsableView(string title) =>
            title.IndexOf("INI_G6000_EFB", StringComparison.OrdinalIgnoreCase) < 0
            && ViewNeedles.Any(n => title.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Each list the aircraft publishes, raised on a background thread.</summary>
        public event Action<IReadOnlyList<(string Uuid, int Priority)>>? ListReceived;

        /// <summary>Raised when the agent's subscription is new (its instance id changed: a new view, a
        /// reloaded view or flight), before that subscription's first list: the next list is a baseline.</summary>
        public event Action? Reconnected;

        /// <summary>The FMS's events on each good poll (EXEC pending, messages, the scratchpad's reply),
        /// raised on a background thread; <see cref="Aircraft.Global6000FmsEvents"/> diffs them.</summary>
        public event Action<Aircraft.Global6000FmsEvents.FmsState>? FmsStateReceived;

        /// <summary>Raised on a background thread just before the agent script is sent to a view. A fresh
        /// install seeds the radar and transponder mirror L:vars (G6K-8), which BA takes silently.</summary>
        public event Action? Installing;

        /// <summary>How long after the last good poll the agent counts as answering.</summary>
        internal const int AliveMs = 3000;

        /// <summary>The clock <see cref="IsAlive"/> reads (tests set it).</summary>
        internal Func<long> Ticks { get; set; } = () => Environment.TickCount64;

        private long _lastGoodPoll = long.MinValue;

        // The view the open socket is on, -1 for none. The FMS window's relay keeps off it (DBG-9).
        private int _pageId = -1;

        /// <summary>The page id of the view this client's socket is open on, or null. Safe from any thread.</summary>
        public int? CurrentPageId { get { int id = Volatile.Read(ref _pageId); return id < 0 ? null : id; } }

        /// <summary>True while the agent answered within <see cref="AliveMs"/>: the radar and transponder
        /// mirrors reach the aircraft only then (G6K-8). Safe from any thread.</summary>
        public bool IsAlive
        {
            get
            {
                long last = Interlocked.Read(ref _lastGoodPoll);
                return last != long.MinValue && Ticks() - last < AliveMs;
            }
        }

        private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(4) };
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();

        private CancellationTokenSource? _cts;
        private ClientWebSocket? _ws;
        private string _agentJs = "";
        private int _msgId;
        private long _lastSeq = -1;
        private string? _instanceId;
        private volatile bool _agentInstalled;
        private bool _disposed;

        public void Start()
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            try { _agentJs = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", AgentFile)); }
            catch (Exception ex) { Log.Warn("SimConnect", $"Could not load the Global 6000 CAS agent: {ex.Message}"); }
            _ = Task.Run(() => RunLoop(_cts.Token));
        }

        public void Stop()
        {
            _cts?.Cancel();
            try { _ws?.Abort(); } catch { }
            _ws = null; _agentInstalled = false;
            Volatile.Write(ref _pageId, -1);
        }

        private async Task RunLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (!await EnsureConnected(ct)) { await Task.Delay(ReconnectDelayMs, ct); continue; }
                    string raw = await EvalAsync("window.__MSFSBA_G6000_CAS ? JSON.stringify(__MSFSBA_G6000_CAS.poll()) : ''", ct);
                    if (string.IsNullOrEmpty(raw)) _agentInstalled = false;
                    else ProcessPoll(raw);
                    await Task.Delay(PollIntervalMs, ct);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    Log.Debug("SimConnect", $"CoherentGlobal6000CasClient loop: {ex.Message}");
                    DropSocket();
                    try { await Task.Delay(ReconnectDelayMs, ct); } catch { break; }
                }
            }
        }

        internal void ProcessPoll(string raw)
        {
            CasPoll? p;
            try { p = JsonSerializer.Deserialize<CasPoll>(raw); } catch { return; }
            if (p == null || !p.ok) { _agentInstalled = false; return; }
            Interlocked.Exchange(ref _lastGoodPoll, Ticks());

            // G6K-7: start over only for a new subscription (a new view, a reloaded view or flight).
            // A reinstall that found the agent's state in place is BA's connection blinking: the list
            // did not restart, so diffing on from the last list speaks what posted in the gap.
            if (!string.Equals(p.inst, _instanceId, StringComparison.Ordinal))
            {
                _instanceId = p.inst;
                _lastSeq = -1;
                try { Reconnected?.Invoke(); } catch { }
            }
            if (p.fms != null)
            {
                var fms = new Aircraft.Global6000FmsEvents.FmsState(p.fms.execPending, p.fms.scratchpad?.pilot,
                    p.fms.scratchpad?.copilot, p.fms.messages ?? new List<string>());
                try { FmsStateReceived?.Invoke(fms); }
                catch (Exception ex) { Log.Debug("SimConnect", $"Global 6000 FmsStateReceived: {ex.Message}"); }
            }
            if (p.active == null || p.seq == _lastSeq) return;
            _lastSeq = p.seq;
            var list = p.active.Where(a => !string.IsNullOrEmpty(a.uuid)).Select(a => (a.uuid!, a.priority)).ToList();
            try { ListReceived?.Invoke(list); }
            catch (Exception ex) { Log.Debug("SimConnect", $"Global 6000 CAS ListReceived: {ex.Message}"); }
        }

        internal void SocketReinstalled() => Installed();

        private void RaiseInstalling()
        {
            try { Installing?.Invoke(); }
            catch (Exception ex) { Log.Debug("SimConnect", $"Global 6000 CAS Installing: {ex.Message}"); }
        }

        // A (re)install alone decides nothing: whether the subscription is new is read from the
        // agent's instance id on the next poll (ProcessPoll).
        private void Installed() => Log.Debug("SimConnect", "Global 6000 CAS agent installed");

        private void DropSocket()
        {
            _agentInstalled = false;
            Volatile.Write(ref _pageId, -1);
            try { _ws?.Abort(); } catch { }
            try { _ws?.Dispose(); } catch { }
            _ws = null;
            foreach (var kv in _pending) kv.Value.TrySetCanceled();
            _pending.Clear();
        }

        private async Task<bool> EnsureConnected(CancellationToken ct)
        {
            if (_disposed) return false;
            if (_ws != null && _ws.State == WebSocketState.Open && _agentInstalled) return true;

            // A380C-2: a still-open socket whose agent went missing (the view reloaded) is reinstalled, not reconnected.
            if (_ws != null && _ws.State == WebSocketState.Open)
            {
                RaiseInstalling();
                string reinstall = await EvalAsync(_agentJs, ct);
                _agentInstalled = reinstall.IndexOf(InstallMarker, StringComparison.Ordinal) >= 0;
                if (_agentInstalled) { Installed(); return true; }
            }
            DropSocket();

            foreach (int pageId in await CandidatePageIds(ct))
            {
                var ws = new ClientWebSocket();
                try
                {
                    using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    connectCts.CancelAfter(ConnectTimeoutMs);
                    await ws.ConnectAsync(new Uri($"ws://127.0.0.1:19999/devtools/inspector/{pageId}"), connectCts.Token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    try { ws.Dispose(); } catch { }
                    continue;
                }
                _ws = ws;
                // Held from the connect, before the install: the FMS relay must not reach for this view meanwhile.
                Volatile.Write(ref _pageId, pageId);
                _ = Task.Run(() => ReceiveLoop(ws, ct));
                RaiseInstalling();
                string install = await EvalAsync(_agentJs, ct);
                _agentInstalled = install.IndexOf(InstallMarker, StringComparison.Ordinal) >= 0;
                if (_agentInstalled) { Installed(); return true; }
                Log.Debug("SimConnect", $"Global 6000 CAS: view {pageId} has no bus, trying the next");
                DropSocket();
            }
            return false;
        }

        /// <summary>The usable views' page ids, in <see cref="ViewNeedles"/> order.</summary>
        private async Task<List<int>> CandidatePageIds(CancellationToken ct)
        {
            var found = new List<(int Rank, int Id)>();
            try
            {
                string json = await _http.GetStringAsync($"{DebuggerBase}/pagelist.json", ct);
                using var doc = JsonDocument.Parse(json);
                foreach (var view in doc.RootElement.EnumerateArray())
                {
                    string title = view.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                    if (!IsUsableView(title) || !view.TryGetProperty("id", out var idEl)) continue;
                    int? id = idEl.ValueKind == JsonValueKind.Number ? idEl.GetInt32()
                        : int.TryParse(idEl.GetString(), out var n) ? n : null;
                    if (id == null) continue;
                    int rank = Array.FindIndex(ViewNeedles, x => title.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0);
                    found.Add((rank, id.Value));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Debug("SimConnect", $"Global 6000 CAS page list: {ex.Message}"); }
            return found.OrderBy(f => f.Rank).Select(f => f.Id).ToList();
        }

        private async Task<string> EvalAsync(string expression, CancellationToken ct)
        {
            var ws = _ws;
            if (ws == null || ws.State != WebSocketState.Open) return "";

            int id = Interlocked.Increment(ref _msgId);
            var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = tcs;

            var msg = JsonSerializer.Serialize(new { id, method = "Runtime.evaluate", @params = new { expression, returnByValue = true } });
            byte[] bytes = Encoding.UTF8.GetBytes(msg);
            await _sendLock.WaitAsync(ct);
            try { await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct); }
            finally { _sendLock.Release(); }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(EvalTimeoutMs);
            using (timeout.Token.Register(() => tcs.TrySetCanceled()))
            {
                try { return ExtractValue(await tcs.Task); }
                catch (OperationCanceledException) { return ""; }
                finally { _pending.TryRemove(id, out _); }
            }
        }

        private static string ExtractValue(JsonElement root)
        {
            if (root.TryGetProperty("result", out var outer)
                && outer.TryGetProperty("result", out var inner)
                && inner.TryGetProperty("value", out var val))
                return val.ValueKind == JsonValueKind.String ? (val.GetString() ?? "") : val.ToString();
            return "";
        }

        private async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
        {
            var buf = new byte[65536];
            var ms = new System.IO.MemoryStream();
            try
            {
                while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    ms.SetLength(0);
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                        if (res.MessageType == WebSocketMessageType.Close) { _agentInstalled = false; return; }
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);
                    DispatchMessage(Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Debug("SimConnect", $"CoherentGlobal6000CasClient receive: {ex.Message}"); }
            finally { if (ReferenceEquals(_ws, ws)) _agentInstalled = false; }
        }

        private void DispatchMessage(string text)
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (root.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out int id)
                    && _pending.TryGetValue(id, out var tcs))
                    tcs.TrySetResult(root.Clone());
            }
            catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            try { _cts?.Dispose(); } catch { }
            try { _http.Dispose(); } catch { }
            foreach (var kv in _pending) kv.Value.TrySetCanceled();
            _pending.Clear();
        }

        private sealed class CasPoll
        {
            public bool ok { get; set; }
            public string? inst { get; set; }
            public long seq { get; set; }
            public List<CasEntry>? active { get; set; }
            public FmsPoll? fms { get; set; }
        }

        private sealed class FmsPoll
        {
            public bool execPending { get; set; }
            public ScratchpadPoll? scratchpad { get; set; }
            public List<string>? messages { get; set; }
        }

        private sealed class ScratchpadPoll
        {
            public string? pilot { get; set; }
            public string? copilot { get; set; }
        }

        private sealed class CasEntry
        {
            public string? uuid { get; set; }
            public int priority { get; set; }
        }
    }
}
