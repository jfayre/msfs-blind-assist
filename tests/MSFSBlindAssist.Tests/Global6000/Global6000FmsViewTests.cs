using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>The Global FMS window's lines, built from the reader's items as the A380 MFD window reads.</summary>
public class Global6000FmsViewTests
{
    private static Global6000FmsItem Field(string name, string value, string? key = null) =>
        new(5, key ?? "field:" + name, name, value, "text", "", false, Array.Empty<string>(), "");

    private static Global6000FmsItem Choice(string name, string value, params string[] options) =>
        new(7, "choice:" + name, name, value, "select", "", false, options, "");

    private static Global6000FmsItem Button(string text, bool disabled = false) =>
        new(9, "button:" + text, text, "", "", "button", disabled, Array.Empty<string>(), "");

    private static Global6000FmsItem Static(string text, string key = "") =>
        new(0, key, text, "", "", "static", false, Array.Empty<string>(), "");

    private static Global6000FmsItem Alert(string text, string key) =>
        new(0, key, text, "", "", "alert", false, Array.Empty<string>(), "assertive");

    private static string[] Texts(IEnumerable<Global6000FmsItem> items, string? expanded = null) =>
        Global6000FmsView.Lines(items.ToList(), expanded).Select(l => l.Text).ToArray();

    [Fact]
    public void Parse_ReadsItemsInOrder()
    {
        var data = new Dictionary<string, string>
        {
            ["page"] = "DEP PERF",
            ["items.1.aidx"] = "50", ["items.1.key"] = "choice:RWY CONDITION", ["items.1.text"] = "RWY CONDITION",
            ["items.1.value"] = "DRY", ["items.1.type"] = "select", ["items.1.kind"] = "",
            ["items.1.disabled"] = "false", ["items.1.options"] = "DRY\u001fWET", ["items.1.live"] = "",
            ["items.0.aidx"] = "36", ["items.0.key"] = "field:RWY ID", ["items.0.text"] = "RWY ID",
            ["items.0.value"] = "RW13", ["items.0.type"] = "text", ["items.0.disabled"] = "true",
        };
        var items = Global6000FmsView.Parse(data);
        Assert.Equal(2, items.Count);
        Assert.Equal("RWY ID", items[0].Text);
        Assert.Equal(36, items[0].Idx);
        Assert.True(items[0].Disabled);
        Assert.Equal(new[] { "DRY", "WET" }, items[1].Options);
        Assert.Equal("select", items[1].Type);
    }

    // ---- pop-ups: while one is open, the window shows only it ----

    private static Global6000FmsItem Heading(string text) =>
        new(0, "", text, "", "", "heading", false, Array.Empty<string>(), "");

    private static Global6000FmsItem Popup(Global6000FmsItem it) => it with { Tag = "popup" };

    private static readonly Global6000FmsItem[] UplinkOverPage =
    {
        Alert("NOT IN DATABASE", "alert:message:1"),
        Popup(Heading("FPLN UPLINK")),
        Button("Close") with { Tag = "popup-close" },
        Popup(Static("Pull latest OFP from SimBrief.com")),
        Popup(Button("SIMBRIEF")),
        Choice("Page", "FPLN SETUP", "INIT", "FPLN SETUP"),
        Field("ORIG", "CYWG"),
        Button("FPLN UPLINK"),
    };

    [Fact]
    public void Parse_ReadsTheTag()
    {
        var items = Global6000FmsView.Parse(new Dictionary<string, string>
        {
            ["items.0.aidx"] = "3", ["items.0.text"] = "FPLN UPLINK", ["items.0.kind"] = "heading", ["items.0.tag"] = "popup",
            ["items.1.aidx"] = "4", ["items.1.text"] = "ORIG", ["items.1.type"] = "text",
        });
        Assert.True(items[0].IsPopup);
        Assert.False(items[1].IsPopup);
    }

    [Fact]
    public void Lines_WithAPopupOpen_ShowOnlyThePopup() =>
        Assert.Equal(new[] { "FPLN UPLINK", "Close, button", "Pull latest OFP from SimBrief.com", "SIMBRIEF, button" }, Texts(UplinkOverPage));

    [Fact]
    public void Lines_WithNoPopup_ShowThePage() =>
        Assert.Equal(new[] { "NOT IN DATABASE", "Page: FPLN SETUP, combo box, collapsed", "ORIG: CYWG, edit", "FPLN UPLINK, button" },
            Texts(UplinkOverPage.Where(i => !i.IsPopup)));

    [Fact]
    public void PopupTitle_IsItsHeading()
    {
        Assert.Equal("FPLN UPLINK", Global6000FmsView.PopupTitle(UplinkOverPage));
        Assert.Null(Global6000FmsView.PopupTitle(UplinkOverPage.Where(i => !i.IsPopup).ToList()));
    }

    [Fact]
    public void PopupClose_IsItsCloseKey_OrNoneWithoutOne()
    {
        Assert.Equal("Close", Global6000FmsView.PopupClose(UplinkOverPage)?.Text);
        Assert.Null(Global6000FmsView.PopupClose(new[] { Popup(Heading("INDEX")), Popup(Button("FIX...")) }));
    }

