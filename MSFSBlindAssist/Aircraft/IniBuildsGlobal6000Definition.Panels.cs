using System.Globalization;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Global's panel tree, built from the control inventory in docs/global-6000.md. Sections are
/// the cockpit areas; panels come in the order the manual's Normal Procedures first visit them
/// (Cockpit Safety Check, Cockpit Preparation, then Before Start to Securing), controls in the
/// order the flows name them and then in physical order, and a guard sits directly before the
/// switch it covers. Every switch is watched (Continuous + IsAnnounced): the EFB's panel-state
/// presets moved these L:vars from outside the app (measured 2026-12-11).
/// </summary>
public partial class IniBuildsGlobal6000Definition
{
    /// <summary>Controls the flows name that have no working write yet. They are left out of the
    /// tree and listed under "Known gaps" in docs/global-6000.md (a test keeps the two in step).</summary>
    internal static readonly IReadOnlyList<string> KnownGaps = new[] { "ELT" };

    private static Dictionary<double, string> V(params string[] names)
    {
        var d = new Dictionary<double, string>();
        for (int i = 0; i < names.Length; i++) d[i] = names[i];
        return d;
    }

    /// <summary>A watched switch: its L:var is read continuously and its outside changes announced.</summary>
    private static SimVarDefinition Sw(string lvar, string display, Dictionary<double, string> values) => new()
    {
        Name = lvar,
        DisplayName = display,
        Type = SimVarType.LVar,
        UpdateFrequency = UpdateFrequency.Continuous,
        IsAnnounced = true,
        ValueDescriptions = values
    };

    /// <summary>A stock light the sheet has no L:var for, written with its stock set event
    /// (<see cref="KEventWrites"/>; measured 2026-12-12).</summary>
    private static SimVarDefinition Light(string simvar, string display) => new()
    {
        Name = simvar,
        DisplayName = display,
        Type = SimVarType.SimVar,
        Units = "bool",
        UpdateFrequency = UpdateFrequency.Continuous,
        IsAnnounced = true,
        ValueDescriptions = V("Off", "On")
    };

    private static SimVarDefinition Btn(string lvar, string display) => new()
    {
        Name = lvar,
        DisplayName = display,
        Type = SimVarType.LVar,
        UpdateFrequency = UpdateFrequency.Never,
        RenderAsButton = true,
        IsMomentary = true
    };

    /// <summary>A 0-100 knob, offered in steps of ten.</summary>
    private static Dictionary<double, string> Percent()
    {
        var d = new Dictionary<double, string>();
        for (int p = 0; p <= 100; p += 10) d[p] = string.Create(CultureInfo.InvariantCulture, $"{p} percent");
        return d;
    }

    /// <summary>A zone temperature knob: 0 is 15 °C, 50 is 25 °C, 100 is 35 °C (the sheet).</summary>
    private static Dictionary<double, string> ZoneTemperature()
    {
        var d = new Dictionary<double, string>();
        for (int p = 0; p <= 100; p += 10) d[p] = string.Create(CultureInfo.InvariantCulture, $"{15 + p / 5} degrees");
        return d;
    }

    /// <summary>A read-only frequency row: refreshed on every change, spoken by the definition
    /// (<see cref="Global6000Tuning.FormatValue"/>).</summary>
    private static SimVarDefinition Readout(string simvar, string display, string units, string format) => new()
    {
        Name = simvar,
        DisplayName = display,
        Type = SimVarType.SimVar,
        Units = units,
        Format = format,
        UpdateFrequency = UpdateFrequency.Continuous,
        IsAnnounced = true,
        RenderAsReadOnlyStatus = true,
        RefreshControlWhenDefHandled = _ => true
    };

    /// <summary>A typed tuning field (its key ends in _SET): it shows the aircraft's value when
    /// focused and applies a typed one on Enter (<see cref="Global6000Tuning"/>).</summary>
    private static SimVarDefinition Typed(string key, string name, string display, string units, string help) => new()
    {
        Name = name,
        DisplayName = display,
        Type = SimVarType.SimVar,
        Units = units,
        UpdateFrequency = UpdateFrequency.Continuous,
        IsAnnounced = true,
        CurrentValueSourceKey = key,
        EntryHelpText = help
    };

    /// <summary>A stock event button (the radio swaps, ident); its read-back, where it has one, is the
    /// value it changes.</summary>
    private static SimVarDefinition Evt(string evt, string display) => new()
    {
        Name = evt,
        DisplayName = display,
        Type = SimVarType.Event,
        UpdateFrequency = UpdateFrequency.Never,
        RenderAsButton = true
    };

