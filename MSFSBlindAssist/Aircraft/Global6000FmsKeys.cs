using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Global FMS window's keypad keys (docs/global-6000.md, "The FMS window"). Each names the FMS key
/// the reader on the pedestal display presses (coherent-g6000-fms-reader.js, pressKey): the page key
/// shown at the foot of the page, else the keypad of the seat the display follows, which only the
/// display knows.
/// </summary>
public static class Global6000FmsKeys
{
    private static readonly Dictionary<Keys, string> Map = new()
    {
        [Keys.Alt | Keys.E] = "EXEC",
        [Keys.Alt | Keys.C] = "CNCL",
        [Keys.Alt | Keys.D] = "DIR",
        [Keys.Alt | Keys.A] = "DEP_ARR",
        [Keys.Alt | Keys.R] = "ROUTE",
        [Keys.Alt | Keys.F] = "FMS",
        [Keys.Alt | Keys.M] = "MSG",
        [Keys.Alt | Keys.I] = "IDX",
        [Keys.PageUp] = "PREV",
        [Keys.PageDown] = "NEXT",
    };

    /// <summary>The window's keypad buttons: the FMS key, and the label whose "&amp;" letter is its Alt shortcut.</summary>
    public static IReadOnlyList<(string Key, string Label)> Buttons { get; } = new[]
    {
        ("EXEC", "&EXEC"), ("CNCL", "&CNCL"), ("DIR", "&DIR"), ("DEP_ARR", "DEP/&ARR"),
        ("ROUTE", "&ROUTE"), ("FMS", "&FMS"), ("MSG", "&MSG"), ("IDX", "&IDX"),
    };

    /// <summary>Every key the window maps.</summary>
    public static IReadOnlyCollection<Keys> Mapped => Map.Keys;

    /// <summary>The FMS key a window key presses, or null for any other key.</summary>
    public static string? KeyFor(Keys key) => Map.TryGetValue(key, out var name) ? name : null;
}