    [Fact]
    public void Field_ReadsNameValueEdit() => Assert.Equal(new[] { "ORIG: CYWG, edit" }, Texts(new[] { Field("ORIG", "CYWG") }));

    [Fact]
    public void EmptyField_SaysEmpty() => Assert.Equal(new[] { "Leg 8 via: empty, edit" }, Texts(new[] { Field("Leg 8 via", "") }));

    [Fact]
    public void Choice_Collapsed() =>
        Assert.Equal(new[] { "RWY CONDITION: DRY, combo box, collapsed" }, Texts(new[] { Choice("RWY CONDITION", "DRY", "DRY", "WET") }));

    [Fact]
    public void Choice_Expanded_ListsOptions()
    {
        var lines = Global6000FmsView.Lines(new[] { Choice("RWY CONDITION", "DRY", "DRY", "WET"), Button("EXEC") }, "choice:RWY CONDITION");
        Assert.Equal(new[] { "RWY CONDITION: DRY, combo box, expanded", "DRY, option, selected", "WET, option", "EXEC, button" },
                     lines.Select(l => l.Text).ToArray());
        Assert.Equal("WET", lines[2].Option);
        Assert.Same(lines[0].Item, lines[2].Item);
        Assert.NotEqual(lines[1].Id, lines[2].Id);
    }

    [Fact]
    public void Button_SaysButton() => Assert.Equal(new[] { "EXEC, button" }, Texts(new[] { Button("EXEC") }));

    // The reader names a disabled button "MSG, unavailable"; the window says dimmed, once.
    [Fact]
    public void DisabledButton_SaysDimmedOnce() =>
        Assert.Equal(new[] { "MSG, button, dimmed" }, Texts(new[] { Button("MSG, unavailable", disabled: true) }));

    [Fact]
    public void StaticAndHeading_ReadTheirText() =>
        Assert.Equal(new[] { "DTG ETA FUEL (KG)" }, Texts(new[] { Static("DTG ETA FUEL (KG)") }));

    [Fact]
    public void EmptyText_IsDropped() => Assert.Equal(new[] { "EXEC, button" }, Texts(new[] { Static("  "), Button("EXEC") }));

    [Fact]
    public void Restore_FollowsIdentity()
    {
        var before = Global6000FmsView.Lines(new[] { Field("ORIG", "CYWG"), Field("DEST", "CYYZ") }, null);
        var after = Global6000FmsView.Lines(new[] { Static("FMS2", "s"), Field("ORIG", "CYWG"), Field("DEST", "CYYZ") }, null);
        Assert.Equal(2, Global6000FmsView.Restore(after, before[1].Id, 1));
    }

    [Fact]
    public void Restore_FallsBackToIndex()
    {
        var lines = Global6000FmsView.Lines(new[] { Field("ORIG", "CYWG"), Field("DEST", "CYYZ") }, null);
        Assert.Equal(1, Global6000FmsView.Restore(lines, "gone", 5));
        Assert.Equal(-1, Global6000FmsView.Restore(Array.Empty<Global6000FmsLine>(), "gone", 0));
    }

    [Fact]
    public void ExpandedChoiceGone_ListsNoOptions() =>
        Assert.Equal(new[] { "EXEC, button" }, Texts(new[] { Button("EXEC") }, "choice:RWY CONDITION"));

    [Fact]
    public void NewAlerts_OnceEach_AndAgainUnderANewKey()
    {
        var spoken = new HashSet<string>();
        Assert.Equal(new[] { "INVALID ENTRY" }, Global6000FmsView.NewAlerts(new[] { Alert("INVALID ENTRY", "alert:message:1") }, spoken));
        Assert.Empty(Global6000FmsView.NewAlerts(new[] { Alert("INVALID ENTRY", "alert:message:1") }, spoken));
        Assert.Equal(new[] { "INVALID ENTRY" }, Global6000FmsView.NewAlerts(new[] { Alert("INVALID ENTRY", "alert:message:2") }, spoken));
    }

    // The relay names all its waiting messages "relay:alert": a new text under it is a new message.
    [Fact]
    public void NewAlerts_ANewTextUnderTheSameKey_Speaks()
    {
        var spoken = new HashSet<string>();
        Global6000FmsView.NewAlerts(new[] { Alert("The pedestal display is not answering.", "relay:alert") }, spoken);
        Assert.Equal(new[] { "Restart the simulator to finish installing BA's display reader." },
            Global6000FmsView.NewAlerts(new[] { Alert("Restart the simulator to finish installing BA's display reader.", "relay:alert") }, spoken));
    }

    [Fact]
    public void NewAlerts_AnAlertThatLeftAndCameBack_SpeaksAgain()
    {
        var spoken = new HashSet<string>();
        Global6000FmsView.NewAlerts(new[] { Alert("The pedestal display is showing MAP, not the FMS.", "alert:notfms") }, spoken);
        Global6000FmsView.NewAlerts(Array.Empty<Global6000FmsItem>(), spoken);
        Assert.Single(Global6000FmsView.NewAlerts(new[] { Alert("The pedestal display is showing MAP, not the FMS.", "alert:notfms") }, spoken));
    }
}
