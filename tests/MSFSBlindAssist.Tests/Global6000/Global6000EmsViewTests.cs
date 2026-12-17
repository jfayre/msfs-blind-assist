using System.Globalization;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The Global EMS window's lines and keys (docs/global-6000.md, "The EMS window"), from the EMS reader's
/// elements (coherent-g6000-ems-reader.js; shapes as captured from EMS 1 on aircraft 1.0.3).
/// </summary>
public class Global6000EmsViewTests
{
    private static Global6000FmsItem El(string key, string text, string value = "", string kind = "static", string tag = "", int idx = 1)
        => new(idx, key, text, value, "", kind, false, Array.Empty<string>(), "") { Tag = tag };

    private static readonly Global6000FmsItem[] TestPage =
    {
        El("title", "TEST CONTROL", kind: "heading"),
        El("row:1", "FIRE TEST", "OFF", "row", "selected"),
        El("row:2", "STALL TEST", "OFF", "row"),
        El("row:3", "AURAL WARNING TEST 1", "OFF", "row"),
        El("pages", "Page 1 of 2"),
    };

    private static IReadOnlyList<string> Texts(IEnumerable<Global6000FmsItem> items)
        => Global6000EmsView.Lines(items.ToList()).Select(l => l.Text).ToList();

    [Fact]
    public void Lines_ReadTitleRowsAndPage()
        => Assert.Equal(new[] { "TEST CONTROL", "FIRE TEST: OFF, selected", "STALL TEST: OFF", "AURAL WARNING TEST 1: OFF", "Page 1 of 2" },
                        Texts(TestPage));

    [Fact]
    public void Lines_SelectedRow_SaysSelected()
        => Assert.Equal("R FIRE HANDLE, BATT: IN, selected",
                        Texts(new[] { El("row:1", "R FIRE HANDLE, BATT", "IN", "row", "selected") })[0]);

    [Fact]
    public void Lines_RowWithNoValue_IsItsLabel()
        => Assert.Equal("LIGHTS", Texts(new[] { El("row:4", "LIGHTS", "", "row") })[0]);

    [Fact]
    public void Lines_DarkScreen_IsOneLine()
        => Assert.Equal(new[] { "EMS off" }, Texts(new[] { El("state", "EMS off") }));

    [Fact]
    public void Keys_RowThree_AreLsk3AndRsk3()
    {
        var line = Global6000EmsView.Lines(TestPage).Single(l => l.Id == "row:3");
        Assert.Equal("LSK3", Global6000EmsView.LeftKey(line));
        Assert.Equal("RSK3", Global6000EmsView.RightKey(line));
    }

    [Fact]
    public void Keys_NonRow_AreNull()
    {
        foreach (var line in Global6000EmsView.Lines(TestPage).Where(l => !l.Id.StartsWith("row:")))
        {
            Assert.Null(Global6000EmsView.LeftKey(line));
            Assert.Null(Global6000EmsView.RightKey(line));
        }
    }

    // An index page (SYS, BUS) has a link on each side of a row: each is its own line, and both Enter and
    // Shift+Enter press that link's own key.
    [Fact]
    public void Keys_IndexLinks_PressTheirOwnSide()
    {
        var lines = Global6000EmsView.Lines(new[]
        {
            El("lsk:3", "APU", kind: "button"), El("rsk:3", "FIRE", kind: "button"),
        });
        Assert.Equal(new[] { "APU", "FIRE" }, lines.Select(l => l.Text));
        Assert.Equal(("LSK3", "LSK3"), (Global6000EmsView.LeftKey(lines[0]), Global6000EmsView.RightKey(lines[0])));
        Assert.Equal(("RSK3", "RSK3"), (Global6000EmsView.LeftKey(lines[1]), Global6000EmsView.RightKey(lines[1])));
    }

    [Fact]
    public void Lines_KeepTheReadersKeyAsId()
        => Assert.Equal(new[] { "title", "row:1", "row:2", "row:3", "pages" }, Global6000EmsView.Lines(TestPage).Select(l => l.Id));

    [Theory]
    [InlineData(Keys.Alt | Keys.S, "STAT")]
    [InlineData(Keys.Alt | Keys.Y, "SYS")]
    [InlineData(Keys.Alt | Keys.B, "BUS")]
    [InlineData(Keys.Alt | Keys.C, "CNTL")]
    [InlineData(Keys.Alt | Keys.T, "TEST")]
    [InlineData(Keys.Alt | Keys.E, "EMER")]
    [InlineData(Keys.PageUp, "PREV_PG")]
    [InlineData(Keys.PageDown, "NEXT_PG")]
    [InlineData(Keys.Alt | Keys.X, null)]
    [InlineData(Keys.S, null)]
    [InlineData(Keys.Control | Keys.PageDown, null)]
    public void KeyForShortcut_MapsTheSpecKeys(Keys keys, string? expected)
        => Assert.Equal(expected, Global6000EmsView.KeyForShortcut(keys));

    [Fact]
    public void Lines_UnderCommaCulture_AreUnchanged()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            Assert.Equal("Page 1 of 2", Texts(TestPage).Last());
            Assert.Equal("FIRE TEST: OFF, selected", Texts(TestPage)[1]);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
