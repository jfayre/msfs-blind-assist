namespace MSFSBlindAssist.Forms.Global6000;

/// <summary>A row of the Global windows list: its name, a short description, and what opens it.</summary>
public sealed record Global6000WindowEntry(string Name, string Description, Action Open);

/// <summary>
/// The Global windows list's rows (Ctrl+Shift+F in input mode), as the Fenix windows list
/// (docs/global-6000.md, "The EMS window"). Shift+M still opens the FMS window directly.
/// </summary>
public static class Global6000Windows
{
    public static IReadOnlyList<Global6000WindowEntry> Build(Action openFms, Action openEms) => new[]
    {
        new Global6000WindowEntry("FMS", "Flight management, the pedestal display", openFms),
        new Global6000WindowEntry("EMS", "Electrical management: circuit breakers, system tests", openEms),
    };
}