    /// <summary>The Radios, Transponder and Minimums controls: stock sim variables and events the
    /// tuning panel follows (measured 2026-12-12, docs/global-6000.md), and the Global's own NAV
    /// tuning-mode and minimums-mode L:vars.</summary>
    private static void AddTuningVariables(Dictionary<string, SimVarDefinition> g)
    {
        const string mhz = "Type a frequency in megahertz and press Enter";
        for (int n = 1; n <= 2; n++)
        {
            string i = n.ToString(CultureInfo.InvariantCulture);
            g[$"G6K_VHF{i}_ACTIVE"] = Readout($"COM ACTIVE FREQUENCY:{i}", $"VHF {i} Active", "MHz", "F3");
            g[$"G6K_VHF{i}_STBY_SET"] = Typed($"G6K_VHF{i}_STBY_SET", $"COM STANDBY FREQUENCY:{i}", $"VHF {i} Standby", "MHz", mhz);
            g[$"G6K_VHF{i}_SWAP"] = Evt(n == 1 ? "COM_STBY_RADIO_SWAP" : "COM2_RADIO_SWAP", $"VHF {i} Swap");
            g[$"G6K_NAV{i}_ACTIVE"] = Readout($"NAV ACTIVE FREQUENCY:{i}", $"NAV {i} Active", "MHz", "F2");
            g[$"G6K_NAV{i}_STBY_SET"] = Typed($"G6K_NAV{i}_STBY_SET", $"NAV STANDBY FREQUENCY:{i}", $"NAV {i} Standby", "MHz", mhz);
            g[$"G6K_NAV{i}_SWAP"] = Evt($"NAV{i}_RADIO_SWAP", $"NAV {i} Swap");
            g[$"INI_NAV{i}_TUNING_MAN"] = Sw($"INI_NAV{i}_TUNING_MAN", $"NAV {i} Tuning", V("Auto", "Manual"));
            g[$"G6K_ADF{i}_SET"] = Typed($"G6K_ADF{i}_SET", $"ADF ACTIVE FREQUENCY:{i}", $"ADF {i}", "kHz",
                "Type a frequency in kilohertz and press Enter");
        }

        g["G6K_SQUAWK_SET"] = Typed("G6K_SQUAWK_SET", "TRANSPONDER CODE:1", "Squawk", "BCO16",
            "Type four digits, each 0 to 7, and press Enter");
        g["G6K_XPDR_MODE"] = new SimVarDefinition
        {
            Name = "TRANSPONDER STATE:1",
            DisplayName = "Transponder Mode",
            Type = SimVarType.SimVar,
            Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            // The panel's mode word combines this with its TCAS mode (STBY, ON, TA ONLY, TA/RA, AUTO;
            // ini-g6000-ctp.js): the simvar alone is standby (1) or on with altitude (4). 0 (off, a
            // cold aircraft) the panel also shows as STBY, and is not offered.
            OnlyAnnounceValueDescriptionMatches = true,
            ValueDescriptions = new Dictionary<double, string> { [1] = "Standby", [4] = "On" }
        };
        g["G6K_XPDR_IDENT"] = Evt("XPNDR_IDENT_ON", "Ident");

        g["WT_MINIMUMS_MODE"] = Sw("WT_MINIMUMS_MODE", "Minimums Mode", V("Off", "Baro", "Radio"));
        g["G6K_MINS_BARO_SET"] = Typed("G6K_MINS_BARO_SET", "DECISION ALTITUDE MSL", "Baro Minimums", "feet",
            "Type an altitude in feet and press Enter");
        g["G6K_MINS_RADIO_SET"] = Typed("G6K_MINS_RADIO_SET", "DECISION HEIGHT", "Radio Minimums", "feet",
            "Type a height in feet and press Enter");

        AddRadarVariables(g);
    }

    /// <summary>The weather radar, through BA's own L:var mirror of its bus topics (G6K-8,
    /// <see cref="Global6000Radar"/>): the captain's side and the first officer's.</summary>
    private static void AddRadarVariables(Dictionary<string, SimVarDefinition> g)
    {
        var gain = new Dictionary<double, string>();
        for (int v = -3; v <= 3; v++)
            gain[v] = v == 0 ? "Normal" : v.ToString("+0;-0", CultureInfo.InvariantCulture);

        foreach (var (side, who) in new[] { ("PILOT", "Captain"), ("COPILOT", "First Officer") })
        {
            string L(string setting) => Global6000Radar.Lvar(setting, side);
            g[L("POWER")] = Sw(L("POWER"), $"{who} Radar Power", V("Standby", "On", "Test"));
            g[L("MODE")] = Sw(L("MODE"), $"{who} Radar Mode", V("WX", "WX and TURB", "TURB", "MAP"));
            g[L("GAIN")] = Sw(L("GAIN"), $"{who} Radar Gain", gain);
            string tiltKey = $"G6K_RADAR_TILT_{side}_SET";
            g[tiltKey] = new SimVarDefinition
            {
                Name = L("TILT"),
                DisplayName = $"{who} Radar Tilt",
                Type = SimVarType.LVar,
                Units = "degrees",
                UpdateFrequency = UpdateFrequency.Continuous,
                IsAnnounced = true,
                CurrentValueSourceKey = tiltKey,
                EntryHelpText = "Type a tilt in degrees, minus for down, and press Enter"
            };
            g[L("AUTOTILT")] = Sw(L("AUTOTILT"), $"{who} Radar Auto Tilt", V("Off", "On"));
        }
    }

    private static Dictionary<double, string> FireBottle() => new()
    {
        [-1] = "Discharge bottle 1",
        [0] = "Centred",
        [1] = "Discharge bottle 2"
    };

