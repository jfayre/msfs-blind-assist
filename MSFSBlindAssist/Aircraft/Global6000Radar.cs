using System.Globalization;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Global's weather radar has no sim variable: its settings live only on the aircraft's message
/// bus (wx_radar_*). BA owns ten L:vars, <c>MSFSBA_G6K_RADAR_&lt;SETTING&gt;_&lt;SIDE&gt;</c>, which the CAS
/// agent mirrors both ways on each poll (G6K-8). They are BA's own, so a write is the L:var alone:
/// there is no H: event for the aircraft to hear.
/// </summary>
internal static class Global6000Radar
{
    internal const string Prefix = "MSFSBA_G6K_RADAR_";
    internal static readonly string[] Settings = { "POWER", "MODE", "GAIN", "TILT", "AUTOTILT" };
    internal static readonly string[] Sides = { "PILOT", "COPILOT" };

    private static readonly HashSet<string> Mirrors =
        Sides.SelectMany(side => Settings.Select(s => Prefix + s + "_" + side)).ToHashSet(StringComparer.Ordinal);

    internal static string Lvar(string setting, string side) => Prefix + setting + "_" + side;

    internal static bool IsMirror(string lvar) => Mirrors.Contains(lvar);

    internal static string WriteRpn(string lvar, double value) =>
        string.Create(CultureInfo.InvariantCulture, $"{value:0.###} (>L:{lvar})");

    /// <summary>The tuning panel turns that side's auto tilt on when its radar goes on
    /// (ini-g6000-ctp.js), so BA does the same.</summary>
    internal static IEnumerable<string> AutoTiltOnPowerOn(string powerLvar, double value)
    {
        if (value != 1) yield break;
        foreach (var side in Sides)
            if (powerLvar == Lvar("POWER", side)) yield return Lvar("AUTOTILT", side);
    }
}
