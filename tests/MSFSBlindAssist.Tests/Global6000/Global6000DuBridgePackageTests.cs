using MSFSBlindAssist.Patching;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// BA's display reader package for the Global (the loader, package version 2): installed into the
/// simulator's Community folder on the pilot's yes, replaced whole when BA ships a newer version.
/// </summary>
public class Global6000DuBridgePackageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "g6k-du-" + Guid.NewGuid().ToString("N"));
    private string Community => Path.Combine(_root, "Community");
    private string Source => Path.Combine(_root, "source");
    private string Installed => Path.Combine(Community, Global6000DuBridgePackage.FolderName);

    public Global6000DuBridgePackageTests()
    {
        Directory.CreateDirectory(Community);
        string agentDir = Path.Combine(Source, "html_ui", "pages", "vcockpit", "instruments", "msfsba-g6000");
        Directory.CreateDirectory(agentDir);
        File.WriteAllText(Path.Combine(agentDir, "msfsba-g6000-du-agent.js"), "// loader");
        File.WriteAllText(Path.Combine(Source, "manifest.json"), "{}");
        File.WriteAllText(Path.Combine(Source, Global6000DuBridgePackage.VersionFileName), "3\n");
    }

    // Package 3 adds the EMS page: a package of version 2 (the display page only) must be refreshed.
    [Fact]
    public void Version2Package_IsOutdated()
    {
        Directory.CreateDirectory(Installed);
        File.WriteAllText(Path.Combine(Installed, Global6000DuBridgePackage.VersionFileName), "2");
        Assert.Equal(Global6000DuBridgePackage.PackageState.Outdated, Global6000DuBridgePackage.GetState(Community));
    }

    [Fact]
    public void Install_WritesBothPages()
    {
        Assert.True(Global6000DuBridgePackage.Install(Community, Source, "display page", "ems page"));
        Assert.Equal("display page", File.ReadAllText(Path.Combine(Installed, Global6000DuBridgePackage.PageRelativePath)));
        Assert.Equal("ems page", File.ReadAllText(Path.Combine(Installed, Global6000DuBridgePackage.EmsPageRelativePath)));
        Assert.Equal(Global6000DuBridgePackage.PackageState.Current,
            Global6000DuBridgePackage.GetState(Community, "display page", "ems page"));
    }

    // An aircraft update that changes only the EMS page still asks for the refresh.
    [Fact]
    public void GetState_WhenOnlyTheEmsPageChanged_IsOutdated()
    {
        Assert.True(Global6000DuBridgePackage.Install(Community, Source, "display page", "ems page of 1.0.3"));
        Assert.Equal(Global6000DuBridgePackage.PackageState.Outdated,
            Global6000DuBridgePackage.GetState(Community, "display page", "ems page of 1.0.4"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void MissingFolder_IsMissing()
        => Assert.Equal(Global6000DuBridgePackage.PackageState.Missing, Global6000DuBridgePackage.GetState(Community));

    [Fact]
    public void ThePrototype_WithNoVersionFile_IsOutdated()
    {
        Directory.CreateDirectory(Installed);
        File.WriteAllText(Path.Combine(Installed, "manifest.json"), "{}");
        Assert.Equal(Global6000DuBridgePackage.PackageState.Outdated, Global6000DuBridgePackage.GetState(Community));
    }

    [Fact]
    public void OlderVersionFile_IsOutdated()
    {
        Directory.CreateDirectory(Installed);
        File.WriteAllText(Path.Combine(Installed, Global6000DuBridgePackage.VersionFileName), "1");
        Assert.Equal(Global6000DuBridgePackage.PackageState.Outdated, Global6000DuBridgePackage.GetState(Community));
    }

    [Fact]
    public void Install_ReplacesTheWholeFolder()
    {
        Directory.CreateDirectory(Installed);
        File.WriteAllText(Path.Combine(Installed, "stray-from-the-prototype.js"), "old");

        Assert.True(Global6000DuBridgePackage.Install(Community, Source));

        Assert.False(File.Exists(Path.Combine(Installed, "stray-from-the-prototype.js")));
        Assert.True(File.Exists(Path.Combine(Installed, "html_ui", "pages", "vcockpit", "instruments", "msfsba-g6000", "msfsba-g6000-du-agent.js")));
    }

    [Fact]
    public void Install_LeavesTheCurrentVersion()
    {
        Assert.True(Global6000DuBridgePackage.Install(Community, Source));
        Assert.Equal(Global6000DuBridgePackage.PackageState.Current, Global6000DuBridgePackage.GetState(Community));
    }

    [Fact]
    public void Install_WritesALayoutListingEveryFileButItself()
    {
        Assert.True(Global6000DuBridgePackage.Install(Community, Source));
        string layout = File.ReadAllText(Path.Combine(Installed, "layout.json"));
        Assert.Contains("\"html_ui/pages/vcockpit/instruments/msfsba-g6000/msfsba-g6000-du-agent.js\"", layout);
        Assert.Contains("\"manifest.json\"", layout);
        Assert.DoesNotContain("layout.json\"", layout.Replace("\"path\"", ""));
    }

    [Fact]
    public void Install_WithNoSource_FailsAndLeavesTheOldPackage()
    {
        Directory.CreateDirectory(Installed);
        File.WriteAllText(Path.Combine(Installed, "keep.txt"), "x");
        Assert.False(Global6000DuBridgePackage.Install(Community, Path.Combine(_root, "nowhere")));
        Assert.True(File.Exists(Path.Combine(Installed, "keep.txt")));
    }

    // A file of the old package held open (the simulator running, OneDrive, a virus scanner): the install
    // fails whole and the old package stays complete, never half deleted.
    [Fact]
    public void Install_WithAFileOfTheOldPackageHeld_LeavesTheOldPackageWhole()
    {
        Directory.CreateDirectory(Path.Combine(Installed, "a"));
        File.WriteAllText(Path.Combine(Installed, "a", "first.txt"), "1");
        File.WriteAllText(Path.Combine(Installed, "z-held.txt"), "2");
        using (new FileStream(Path.Combine(Installed, "z-held.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(Global6000DuBridgePackage.Install(Community, Source));
        Assert.True(File.Exists(Path.Combine(Installed, "a", "first.txt")));
        Assert.True(File.Exists(Path.Combine(Installed, "z-held.txt")));
    }

    private string InstalledPage => Path.Combine(Installed, Global6000DuBridgePackage.PageRelativePath);

    [Fact]
    public void Install_WithAPageBuiltFromTheAircraft_WritesThatPage()
    {
        Assert.True(Global6000DuBridgePackage.Install(Community, Source, "built page"));
        Assert.Equal("built page", File.ReadAllText(InstalledPage));
        Assert.Contains("\"html_ui/pages/vcockpit/instruments/ini-g6000-du/ini-g6000-du.html\"", File.ReadAllText(Path.Combine(Installed, "layout.json")));
    }

    // An aircraft update that changed its display page: the package is rebuilt, even at BA's own version.
    [Fact]
    public void GetState_WhenTheAircraftsPageChanged_IsOutdated()
    {
        Assert.True(Global6000DuBridgePackage.Install(Community, Source, "page of 1.0.3"));
        Assert.Equal(Global6000DuBridgePackage.PackageState.Outdated, Global6000DuBridgePackage.GetState(Community, "page of 1.0.4"));
    }

    [Fact]
    public void GetState_WithTheSamePage_InOtherLineEndings_IsCurrent()
    {
        Assert.True(Global6000DuBridgePackage.Install(Community, Source, "a\r\nb"));
        Assert.Equal(Global6000DuBridgePackage.PackageState.Current, Global6000DuBridgePackage.GetState(Community, "a\nb"));
    }

    // The aircraft's files not found (streamed, moved): the version alone decides, as before.
    [Fact]
    public void GetState_WithNoPageToCompare_GoesByVersion()
    {
        Assert.True(Global6000DuBridgePackage.Install(Community, Source, "page"));
        Assert.Equal(Global6000DuBridgePackage.PackageState.Current, Global6000DuBridgePackage.GetState(Community, null));
    }

    // An earlier install whose clean-up failed (a file held open) left its old copy beside Community.
    [Fact]
    public void CleanUpLeftovers_RemovesAnOldCopyBesideCommunity()
    {
        string old = Path.Combine(_root, Global6000DuBridgePackage.FolderName + ".msfsba-old");
        Directory.CreateDirectory(Path.Combine(old, "html_ui"));
        File.WriteAllText(Path.Combine(old, "html_ui", "x.html"), "x");
        Global6000DuBridgePackage.CleanUpLeftovers(Community);
        Assert.False(Directory.Exists(old));
    }

    // Measured 2026-12-16 on the Store simulator: the old copy's folders were left read-only (and encrypted),
    // which a plain Directory.Delete refuses with "Access denied".
    [Fact]
    public void CleanUpLeftovers_RemovesReadOnlyFoldersAndFiles()
    {
        string old = Path.Combine(_root, Global6000DuBridgePackage.FolderName + ".msfsba-old");
        string inner = Path.Combine(old, "html_ui", "pages", "ini-g6000-du");
        Directory.CreateDirectory(inner);
        string file = Path.Combine(inner, "x.html");
        File.WriteAllText(file, "x");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        foreach (string d in new[] { inner, Path.GetDirectoryName(inner)!, old })
            new DirectoryInfo(d).Attributes |= FileAttributes.ReadOnly;
        Global6000DuBridgePackage.CleanUpLeftovers(Community);
        Assert.False(Directory.Exists(old));
    }

    // MSFS loads every folder in Community that holds a manifest and a layout: a staging or backup copy
    // there would be a second package. Nothing but the package itself is ever left in Community.
    [Fact]
    public void Install_LeavesNothingElseInCommunity()
    {
        Directory.CreateDirectory(Installed);
        File.WriteAllText(Path.Combine(Installed, "old.txt"), "x");
        Assert.True(Global6000DuBridgePackage.Install(Community, Source));
        Assert.Equal(new[] { Installed }, Directory.GetDirectories(Community));
        Assert.False(File.Exists(Path.Combine(Installed, "old.txt")));
    }
}