    protected override Dictionary<string, SimVarDefinition> BuildVariables()
    {
        var variables = GetBaseVariables();
        var onOff = V("Off", "On");
        var normalOff = V("On", "Off");           // 0 = ON (normal), 1 = OFF / reset
        var autoOff = V("Auto", "Off");
        var guard = V("Closed", "Open");
        var offAutoOn = V("Off", "Auto", "On");
        var inhibit = V("Normal", "Inhibited");
        var muted = V("Normal", "Muted");
        var pulseOffSteady = V("Pulse", "Off", "Steady");
        var onOffAuto = V("On", "Off", "Auto");

        var g = new Dictionary<string, SimVarDefinition>
        {
            // ---------------- Overhead ----------------
            // Fire Protection
            ["INI_LEVER_FIRE_ENG_L"] = Sw("INI_LEVER_FIRE_ENG_L", "Left Engine Fire Handle", V("Stowed", "Pulled")),
            ["INI_LEVER_FIRE_ENG_R"] = Sw("INI_LEVER_FIRE_ENG_R", "Right Engine Fire Handle", V("Stowed", "Pulled")),
            ["INI_LEVER_FIRE_APU"] = Sw("INI_LEVER_FIRE_APU", "APU Fire Handle", V("Stowed", "Pulled")),
            ["INI_LEVER_FIRE_ENG_L_TURN"] = Sw("INI_LEVER_FIRE_ENG_L_TURN", "Left Engine Fire Bottle", FireBottle()),
            ["INI_LEVER_FIRE_ENG_R_TURN"] = Sw("INI_LEVER_FIRE_ENG_R_TURN", "Right Engine Fire Bottle", FireBottle()),
            ["INI_LEVER_FIRE_APU_TURN"] = Sw("INI_LEVER_FIRE_APU_TURN", "APU Fire Bottle", FireBottle()),

            // Hydraulics
            ["TOGGLE_HYDRAULIC_1B"] = Sw("TOGGLE_HYDRAULIC_1B", "Hydraulic Pump 1B", onOffAuto),
            ["TOGGLE_HYDRAULIC_2B"] = Sw("TOGGLE_HYDRAULIC_2B", "Hydraulic Pump 2B", onOffAuto),
            ["TOGGLE_HYDRAULIC_3B"] = Sw("TOGGLE_HYDRAULIC_3B", "Hydraulic Pump 3B", onOffAuto),
            ["TOGGLE_HYDRAULIC_3A"] = Sw("TOGGLE_HYDRAULIC_3A", "Hydraulic Pump 3A", onOff),
            ["GUARD_L_HYD_SOV"] = Sw("GUARD_L_HYD_SOV", "Left Hydraulic Shutoff Valve Guard", guard),
            ["SWITCH_L_HYD_SOV"] = Sw("SWITCH_L_HYD_SOV", "Left Hydraulic Shutoff Valve", V("Open", "Closed")),
            ["GUARD_R_HYD_SOV"] = Sw("GUARD_R_HYD_SOV", "Right Hydraulic Shutoff Valve Guard", guard),
            ["SWITCH_R_HYD_SOV"] = Sw("SWITCH_R_HYD_SOV", "Right Hydraulic Shutoff Valve", V("Open", "Closed")),

            // Electrical
            ["TOGGLE_BAT_MASTER"] = Sw("TOGGLE_BAT_MASTER", "Battery Master", V("Off", "Emergency", "On")),
            ["SWITCH_EXT_AC"] = Sw("SWITCH_EXT_AC", "External AC Power", onOff),
            ["SWITCH_EXT_DC"] = Sw("SWITCH_EXT_DC", "External DC Power", onOff),
            ["SWITCH_APU_GEN"] = Sw("SWITCH_APU_GEN", "APU Generator", normalOff),
            ["SWITCH_GEN_1"] = Sw("SWITCH_GEN_1", "Generator 1", normalOff),
            ["SWITCH_GEN_2"] = Sw("SWITCH_GEN_2", "Generator 2", normalOff),
            ["SWITCH_GEN_3"] = Sw("SWITCH_GEN_3", "Generator 3", normalOff),
            ["SWITCH_GEN_4"] = Sw("SWITCH_GEN_4", "Generator 4", normalOff),
            ["GUARD_EMER_DC"] = Sw("GUARD_EMER_DC", "Emergency DC Guard", guard),
            ["SWITCH_EMER_DC"] = Sw("SWITCH_EMER_DC", "Emergency DC", V("Normal", "On")),
            ["GUARD_RAT"] = Sw("GUARD_RAT", "RAT Generator Guard", guard),
            ["SWITCH_RAT"] = Sw("SWITCH_RAT", "RAT Generator", normalOff),

            // Exterior Lights
            ["LIGHT_NAV"] = Light("LIGHT NAV", "Navigation Lights"),
            ["TOGGLE_LX_NLG"] = Sw("TOGGLE_LX_NLG", "Nose Gear Landing Light", pulseOffSteady),
            ["TOGGLE_LX_L_WING"] = Sw("TOGGLE_LX_L_WING", "Left Wing Landing Light", pulseOffSteady),
            ["TOGGLE_LX_R_WING"] = Sw("TOGGLE_LX_R_WING", "Right Wing Landing Light", pulseOffSteady),
            ["TOGGLE_LX_BEACON"] = Sw("TOGGLE_LX_BEACON", "Beacon", V("White", "Off", "Red")),
            ["TOGGLE_LX_TAXI"] = Sw("TOGGLE_LX_TAXI", "Taxi and Wingtip Lights", V("Wingtip", "Off", "On")),
            ["LIGHT_STROBE"] = Light("LIGHT STROBE", "Strobe Lights"),
            ["LIGHT_LOGO"] = Light("LIGHT LOGO", "Logo Lights"),

            // APU. START is never sprung back by the app (see SpringPositions).
            ["KNOB_APU"] = Sw("KNOB_APU", "APU Master", V("Off", "Run", "Start")),
            ["KNOB_APU_BLEED"] = Sw("KNOB_APU_BLEED", "APU Bleed", offAutoOn),

            // Cabin Systems. CABIN_OUT is "Ka-Band SATCOM ground transmit" on the sheet; the flows'
            // "CABIN OUTLETS" sits beside Cabin Power (an open question in docs/global-6000.md).
            ["SWITCH_MISC_CABIN_OUT"] = Sw("SWITCH_MISC_CABIN_OUT", "Cabin Outlets", onOff),
            ["SWITCH_MISC_CABIN_PWR"] = Sw("SWITCH_MISC_CABIN_PWR", "Cabin Power", normalOff),

            // Aural Warning
            ["GUARD_AURAL_WRN_1"] = Sw("GUARD_AURAL_WRN_1", "Aural Warning 1 Guard", guard),
            ["SWITCH_AURAL_WRN_1"] = Sw("SWITCH_AURAL_WRN_1", "Aural Warning 1", muted),
            ["GUARD_AURAL_WRN_2"] = Sw("GUARD_AURAL_WRN_2", "Aural Warning 2 Guard", guard),
            ["SWITCH_AURAL_WRN_2"] = Sw("SWITCH_AURAL_WRN_2", "Aural Warning 2", muted),
            ["SWITCH_HORN_MUTE"] = Sw("SWITCH_HORN_MUTE", "Horn Mute", muted),

            // Fuel
            ["SWITCH_FUEL_PRI_L"] = Sw("SWITCH_FUEL_PRI_L", "Left Primary Fuel Pump", autoOff),
            ["SWITCH_FUEL_PRI_R"] = Sw("SWITCH_FUEL_PRI_R", "Right Primary Fuel Pump", autoOff),
            ["SWITCH_FUEL_AUX_L"] = Sw("SWITCH_FUEL_AUX_L", "Left Auxiliary Fuel Pump", autoOff),
            ["SWITCH_FUEL_AUX_R"] = Sw("SWITCH_FUEL_AUX_R", "Right Auxiliary Fuel Pump", autoOff),
            ["SWITCH_XFEED_SOV"] = Sw("SWITCH_XFEED_SOV", "Fuel Crossfeed", V("Closed", "Open")),
            ["SWITCH_FUEL_RECIRC_L"] = Sw("SWITCH_FUEL_RECIRC_L", "Left Fuel Recirculation", autoOff),
            ["SWITCH_FUEL_RECIRC_R"] = Sw("SWITCH_FUEL_RECIRC_R", "Right Fuel Recirculation", autoOff),
            ["KNOB_FUEL_WING_XFR"] = Sw("KNOB_FUEL_WING_XFR", "Wing Fuel Transfer", V("Auto", "To Right Wing", "Off", "To Left Wing")),
            ["KNOB_AFT_XFR_MODE"] = Sw("KNOB_AFT_XFR_MODE", "Aft Fuel Transfer", offAutoOn),

            // Engine
            ["SWITCH_IGNITION"] = Sw("SWITCH_IGNITION", "Continuous Ignition", V("Normal", "On")),
            ["KNOB_ENG_START"] = Sw("KNOB_ENG_START", "Engine Start Selector", V("Left Crank", "Auto", "Right Crank")),
            ["TOGGLE_ENG_L_MODE"] = Sw("TOGGLE_ENG_L_MODE", "Left Engine Control Mode", V("EPR", "N1")),
            ["TOGGLE_ENG_R_MODE"] = Sw("TOGGLE_ENG_R_MODE", "Right Engine Control Mode", V("EPR", "N1")),

            // Temperature, Bleed and Air Conditioning
            ["KNOB_COCKPIT_TEMP"] = Sw("KNOB_COCKPIT_TEMP", "Cockpit Temperature", ZoneTemperature()),
            ["KNOB_FWD_TEMP"] = Sw("KNOB_FWD_TEMP", "Forward Cabin Temperature", ZoneTemperature()),
            ["KNOB_AFT_TEMP"] = Sw("KNOB_AFT_TEMP", "Aft Cabin Temperature", ZoneTemperature()),
            ["SWITCH_L_PACK"] = Sw("SWITCH_L_PACK", "Left Pack", autoOff),
            ["SWITCH_R_PACK"] = Sw("SWITCH_R_PACK", "Right Pack", autoOff),
            ["SWITCH_AIR_TRM"] = Sw("SWITCH_AIR_TRM", "Trim Air", normalOff),
            ["SWITCH_AIR_RECIRC"] = Sw("SWITCH_AIR_RECIRC", "Recirculation Fans", normalOff),
            ["GUARD_AIR_RAM"] = Sw("GUARD_AIR_RAM", "Ram Air Guard", guard),
            ["SWITCH_AIR_RAM"] = Sw("SWITCH_AIR_RAM", "Ram Air", V("Closed", "Open")),
            ["GUARD_AUX_PRESS"] = Sw("GUARD_AUX_PRESS", "Auxiliary Pressurization Guard", guard),
            ["SWITCH_AUX_PRESS"] = Sw("SWITCH_AUX_PRESS", "Auxiliary Pressurization", onOff),
            ["KNOB_PACK_CTRL"] = Sw("KNOB_PACK_CTRL", "Pack Control", V("Normal", "High", "Manual", "Low")),
            ["KNOB_L_ENG_BLEED"] = Sw("KNOB_L_ENG_BLEED", "Left Engine Bleed", offAutoOn),
            ["KNOB_R_ENG_BLEED"] = Sw("KNOB_R_ENG_BLEED", "Right Engine Bleed", offAutoOn),
            ["TOGGLE_L_TEMP"] = Sw("TOGGLE_L_TEMP", "Left Pack Manual Temperature", V("Colder", "Neutral", "Hotter")),
            ["TOGGLE_R_TEMP"] = Sw("TOGGLE_R_TEMP", "Right Pack Manual Temperature", V("Colder", "Neutral", "Hotter")),
            ["KNOB_XBLEED_MODE"] = Sw("KNOB_XBLEED_MODE", "Crossbleed", V("Closed", "Auto", "Open")),

            // Anti-Ice
            ["KNOB_ICE_L_COWL"] = Sw("KNOB_ICE_L_COWL", "Left Cowl Anti-Ice", offAutoOn),
            ["KNOB_ICE_R_COWL"] = Sw("KNOB_ICE_R_COWL", "Right Cowl Anti-Ice", offAutoOn),
            ["KNOB_ICE_WING"] = Sw("KNOB_ICE_WING", "Wing Anti-Ice", offAutoOn),
            ["KNOB_WING_XBLEED"] = Sw("KNOB_WING_XBLEED", "Wing Anti-Ice Crossbleed", V("From Left", "Off", "From Right")),

            // Pressurization
            ["SWITCH_PRESS_MAN"] = Sw("SWITCH_PRESS_MAN", "Pressurization Mode", V("Auto", "Manual")),
            ["SWITCH_EMER_DEPRESS"] = Sw("SWITCH_EMER_DEPRESS", "Emergency Depressurization", onOff),
            ["SWITCH_OUTFLOW_VLV_1"] = Sw("SWITCH_OUTFLOW_VLV_1", "Outflow Valve 1", V("Normal", "Closed")),
            ["SWITCH_OUTFLOW_VLV_2"] = Sw("SWITCH_OUTFLOW_VLV_2", "Outflow Valve 2", V("Normal", "Closed")),
            ["SWITCH_EMER_DEPRESS_GUARD"] = Sw("SWITCH_EMER_DEPRESS_GUARD", "Ditching Guard", guard),
            ["SWITCH_DITCHING"] = Sw("SWITCH_DITCHING", "Ditching", onOff),
            ["TOGGLE_LDG_ELEV_MAN"] = Sw("TOGGLE_LDG_ELEV_MAN", "Landing Elevation Mode", V("FMS", "Manual")),
            ["TOGGLE_PRESS_RATE"] = Sw("TOGGLE_PRESS_RATE", "Cabin Rate Limit", V("Normal", "High")),
            ["TOGGLE_PRESS_MAN_ALT"] = Sw("TOGGLE_PRESS_MAN_ALT", "Manual Cabin Altitude", V("Up", "Neutral", "Down")),
            ["TOGGLE_LDG_ELEV_UP"] = Sw("TOGGLE_LDG_ELEV_UP", "Manual Landing Elevation", V("Up", "Neutral", "Down")),

            // Windshield Heat
            ["KNOB_WINDSHIELD_HT_L"] = Sw("KNOB_WINDSHIELD_HT_L", "Left Windshield Heat", onOff),
            ["KNOB_WINDSHIELD_HT_R"] = Sw("KNOB_WINDSHIELD_HT_R", "Right Windshield Heat", onOff),

            // Passenger Signs and Emergency Lights
            ["TOGGLE_EMER_LIGHTS"] = Sw("TOGGLE_EMER_LIGHTS", "Emergency Lights", V("On", "Off", "Armed")),
            ["TOGGLE_PAX_BELTS"] = Sw("TOGGLE_PAX_BELTS", "Seat Belt Sign", onOffAuto),
            ["TOGGLE_PAX_SMKG"] = Sw("TOGGLE_PAX_SMKG", "No Smoking Sign", onOffAuto),

            // Standby Compass, Reading Lights
            ["SWITCH_STANDBY_COMPASS"] = Sw("SWITCH_STANDBY_COMPASS", "Standby Compass", V("Retracted", "Extended")),
            ["TOGGLE_JUMP_LIGHT"] = Sw("TOGGLE_JUMP_LIGHT", "Jump Seat Reading Light", onOff),

            // Oxygen (place on the overhead uncertain)
            ["KNOB_PAX_OXY_SEL"] = Sw("KNOB_PAX_OXY_SEL", "Passenger Oxygen", V("Closed", "Normal", "Override")),
            ["SWITCH_THERA_OXY"] = Sw("SWITCH_THERA_OXY", "Therapeutic Oxygen", onOff),

            // Recorders (place on the overhead uncertain)
            ["BUTTON_CVR_TEST"] = Btn("BUTTON_CVR_TEST", "Voice Recorder Test"),
            ["BUTTON_CVR_ERASE"] = Btn("BUTTON_CVR_ERASE", "Voice Recorder Erase"),
            ["BUTTON_EVENT"] = Btn("BUTTON_EVENT", "Flight Data Recorder Event"),

            // ---------------- Glareshield ----------------
            ["ROTARY_CTP_BARO_BIG_1"] = Sw("ROTARY_CTP_BARO_BIG_1", "Captain Baro Units", V("Inches", "Hectopascals")),
            ["XMLVAR_Baro1_ForcedToSTD"] = Sw("XMLVAR_Baro1_ForcedToSTD", "Captain Baro Standard", V("Local QNH", "Standard")),
            ["XMLVAR_SpeedIsManuallySet"] = Sw("XMLVAR_SpeedIsManuallySet", "Speed Mode", V("FMS", "Manual")),
            ["XMLVAR_AirSpeedIsInMach"] = Sw("XMLVAR_AirSpeedIsInMach", "Speed Units", V("Knots", "Mach")),
            ["BUTTON_FCP_EDM_GUARD"] = Sw("BUTTON_FCP_EDM_GUARD", "Emergency Descent Guard", guard),
            ["BUTTON_FCP_EDM"] = Btn("BUTTON_FCP_EDM", "Emergency Descent"),
            ["XMLVAR_Autopilot_Altitude_Increment"] = Sw("XMLVAR_Autopilot_Altitude_Increment", "Altitude Step",
                new Dictionary<double, string> { [100] = "100 feet", [1000] = "1000 feet" }),
            ["INI_ALT_KNOB_MODE"] = Sw("INI_ALT_KNOB_MODE", "Altitude Units", V("Feet", "Metres")),
            ["ROTARY_CTP_BARO_BIG_2"] = Sw("ROTARY_CTP_BARO_BIG_2", "First Officer Baro Units", V("Inches", "Hectopascals")),
            ["XMLVAR_Baro2_ForcedToSTD"] = Sw("XMLVAR_Baro2_ForcedToSTD", "First Officer Baro Standard", V("Local QNH", "Standard")),

            // ---------------- Main Panel ----------------
            // Pilot Side Panels
            ["TOGGLE_NOSE_STEER"] = Sw("TOGGLE_NOSE_STEER", "Nose Steering", V("Off", "Armed")),
            ["TOGGLE_STALL_PUSHER_1"] = Sw("TOGGLE_STALL_PUSHER_1", "Captain Stall Pusher", onOff),
            ["TOGGLE_STALL_PUSHER_2"] = Sw("TOGGLE_STALL_PUSHER_2", "First Officer Stall Pusher", onOff),
            ["BUTTON_OXY_TEST_1"] = Btn("BUTTON_OXY_TEST_1", "Captain Oxygen Test"),
            ["BUTTON_OXY_MASK_TEST_1"] = Btn("BUTTON_OXY_MASK_TEST_1", "Captain Oxygen Mask Test"),
            ["BUTTON_OXY_TEST_2"] = Btn("BUTTON_OXY_TEST_2", "First Officer Oxygen Test"),
            ["BUTTON_OXY_MASK_TEST_2"] = Btn("BUTTON_OXY_MASK_TEST_2", "First Officer Oxygen Mask Test"),
            ["CHRONO_CHR_1"] = Btn("CHRONO_CHR_1", "Captain Clock Chronograph"),
            ["CHRONO_MODE_1"] = Btn("CHRONO_MODE_1", "Captain Clock Mode"),
            ["CHRONO_RST_1"] = Btn("CHRONO_RST_1", "Captain Clock Reset"),
            ["CHRONO_SEL_1"] = Btn("CHRONO_SEL_1", "Captain Clock Select"),
            ["CHRONO_CHR_2"] = Btn("CHRONO_CHR_2", "First Officer Clock Chronograph"),
            ["CHRONO_MODE_2"] = Btn("CHRONO_MODE_2", "First Officer Clock Mode"),
            ["CHRONO_RST_2"] = Btn("CHRONO_RST_2", "First Officer Clock Reset"),
            ["CHRONO_SEL_2"] = Btn("CHRONO_SEL_2", "First Officer Clock Select"),

            // HUD
            ["SWITCH_HUD"] = Sw("SWITCH_HUD", "HUD", V("Stowed", "Deployed")),
            ["ROTARY_HUD_CPT"] = Sw("ROTARY_HUD_CPT", "HUD Brightness", Percent()),
            ["ROTARY_HUD_CPT_MODE"] = Sw("ROTARY_HUD_CPT_MODE", "HUD Vision Mode", V("HUD only", "HUD and EVS", "HUD and SVS", "HUD and CVS")),
            ["ROTARY_CVS_CPT"] = Sw("ROTARY_CVS_CPT", "CVS Contrast", Percent()),
            ["INI_HUD_COVER"] = Sw("INI_HUD_COVER", "HUD Cover", V("Removed", "Fitted")),

            // Standby Instrument
            ["BUTTON_ISI_STD"] = Btn("BUTTON_ISI_STD", "Standby Baro Standard"),
            ["BUTTON_ISI_BRT_PLUS"] = Btn("BUTTON_ISI_BRT_PLUS", "Standby Brightness Up"),
            ["BUTTON_ISI_BRT_MINUS"] = Btn("BUTTON_ISI_BRT_MINUS", "Standby Brightness Down"),
            ["BUTTON_ISI_CAGE"] = Btn("BUTTON_ISI_CAGE", "Standby Cage"),

            // TAWS
            ["SWITCH_TAWS_GS"] = Sw("SWITCH_TAWS_GS", "Glideslope Inhibit", inhibit),
            ["SWITCH_TAWS_FLAPS"] = Sw("SWITCH_TAWS_FLAPS", "Flap Inhibit", inhibit),
            ["SWITCH_TAWS_TERRAIN"] = Sw("SWITCH_TAWS_TERRAIN", "Terrain Inhibit", inhibit),

            // Landing Gear (the autobrake selector's place is uncertain)
            ["KNOB_AUTOBRAKE_SEL"] = Sw("KNOB_AUTOBRAKE_SEL", "Autobrake", V("Off", "Low", "Medium", "High")),
            ["SWITCH_GEAR_DOWN_LOCK"] = Sw("SWITCH_GEAR_DOWN_LOCK", "Gear Down-Lock Release", V("Normal", "Released")),
            ["BUTTON_BTMS_RESET"] = Btn("BUTTON_BTMS_RESET", "Brake Temperature Reset"),

            // Yokes. The disconnect buttons fire their H: event alone (HEventWrites).
            ["MASTER_DISCO_003"] = Btn("MASTER_DISCO_003", "Captain Autopilot Disconnect"),
            ["MASTER_DISCO_2"] = Btn("MASTER_DISCO_2", "First Officer Autopilot Disconnect"),
            ["INI_FPV_CAGE_SWITCH"] = Sw("INI_FPV_CAGE_SWITCH", "Flight Path Vector Cage", V("Uncaged", "Caged")),

            // ---------------- Pedestal ----------------
            ["TOGGLE_RUN_ENG_1"] = Sw("TOGGLE_RUN_ENG_1", "Left Engine Run", V("Off", "Run")),
            ["TOGGLE_RUN_ENG_2"] = Sw("TOGGLE_RUN_ENG_2", "Right Engine Run", V("Off", "Run")),
            ["INI_FSCL_UNLATCH"] = Sw("INI_FSCL_UNLATCH", "Flight Spoiler Unlatch", V("Locked", "Released")),
            // RAT_MAN_DEPLOY latches: the RAT stays out until the EFB's Ground Services "Retract RAT".
            ["GEAR_MANUAL_RELEASE_COVER"] = Sw("GEAR_MANUAL_RELEASE_COVER", "Gear and RAT Release Cover", guard),
            ["RAT_MAN_DEPLOY"] = Sw("RAT_MAN_DEPLOY", "RAT Release (stays out until the EFB retracts it)", V("Stowed", "Deployed")),
            ["TOGGLE_LX_MASTER_INTEG"] = Sw("TOGGLE_LX_MASTER_INTEG", "Master Integral Lights", V("On", "Auto", "Off")),
            ["TOGGLE_LX_PB"] = Sw("TOGGLE_LX_PB", "Push-Button Brightness", V("Bright", "Dim")),
            ["SWITCH_DOME_LIGHT"] = Sw("SWITCH_DOME_LIGHT", "Dome Light", onOff),
            ["TOGGLE_LX_FOOT"] = Sw("TOGGLE_LX_FOOT", "Footwell Lights", onOff),
            ["TOGGLE_LX_EYE_REF"] = Sw("TOGGLE_LX_EYE_REF", "Eye Reference Light", onOff),
            ["INI_PARKING_BRAKE"] = Sw("INI_PARKING_BRAKE", "Parking Brake", V("Released", "Set")),
            ["KNOB_RSP_DISPLAYS_MODE"] = Sw("KNOB_RSP_DISPLAYS_MODE", "Displays", V("Normal", "Reversion")),
            ["KNOB_RSP_TUNE"] = Sw("KNOB_RSP_TUNE", "Radio Tune Mode", V("VHF 2 on 121.5", "Normal", "Display Inhibit")),
            ["BUTTON_L_PFD_ADC"] = Btn("BUTTON_L_PFD_ADC", "Left PFD Air Data Source"),
            ["BUTTON_L_PFD_IRS"] = Btn("BUTTON_L_PFD_IRS", "Left PFD IRS Source"),
            ["BUTTON_R_PFD_ADC"] = Btn("BUTTON_R_PFD_ADC", "Right PFD Air Data Source"),
            ["BUTTON_R_PFD_IRS"] = Btn("BUTTON_R_PFD_IRS", "Right PFD IRS Source"),
            ["BUTTON_RSP_12"] = Btn("BUTTON_RSP_12", "Autopilot Coupled Side"),
            ["INI_GLD_SWITCH_POS"] = Sw("INI_GLD_SWITCH_POS", "Ground Lift Dump", V("Manual Arm", "Auto", "Off")),
            ["SWITCH_STAB_CH1"] = Sw("SWITCH_STAB_CH1", "Stabilizer Trim Channel 1", normalOff),
            ["SWITCH_STAB_CH2"] = Sw("SWITCH_STAB_CH2", "Stabilizer Trim Channel 2", normalOff),
            ["REV_THRUST_1"] = Sw("REV_THRUST_1", "Left Reverse Lock", V("Locked", "Lifted")),
            ["REV_THRUST_2"] = Sw("REV_THRUST_2", "Right Reverse Lock", V("Locked", "Lifted")),
            ["AT_DISCO_ENG_1"] = Btn("AT_DISCO_ENG_1", "Left Autothrottle Disconnect"),
            ["AT_DISCO_ENG_2"] = Btn("AT_DISCO_ENG_2", "Right Autothrottle Disconnect"),
            ["KNOB_DATA_UPLOAD"] = Sw("KNOB_DATA_UPLOAD", "Data Upload",
                new Dictionary<double, string> { [1] = "Position 1", [2] = "Position 2", [3] = "Position 3" }),
        };
        AddTuningVariables(g);

        foreach (var kvp in g)
        {
            // The definition speaks a switch change itself (ProcessSimVarUpdate returns true), so an
            // open combo follows an outside change only through this refresh. A switch rests only at
            // a listed position, and the combo writes on a user commit alone.
            if (kvp.Value.IsAnnounced && kvp.Value.ValueDescriptions.Count > 0)
            {
                var positions = kvp.Value.ValueDescriptions;
                kvp.Value.RefreshControlWhenDefHandled = v => positions.ContainsKey(v);
            }
            variables[kvp.Key] = kvp.Value;
        }
        AddAutopilotStateVariables(variables);
        return variables;
    }

