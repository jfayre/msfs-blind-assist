using System.Text;
using System.Text.Json;
using MSFSBlindAssist.Patching;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// BA's display page for the Global is built from the installed aircraft's own ini-g6000-du.html plus
/// BA's loader line, so an iniBuilds update never leaves the displays on a stale copy. Measured on
/// aircraft 1.0.3 (2026-12-16): the page is stored uncompressed in html_ui\html_ui.fsarchive, a "RASA"
/// archive whose JSON index starts at byte 32 and whose length is the uint32 at byte 12.
/// </summary>
public class Global6000DuTemplateTests : IDisposable
{
    // The aircraft's page as 1.0.3 ships it, read from the archive.
    private const string AircraftPage =
        "<script type=\"text/html\" id=\"INI_G6000_DU\">\n"
        + "    <div id=\"Mainframe\">\n"
        + "        <div id=\"Electricity\" state=\"off\"></div>\n"
        + "    </div>\n"
        + "</script>\n"
        + "<link rel=\"stylesheet\" href=\"ini-g6000-du.css\" />\n"
        + "<script type=\"text/html\" import-script=\"/JS/SimPlane.js\"></script>\n"
        + "<script type=\"text/html\" import-script=\"/JS/NetBingMap.js\"></script>\n"
        + "<script type=\"text/html\" import-script=\"/JS/dataStorage.js\"></script>\n"
        + "<script type=\"text/html\" import-script=\"/Pages/VCockpit/Instruments/ini-g6000-du/ini-g6000-du.js\"></script>";

