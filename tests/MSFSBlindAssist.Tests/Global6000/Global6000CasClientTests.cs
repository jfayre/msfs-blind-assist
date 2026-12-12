// The Global 6000's CAS client: which Coherent views it may use (never an EFB's, whose socket the
// EFB windows hold, DBG-9), that its agent ships with the app, and the Ctrl+M rows that mute each
// level. What it speaks is Global6000CasTrackerTests; the agent is tools/g6000-efb-test/cas.test.js.

using System.Xml.Linq;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Forms.Global6000;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.Global6000;

public class Global6000CasClientTests
{
    private const string AgentFile = "coherent-g6000-cas-agent.js";

    [Theory]
    [InlineData("VCockpit15 - INI_G6000_FUEL_PANEL", true)]
    [InlineData("VCockpit12 - INI_G6000_HUD", true)]
    [InlineData("VCockpit11 - INI_G6000_MKP_1 - INI_G6000_MKP_2 - INI_G6000_ISIS", true)]
    [InlineData("VCockpit13 - INI_G6000_EFB_1", false)]
    [InlineData("VCockpit14 - INI_G6000_EFB_2", false)]
    [InlineData("Electronic Flight Bag", false)]
    public void OnlyNonEfbGlobalViews_AreUsed(string title, bool usable)
        => Assert.Equal(usable, CoherentGlobal6000CasClient.IsUsableView(title));

    [Fact]
    public void FuelPanel_IsTriedFirst()
        => Assert.Equal("INI_G6000_FUEL_PANEL", CoherentGlobal6000CasClient.ViewNeedles[0]);

    [Fact]
    public void AgentScript_ShipsWithTheApp()
    {
        string root = ClaudeContextBudgetTests.RepoRoot();
        Assert.True(File.Exists(Path.Combine(root, "MSFSBlindAssist", "Resources", AgentFile)));

        // HS-4: the build copies Resources\ only through an explicit entry per script.
        XDocument csproj = XDocument.Load(Path.Combine(root, "MSFSBlindAssist", "MSFSBlindAssist.csproj"));
        XElement? entry = csproj.Descendants("None")
            .FirstOrDefault(e => (string?)e.Attribute("Update") == @"Resources\" + AgentFile);
        Assert.NotNull(entry);
        Assert.Equal("PreserveNewest", (string?)entry!.Element("CopyToOutputDirectory"));
    }

    [Fact]
    public void MonitorManager_HasOneRowPerLevel_Last()
    {
        var rows = Global6000MonitorManagerForm.BuildRows(new IniBuildsGlobal6000Definition().GetVariables());
        string[] keys = [Global6000Cas.MuteWarnings, Global6000Cas.MuteCautions, Global6000Cas.MuteAdvisories, Global6000Cas.MuteStatus];
        Assert.Equal(keys, rows.Skip(rows.Count - 4).Select(r => r.Key));
        Assert.Equal(["CAS warnings", "CAS cautions", "CAS advisories", "CAS status messages"], rows.Skip(rows.Count - 4).Select(r => r.Label));
        foreach (var k in keys) Assert.Single(rows, r => r.Key == k);
    }
}