    public override Dictionary<string, List<string>> GetPanelStructure() => new()
    {
        ["Overhead"] = new()
        {
            "Fire Protection", "Hydraulics", "Electrical", "Exterior Lights", "APU", "Cabin Systems",
            "Aural Warning", "Fuel", "Engine", "Temperature, Bleed and Air Conditioning", "Anti-Ice",
            "Pressurization", "Windshield Heat", "Passenger Signs and Emergency Lights", "Standby Compass",
            "Reading Lights", "Oxygen", "Recorders",
        },
        // The tuning panel's pages come after the captain's baro (G6K-5: Cockpit Preparation sets
        // the ATC/TCAS, minimums and radar there).
        ["Glareshield"] = new()
        {
            "Captain's Tuning Panel", "Radios", "Transponder", "Minimums", "Weather Radar",
            "Flight Control Panel", "First Officer's Tuning Panel",
        },
        ["Main Panel"] = new() { "Pilot Side Panels", "HUD", "Standby Instrument", "TAWS", "Landing Gear", "Yokes" },
        ["Pedestal"] = new()
        {
            "Engine Run", "Flight Spoiler", "RAT and Gear Release", "Cockpit Lights", "Parking Brake",
            "Reversion Switch Panel", "Ground Lift Dump", "Trims", "Thrust Levers", "Crew Area",
        },
    };

