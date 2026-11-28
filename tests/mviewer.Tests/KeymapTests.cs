using Avalonia.Input;
using Leaflet.UI;
using Xunit;

namespace Leaflet.Tests;

public class KeymapTests
{
    [Fact] public void Mac_CmdK_MapsToCtrlK() => Assert.Equal(new Gesture(Key.K, KeyModifiers.Control), Gesture.From(Key.K, KeyModifiers.Meta, mac: true));
    [Fact] public void Mac_CmdShiftF_KeepsShift() => Assert.Equal(new Gesture(Key.F, KeyModifiers.Control | KeyModifiers.Shift), Gesture.From(Key.F, KeyModifiers.Meta | KeyModifiers.Shift, mac: true));
    [Fact] public void Mac_PhysicalCtrl_NotAGesture() => Assert.Null(Gesture.From(Key.K, KeyModifiers.Control, mac: true));
    [Fact] public void Win_Meta_Ignored() => Assert.Null(Gesture.From(Key.K, KeyModifiers.Meta, mac: false));
    [Fact] public void Win_CtrlK_Unchanged() => Assert.Equal(new Gesture(Key.K, KeyModifiers.Control), Gesture.From(Key.K, KeyModifiers.Control, mac: false));
    [Fact] public void Mac_Display() => Assert.Equal("⌥⇧⌘F", new Gesture(Key.F, KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt).ToString(mac: true));
    [Fact] public void Win_Display() => Assert.Equal("Ctrl+Shift+F", new Gesture(Key.F, KeyModifiers.Control | KeyModifiers.Shift).ToString(mac: false));
    [Fact] public void Store_IsAlwaysCtrlFormat() => Assert.Equal("Ctrl+Shift+F", new Gesture(Key.F, KeyModifiers.Control | KeyModifiers.Shift).Store());
    [Fact] public void Mac_CtrlAlt_Allowed() => Assert.Null(new Gesture(Key.K, KeyModifiers.Control | KeyModifiers.Alt).Problem(mac: true));
    [Fact] public void Win_CtrlAlt_IsAltGr() => Assert.NotNull(new Gesture(Key.K, KeyModifiers.Control | KeyModifiers.Alt).Problem(mac: false));
    [Fact] public void Parse_RoundTrip_StaysCtrl() => Assert.Equal(new Gesture(Key.O, KeyModifiers.Control), Gesture.Parse("Ctrl+O"));
    [Fact] public void MacText_ReplacesCtrl() => Assert.Equal("⌘1…9, ⌘+щелчок", Gesture.MacText("Ctrl+1…9, Ctrl+щелчок"));
}

public class LayoutKeyTests
{
    // Русская раскладка на macOS: Avalonia отдаёт «логическую» клавишу по символу, физическая — V.
    [Fact] public void Mac_NonLatinLayout_UsesPhysicalQwertyKey() => Assert.Equal(Key.V, Gesture.NormalizeKey(Key.None, PhysicalKey.V, mac: true));
    // AZERTY: ⌘Z нажимается физической клавишей W — сочетание должно остаться Z.
    [Fact] public void Mac_LatinLetter_KeepsLayoutKey() => Assert.Equal(Key.Z, Gesture.NormalizeKey(Key.Z, PhysicalKey.W, mac: true));
    [Fact] public void Mac_LatinDigit_KeepsLayoutKey() => Assert.Equal(Key.D1, Gesture.NormalizeKey(Key.D1, PhysicalKey.Digit2, mac: true));
    [Fact] public void Mac_UnknownPhysical_KeepsKey() => Assert.Equal(Key.F5, Gesture.NormalizeKey(Key.F5, PhysicalKey.None, mac: true));
    [Fact] public void Win_KeepsKey() => Assert.Equal(Key.A, Gesture.NormalizeKey(Key.A, PhysicalKey.V, mac: false));
}

public class MacDefaultsTests
{
    [Fact] public void Mac_OptionArrows_NotAssignable() => Assert.NotNull(new Gesture(Key.Left, KeyModifiers.Alt).Problem(mac: true));
    [Fact] public void Win_AltArrows_StillAssignable() => Assert.Null(new Gesture(Key.Left, KeyModifiers.Alt).Problem(mac: false));
    [Fact] public void Mac_CmdTab_NotAssignable() => Assert.NotNull(new Gesture(Key.Tab, KeyModifiers.Control).Problem(mac: true));
    [Fact] public void Mac_CmdH_NotAssignable() => Assert.NotNull(new Gesture(Key.H, KeyModifiers.Control).Problem(mac: true));
    [Fact] public void Mac_EveryDefault_IsAssignable()
    {
        foreach (var a in Keymap.Actions)
            if (Gesture.Parse(Keymap.DefaultOf(a, mac: true)) is { } g) Assert.True(g.Problem(mac: true) == null, $"{a.Id}: {g.Store()}");
    }
    [Fact] public void Win_Defaults_Unchanged()
    {
        Assert.Equal("Alt+←", Keymap.DefaultOf(Keymap.Find("back"), mac: false));
        Assert.Equal("Ctrl+H", Keymap.DefaultOf(Keymap.Find("replace"), mac: false));
        Assert.Equal("Ctrl+Tab", Keymap.DefaultOf(Keymap.Find("next"), mac: false));
    }
    [Fact] public void Mac_Back_IsCmdBracket() => Assert.Equal("Ctrl+[", Keymap.DefaultOf(Keymap.Find("back"), mac: true));
}
