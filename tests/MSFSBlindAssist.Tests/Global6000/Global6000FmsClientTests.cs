using MSFSBlindAssist.Patching;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The FMS window's client: its relay runs in a Global view the CAS reader does not hold, since two
/// inspector sockets on one view orphan the first (DBG-9), never in an EFB view (G6K-7).
/// </summary>
public class Global6000FmsClientTests
{
    private static readonly (int, string)[] Views =
    {
        (1, "VCockpit01 - INI_G6000_FUEL_PANEL"),
        (2, "VCockpit02 - INI_G6000_HUD"),
        (3, "VCockpit03 - INI_G6000_CABIN_1"),
        (5, "VCockpit05 - INI_G6000_EFB_1"),
    };

    [Fact]
    public void PicksAUsableViewOtherThanTheCasView()
    {
        Assert.Equal(2, CoherentPmdgEfbClient.PickFmsView(Views, casPageId: 1));
        Assert.Equal(1, CoherentPmdgEfbClient.PickFmsView(Views, casPageId: 2));
    }

    [Fact]
    public void PrefersTheHudSoItNeverReachesForTheCasReadersFirstChoice()
        => Assert.Equal(2, CoherentPmdgEfbClient.PickFmsView(new[] { (1, "INI_G6000_FUEL_PANEL"), (2, "INI_G6000_HUD"), (7, "INI_G6000_CTP") }, casPageId: 7));

    [Fact]
    public void NeverPicksAnEfbView()
        => Assert.Null(CoherentPmdgEfbClient.PickFmsView(new[] { (5, "INI_G6000_EFB_1"), (6, "INI_G6000_EFB_2"), (1, "INI_G6000_FUEL_PANEL") }, casPageId: 1));

    [Fact]
    public void NeverPicksTheCabinView_ItHasNoBus()
        => Assert.Null(CoherentPmdgEfbClient.PickFmsView(new[] { (3, "INI_G6000_CABIN_1"), (1, "INI_G6000_FUEL_PANEL") }, casPageId: 1));

    [Fact]
    public void NoFreeView_ConnectsNowhere()
        => Assert.Null(CoherentPmdgEfbClient.PickFmsView(new[] { (1, "INI_G6000_FUEL_PANEL") }, casPageId: 1));

    [Fact]
    public void WaitsWhileTheCasReaderHoldsNoView()
        => Assert.Null(CoherentPmdgEfbClient.PickFmsView(Views, casPageId: null));

    [Fact]
    public void Prelude_CarriesTheReaderAndThePackageState()
    {
        string js = CoherentPmdgEfbClient.Global6000FmsPrelude("({version: 1, x: \"a'b\"})", "", Global6000DuBridgePackage.PackageState.Outdated);
        Assert.Contains("window.__MSFSBA_G6000_FMS_READER_SRC = \"({version: 1, x: \\u0022a\\u0027b\\u0022})\";", js);
        Assert.Contains("window.__MSFSBA_G6000_FMS_PACKAGE = \"Outdated\";", js);
    }

    // The relay script serves the EMS too: the prelude hands it the EMS reader beside the FMS one.
    [Fact]
    public void Prelude_SetsBothReaders()
    {
        string js = CoherentPmdgEfbClient.Global6000FmsPrelude("({version: 3})", "({version: 1, ems: \"x\"})", Global6000DuBridgePackage.PackageState.Current);
        Assert.Contains("window.__MSFSBA_G6000_FMS_READER_SRC = \"({version: 3})\";", js);
        Assert.Contains("window.__MSFSBA_G6000_EMS_READER_SRC = \"({version: 1, ems: \\u0022x\\u0022})\";", js);
    }

    [Fact]
    public void Factory_UsesTheRelayScriptAndTheFmsGlobal()
    {
        var c = CoherentPmdgEfbClient.ForGlobal6000Fms(() => 1, () => "", () => "", () => Global6000DuBridgePackage.PackageState.Current);
        Assert.Equal("coherent-g6000-fms-agent.js", c.AgentFile);
        c.Dispose();
    }

    [Fact]
    public void CasClient_HasNoPageBeforeItConnects()
    {
        using var cas = new CoherentGlobal6000CasClient();
        Assert.Null(cas.CurrentPageId);
    }
}