    protected override Dictionary<string, List<string>> BuildPanelControls() => new()
    {
        // Overhead
        ["Fire Protection"] = new() { "INI_LEVER_FIRE_ENG_L", "INI_LEVER_FIRE_ENG_R", "INI_LEVER_FIRE_APU",
            "INI_LEVER_FIRE_ENG_L_TURN", "INI_LEVER_FIRE_ENG_R_TURN", "INI_LEVER_FIRE_APU_TURN" },
        ["Hydraulics"] = new() { "TOGGLE_HYDRAULIC_1B", "TOGGLE_HYDRAULIC_2B", "TOGGLE_HYDRAULIC_3B", "TOGGLE_HYDRAULIC_3A",
            "GUARD_L_HYD_SOV", "SWITCH_L_HYD_SOV", "GUARD_R_HYD_SOV", "SWITCH_R_HYD_SOV" },
        ["Electrical"] = new() { "TOGGLE_BAT_MASTER", "SWITCH_EXT_AC", "SWITCH_EXT_DC", "SWITCH_APU_GEN",
            "SWITCH_GEN_1", "SWITCH_GEN_2", "SWITCH_GEN_3", "SWITCH_GEN_4", "GUARD_EMER_DC", "SWITCH_EMER_DC",
            "GUARD_RAT", "SWITCH_RAT" },
        ["Exterior Lights"] = new() { "LIGHT_NAV", "TOGGLE_LX_NLG", "TOGGLE_LX_L_WING", "TOGGLE_LX_R_WING",
            "TOGGLE_LX_BEACON", "TOGGLE_LX_TAXI", "LIGHT_STROBE", "LIGHT_LOGO" },
        ["APU"] = new() { "KNOB_APU", "KNOB_APU_BLEED" },
        ["Cabin Systems"] = new() { "SWITCH_MISC_CABIN_OUT", "SWITCH_MISC_CABIN_PWR" },
        ["Aural Warning"] = new() { "GUARD_AURAL_WRN_1", "SWITCH_AURAL_WRN_1", "GUARD_AURAL_WRN_2",
            "SWITCH_AURAL_WRN_2", "SWITCH_HORN_MUTE" },
        ["Fuel"] = new() { "SWITCH_FUEL_PRI_L", "SWITCH_FUEL_PRI_R", "SWITCH_FUEL_AUX_L", "SWITCH_FUEL_AUX_R",
            "SWITCH_XFEED_SOV", "SWITCH_FUEL_RECIRC_L", "SWITCH_FUEL_RECIRC_R", "KNOB_FUEL_WING_XFR", "KNOB_AFT_XFR_MODE" },
        ["Engine"] = new() { "SWITCH_IGNITION", "KNOB_ENG_START", "TOGGLE_ENG_L_MODE", "TOGGLE_ENG_R_MODE" },
        ["Temperature, Bleed and Air Conditioning"] = new() { "KNOB_COCKPIT_TEMP", "KNOB_FWD_TEMP", "KNOB_AFT_TEMP",
            "SWITCH_L_PACK", "SWITCH_R_PACK", "SWITCH_AIR_TRM", "SWITCH_AIR_RECIRC", "GUARD_AIR_RAM", "SWITCH_AIR_RAM",
            "GUARD_AUX_PRESS", "SWITCH_AUX_PRESS", "KNOB_PACK_CTRL", "KNOB_L_ENG_BLEED", "KNOB_R_ENG_BLEED",
            "TOGGLE_L_TEMP", "TOGGLE_R_TEMP", "KNOB_XBLEED_MODE" },
        ["Anti-Ice"] = new() { "KNOB_ICE_L_COWL", "KNOB_ICE_R_COWL", "KNOB_ICE_WING", "KNOB_WING_XBLEED" },
        ["Pressurization"] = new() { "SWITCH_PRESS_MAN", "SWITCH_EMER_DEPRESS", "SWITCH_OUTFLOW_VLV_1",
            "SWITCH_OUTFLOW_VLV_2", "SWITCH_EMER_DEPRESS_GUARD", "SWITCH_DITCHING", "TOGGLE_LDG_ELEV_MAN",
            "TOGGLE_PRESS_RATE", "TOGGLE_PRESS_MAN_ALT", "TOGGLE_LDG_ELEV_UP" },
        ["Windshield Heat"] = new() { "KNOB_WINDSHIELD_HT_L", "KNOB_WINDSHIELD_HT_R" },
        ["Passenger Signs and Emergency Lights"] = new() { "TOGGLE_EMER_LIGHTS", "TOGGLE_PAX_BELTS", "TOGGLE_PAX_SMKG" },
        ["Standby Compass"] = new() { "SWITCH_STANDBY_COMPASS" },
        ["Reading Lights"] = new() { "TOGGLE_JUMP_LIGHT" },
        ["Oxygen"] = new() { "KNOB_PAX_OXY_SEL", "SWITCH_THERA_OXY" },
        ["Recorders"] = new() { "BUTTON_CVR_TEST", "BUTTON_CVR_ERASE", "BUTTON_EVENT" },

        // Glareshield, left to right
        ["Captain's Tuning Panel"] = new() { "ROTARY_CTP_BARO_BIG_1", "XMLVAR_Baro1_ForcedToSTD" },
        ["Radios"] = new()
        {
            "G6K_VHF1_ACTIVE", "G6K_VHF1_STBY_SET", "G6K_VHF1_SWAP",
            "G6K_VHF2_ACTIVE", "G6K_VHF2_STBY_SET", "G6K_VHF2_SWAP",
            "G6K_NAV1_ACTIVE", "G6K_NAV1_STBY_SET", "G6K_NAV1_SWAP", "INI_NAV1_TUNING_MAN",
            "G6K_NAV2_ACTIVE", "G6K_NAV2_STBY_SET", "G6K_NAV2_SWAP", "INI_NAV2_TUNING_MAN",
            "G6K_ADF1_SET", "G6K_ADF2_SET",
        },
        ["Transponder"] = new() { "G6K_SQUAWK_SET", "G6K_XPDR_MODE", "G6K_XPDR_IDENT" },
        ["Minimums"] = new() { "WT_MINIMUMS_MODE", "G6K_MINS_BARO_SET", "G6K_MINS_RADIO_SET" },
        ["Weather Radar"] = new()
        {
            "MSFSBA_G6K_RADAR_POWER_PILOT", "MSFSBA_G6K_RADAR_MODE_PILOT", "MSFSBA_G6K_RADAR_GAIN_PILOT",
            "G6K_RADAR_TILT_PILOT_SET", "MSFSBA_G6K_RADAR_AUTOTILT_PILOT",
            "MSFSBA_G6K_RADAR_POWER_COPILOT", "MSFSBA_G6K_RADAR_MODE_COPILOT", "MSFSBA_G6K_RADAR_GAIN_COPILOT",
            "G6K_RADAR_TILT_COPILOT_SET", "MSFSBA_G6K_RADAR_AUTOTILT_COPILOT",
        },
        ["Flight Control Panel"] = new() { "XMLVAR_SpeedIsManuallySet", "XMLVAR_AirSpeedIsInMach",
            "BUTTON_FCP_EDM_GUARD", "BUTTON_FCP_EDM", "XMLVAR_Autopilot_Altitude_Increment", "INI_ALT_KNOB_MODE" },
        ["First Officer's Tuning Panel"] = new() { "ROTARY_CTP_BARO_BIG_2", "XMLVAR_Baro2_ForcedToSTD" },

        // Main Panel
        ["Pilot Side Panels"] = new() { "TOGGLE_NOSE_STEER", "TOGGLE_STALL_PUSHER_1", "TOGGLE_STALL_PUSHER_2",
            "BUTTON_OXY_TEST_1", "BUTTON_OXY_MASK_TEST_1", "BUTTON_OXY_TEST_2", "BUTTON_OXY_MASK_TEST_2",
            "CHRONO_CHR_1", "CHRONO_MODE_1", "CHRONO_RST_1", "CHRONO_SEL_1",
            "CHRONO_CHR_2", "CHRONO_MODE_2", "CHRONO_RST_2", "CHRONO_SEL_2" },
        ["HUD"] = new() { "SWITCH_HUD", "ROTARY_HUD_CPT", "ROTARY_HUD_CPT_MODE", "ROTARY_CVS_CPT", "INI_HUD_COVER" },
        ["Standby Instrument"] = new() { "BUTTON_ISI_STD", "BUTTON_ISI_BRT_PLUS", "BUTTON_ISI_BRT_MINUS", "BUTTON_ISI_CAGE" },
        ["TAWS"] = new() { "SWITCH_TAWS_GS", "SWITCH_TAWS_FLAPS", "SWITCH_TAWS_TERRAIN" },
        ["Landing Gear"] = new() { "KNOB_AUTOBRAKE_SEL", "SWITCH_GEAR_DOWN_LOCK", "BUTTON_BTMS_RESET" },
        ["Yokes"] = new() { "MASTER_DISCO_003", "MASTER_DISCO_2", "INI_FPV_CAGE_SWITCH" },

        // Pedestal
        ["Engine Run"] = new() { "TOGGLE_RUN_ENG_1", "TOGGLE_RUN_ENG_2" },
        ["Flight Spoiler"] = new() { "INI_FSCL_UNLATCH" },
        ["RAT and Gear Release"] = new() { "GEAR_MANUAL_RELEASE_COVER", "RAT_MAN_DEPLOY" },
        ["Cockpit Lights"] = new() { "TOGGLE_LX_MASTER_INTEG", "TOGGLE_LX_PB", "SWITCH_DOME_LIGHT", "TOGGLE_LX_FOOT", "TOGGLE_LX_EYE_REF" },
        ["Parking Brake"] = new() { "INI_PARKING_BRAKE" },
        ["Reversion Switch Panel"] = new() { "KNOB_RSP_DISPLAYS_MODE", "KNOB_RSP_TUNE", "BUTTON_L_PFD_ADC",
            "BUTTON_L_PFD_IRS", "BUTTON_R_PFD_ADC", "BUTTON_R_PFD_IRS", "BUTTON_RSP_12" },
        ["Ground Lift Dump"] = new() { "INI_GLD_SWITCH_POS" },
        ["Trims"] = new() { "SWITCH_STAB_CH1", "SWITCH_STAB_CH2" },
        ["Thrust Levers"] = new() { "REV_THRUST_1", "REV_THRUST_2", "AT_DISCO_ENG_1", "AT_DISCO_ENG_2" },
        ["Crew Area"] = new() { "KNOB_DATA_UPLOAD" },
    };
}
