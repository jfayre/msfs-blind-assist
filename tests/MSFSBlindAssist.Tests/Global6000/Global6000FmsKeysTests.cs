using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>The Global FMS window's keypad keys: each names the FMS key the reader presses.</summary>
public class Global6000FmsKeysTests
{
    [Theory]
    [InlineData(Keys.Alt | Keys.E, "EXEC")]
    [InlineData(Keys.Alt | Keys.C, "CNCL")]
    [InlineData(Keys.Alt | Keys.D, "DIR")]
    [InlineData(Keys.Alt | Keys.A, "DEP_ARR")]
    [InlineData(Keys.Alt | Keys.R, "ROUTE")]
    [InlineData(Keys.Alt | Keys.F, "FMS")]
    [InlineData(Keys.Alt | Keys.M, "MSG")]
    [InlineData(Keys.Alt | Keys.I, "IDX")]
    [InlineData(Keys.PageUp, "PREV")]
    [InlineData(Keys.PageDown, "NEXT")]
    public void EachKey_NamesItsFmsKey(Keys key, string fmsKey) => Assert.Equal(fmsKey, Global6000FmsKeys.KeyFor(key));

    [Theory]
    [InlineData(Keys.E)]
    [InlineData(Keys.Alt | Keys.Q)]
    [InlineData(Keys.Control | Keys.E)]
    [InlineData(Keys.Alt | Keys.Shift | Keys.E)]
    [InlineData(Keys.Shift | Keys.PageDown)]
    public void UnmappedKey_IsNull(Keys key) => Assert.Null(Global6000FmsKeys.KeyFor(key));

    // Each window button's Alt letter (what the screen reader names as its shortcut) presses its own key.
    [Fact]
    public void EveryButtonsAltLetter_PressesItsOwnKey()
    {
        Assert.Equal(8, Global6000FmsKeys.Buttons.Count);
        foreach (var (key, label) in Global6000FmsKeys.Buttons)
        {
            int amp = label.IndexOf('&');
            Assert.True(amp >= 0 && amp < label.Length - 1, label);
            var letter = (Keys)char.ToUpperInvariant(label[amp + 1]);
            Assert.Equal(key, Global6000FmsKeys.KeyFor(Keys.Alt | letter));
        }
    }

    [Fact]
    public void EveryMappedKeyIsOneTheReaderPresses()
    {
        var reader = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "coherent-g6000-fms-reader.js"));
        foreach (Keys k in Global6000FmsKeys.Mapped)
            Assert.Contains(Global6000FmsKeys.KeyFor(k)! + ":", reader);
    }
}
