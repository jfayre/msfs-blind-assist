// The Global 6000's EFB client: which Coherent view each side resolves, and that its reader script
// ships with the app. How the reader reads and presses the EFB is tested offline in
// tools/g6000-efb-test (jsdom over live captures).

using System.Xml.Linq;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.Global6000;

public class Global6000EfbClientTests
{
    private const string AgentFile = "coherent-g6000-efb-agent.js";

    [Fact]
    public void ForGlobal6000_PicksTheSideView()
    {
        using var captain = CoherentPmdgEfbClient.ForGlobal6000(firstOfficer: false);
        using var firstOfficer = CoherentPmdgEfbClient.ForGlobal6000(firstOfficer: true);

        Assert.Equal("INI_G6000_EFB_1", captain.TitleNeedle);
        Assert.Equal("INI_G6000_EFB_2", firstOfficer.TitleNeedle);
        Assert.Equal(AgentFile, captain.AgentFile);
        Assert.Equal(AgentFile, firstOfficer.AgentFile);
    }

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
}