    private const string PagePath = @"pages\vcockpit\instruments\ini-g6000-du\ini-g6000-du.html";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "g6k-tpl-" + Guid.NewGuid().ToString("N"));
    private string Community => Path.Combine(_root, "Community");

    public Global6000DuTemplateTests() => Directory.CreateDirectory(Community);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // Writes a RASA archive laid out as the aircraft's: header, JSON index, then the files back to back.
    private static void WriteArchive(string path, params (string Name, string Text, bool Compressed)[] files)
    {
        var data = new MemoryStream();
        var index = new List<object>();
        foreach (var (name, text, compressed) in files)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            index.Add(new
            {
                path = name,
                byteOffset = data.Length,
                byteSize = bytes.Length,
                uncompressed_size = compressed ? bytes.Length * 3 : bytes.Length,
                hash = 1
            });
            data.Write(bytes);
        }
        byte[] json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            encryptionSetup = new { scheme = "notEncrypted", version = 0 },
            fileInfoList = index
        }));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var f = File.Create(path);
        f.Write("RASA"u8);
        f.Write(BitConverter.GetBytes(2));
        f.Write(BitConverter.GetBytes(1));
        f.Write(BitConverter.GetBytes(json.Length));
        f.Write(new byte[16]);
        f.Write(json);
        data.Position = 0;
        data.CopyTo(f);
    }

    private string OneStoreArchive => Path.Combine(_root, "Official2024", "OneStore", "inibuilds-aircraft-glex", "html_ui", "html_ui.fsarchive");

    [Fact]
    public void ReadArchiveEntry_ReturnsTheNamedFile()
    {
        string a = Path.Combine(_root, "a.fsarchive");
        WriteArchive(a, (@"assets\data\x.json", "{}", false), (PagePath, AircraftPage, false), (@"other\y.js", "y", false));
        Assert.Equal(AircraftPage, Global6000DuTemplate.ReadArchiveEntry(a, "pages/VCockpit/Instruments/ini-g6000-du/ini-g6000-du.html"));
    }

    [Fact]
    public void ReadArchiveEntry_WithNoSuchFile_IsNull()
    {
        string a = Path.Combine(_root, "a.fsarchive");
        WriteArchive(a, (@"other\y.js", "y", false));
        Assert.Null(Global6000DuTemplate.ReadArchiveEntry(a, PagePath));
    }

    // A compressed entry cannot be read as text: fall back rather than write garbage over the display.
    [Fact]
    public void ReadArchiveEntry_Compressed_IsNull()
    {
        string a = Path.Combine(_root, "a.fsarchive");
        WriteArchive(a, (PagePath, AircraftPage, true));
        Assert.Null(Global6000DuTemplate.ReadArchiveEntry(a, PagePath));
    }

    [Fact]
    public void ReadArchiveEntry_NotAnArchive_IsNull()
    {
        string a = Path.Combine(_root, "a.fsarchive");
        File.WriteAllText(a, "not an archive at all, but long enough to have a header of thirty-two bytes");
        Assert.Null(Global6000DuTemplate.ReadArchiveEntry(a, PagePath));
    }

    // The 1.0.3 page plus the loader is exactly the copy BA used to ship.
    [Fact]
    public void AddLoader_PutsTheLoaderRightAfterTheDisplayScript()
        => Assert.Equal(AircraftPage + "\n" + Global6000DuTemplate.LoaderTag, Global6000DuTemplate.AddLoader(AircraftPage));

    [Fact]
    public void AddLoader_KeepsThePagesOwnLineEndings_AndWhatFollows()
    {
        string page = AircraftPage.Replace("\n", "\r\n") + "\r\n<script type=\"text/html\" import-script=\"/JS/new.js\"></script>\r\n";
        string built = Global6000DuTemplate.AddLoader(page)!;
        Assert.Contains("ini-g6000-du.js\"></script>\r\n" + Global6000DuTemplate.LoaderTag + "\r\n<script type=\"text/html\" import-script=\"/JS/new.js\"></script>\r\n", built);
    }

    [Fact]
    public void AddLoader_WhenTheLoaderIsAlreadyThere_LeavesThePage()
    {
        string withLoader = AircraftPage + "\n" + Global6000DuTemplate.LoaderTag;
        Assert.Equal(withLoader, Global6000DuTemplate.AddLoader(withLoader));
    }

    // A page that no longer starts the display script is not one BA knows how to extend.
    [Fact]
    public void AddLoader_WithoutTheDisplayScript_IsNull()
        => Assert.Null(Global6000DuTemplate.AddLoader("<script type=\"text/html\" import-script=\"/JS/SimPlane.js\"></script>"));

    [Fact]
    public void BuildPage_ReadsTheStoreAircraftsArchive()
    {
        WriteArchive(OneStoreArchive, (PagePath, AircraftPage, false));
        Assert.Equal(AircraftPage + "\n" + Global6000DuTemplate.LoaderTag, Global6000DuTemplate.BuildPage(Community));
    }

    [Fact]
    public void BuildPage_ReadsALooseCopyInCommunity()
    {
        string loose = Path.Combine(Community, "inibuilds-aircraft-glex", "html_ui", "pages", "vcockpit", "instruments", "ini-g6000-du", "ini-g6000-du.html");
        Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
        File.WriteAllText(loose, AircraftPage);
        Assert.Equal(AircraftPage + "\n" + Global6000DuTemplate.LoaderTag, Global6000DuTemplate.BuildPage(Community));
    }

    [Fact]
    public void BuildPage_WithNoAircraftFound_IsNull()
        => Assert.Null(Global6000DuTemplate.BuildPage(Community));

    // The EMS's page as 1.0.3 ships it (507 bytes, uncompressed, measured 2026-12-16): the same shape as the
    // display's, the loader goes after ini-g6000-ems.js.
    private const string EmsPage =
        "<script type=\"text/html\" id=\"INI_G6000_EMS\">\n"
        + "    <div id=\"Mainframe\">\n"
        + "        <div id=\"Electricity\" state=\"off\"></div>\n"
        + "    </div>\n"
        + "</script>\n"
        + "<link rel=\"stylesheet\" href=\"ini-g6000-ems.css\" />\n"
        + "<script type=\"text/html\" import-script=\"/JS/SimPlane.js\"></script>\n"
        + "<script type=\"text/html\" import-script=\"/JS/NetBingMap.js\"></script>\n"
        + "<script type=\"text/html\" import-script=\"/JS/dataStorage.js\"></script>\n"
        + "<script type=\"text/html\" import-script=\"/Pages/VCockpit/Instruments/ini-g6000-ems/ini-g6000-ems.js\"></script>";

    private const string EmsPagePath = @"pages\vcockpit\instruments\ini-g6000-ems\ini-g6000-ems.html";

    [Fact]
    public void AddEmsLoader_PutsTheLoaderRightAfterTheEmsScript()
        => Assert.Equal(EmsPage + "\n" + Global6000DuTemplate.LoaderTag, Global6000DuTemplate.AddEmsLoader(EmsPage));

    [Fact]
    public void AddEmsLoader_KeepsThePagesOwnLineEndings()
    {
        string built = Global6000DuTemplate.AddEmsLoader(EmsPage.Replace("\n", "\r\n") + "\r\n")!;
        Assert.EndsWith("ini-g6000-ems.js\"></script>\r\n" + Global6000DuTemplate.LoaderTag + "\r\n", built);
    }

    // The display's page does not import the EMS script: not one AddEmsLoader extends, and the other way round.
    [Fact]
    public void AddEmsLoader_WithoutTheEmsScript_IsNull()
    {
        Assert.Null(Global6000DuTemplate.AddEmsLoader(AircraftPage));
        Assert.Null(Global6000DuTemplate.AddLoader(EmsPage));
    }

    [Fact]
    public void BuildEmsPage_ReadsTheStoreAircraftsArchive()
    {
        WriteArchive(OneStoreArchive, (PagePath, AircraftPage, false), (EmsPagePath, EmsPage, false));
        Assert.Equal(EmsPage + "\n" + Global6000DuTemplate.LoaderTag, Global6000DuTemplate.BuildEmsPage(Community));
        Assert.Equal(AircraftPage + "\n" + Global6000DuTemplate.LoaderTag, Global6000DuTemplate.BuildPage(Community));
    }

    [Fact]
    public void BuildEmsPage_ReadsALooseCopyInCommunity()
    {
        string loose = Path.Combine(Community, "inibuilds-aircraft-glex", "html_ui", "pages", "vcockpit", "instruments", "ini-g6000-ems", "ini-g6000-ems.html");
        Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
        File.WriteAllText(loose, EmsPage);
        Assert.Equal(EmsPage + "\n" + Global6000DuTemplate.LoaderTag, Global6000DuTemplate.BuildEmsPage(Community));
    }

    [Fact]
    public void BuildEmsPage_WithNoAircraftFound_IsNull()
        => Assert.Null(Global6000DuTemplate.BuildEmsPage(Community));
}
