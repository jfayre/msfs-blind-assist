using MSFSBlindAssist.Forms.Global6000;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>The Global windows list (Ctrl+Shift+F in input mode): the FMS window, then the EMS window.</summary>
public class Global6000WindowsTests
{
    [Fact]
    public void Build_ListsFmsThenEms()
    {
        var list = Global6000Windows.Build(() => { }, () => { });
        Assert.Equal(new[]
        {
            "FMS. Flight management, the pedestal display",
            "EMS. Electrical management: circuit breakers, system tests",
        }, list.Select(Global6000WindowsForm.ItemText));
    }

    [Fact]
    public void Build_EntryOpenRunsItsAction()
    {
        string opened = "";
        var list = Global6000Windows.Build(() => opened += "fms", () => opened += "ems");
        list[1].Open();
        Assert.Equal("ems", opened);
        list[0].Open();
        Assert.Equal("emsfms", opened);
    }

    [Fact]
    public void Build_NamesAreUnique()
    {
        var names = Global6000Windows.Build(() => { }, () => { }).Select(e => e.Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }
}
