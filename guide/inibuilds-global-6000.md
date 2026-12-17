---
title: "iniBuilds Global 6000"
---

<div class="guide-part" markdown="1">

Chapter 3 of 3 in [Part 8: Aircraft Guides](index.md#part-7-aircraft-guides) of the MSFS Blind Assist user guide.

</div>

<nav class="chapter-toc" aria-labelledby="in-this-chapter" markdown="1">

<p id="in-this-chapter"><strong>In this chapter:</strong></p>

- [Before You Fly](#g6k-before)
- [How the Panels Are Organised](#g6k-panels)
- [The Tuning Panels](#g6k-tuning)
- [What You Will Hear](#g6k-announcements)
- [The Autopilot Window](#g6k-autopilot)
- [The EFB](#g6k-efb)
- [The FMS](#g6k-fms)
- [The EMS](#g6k-ems)
- [Hotkeys](#g6k-hotkeys)
- [What Does Not Work Yet](#g6k-gaps)

</nav>

This chapter covers the iniBuilds Global 6000 business jet for Microsoft Flight Simulator 2024. Pick **iniBuilds Global 6000** from the Aircraft menu. Its support is new and comes in stages: you have every cockpit switch, the radios, transponder, minimums and weather radar, background announcements, an autopilot window, the aircraft's EFB, the FMS and the EMS. The other displays come in a later stage; see [What Does Not Work Yet](#g6k-gaps). The complete key list is in the [Hotkey Reference](hotkey-reference.md#hk-global6000).

## Before You Fly {#g6k-before}

The Global needs the **MobiFlight WASM module** in your Community folder: BA operates every switch through it. Without it, a control you change says *"Cannot reach the aircraft: the MobiFlight WASM module is needed for the Global."* See [What You Need](getting-started.md#gs-requirements) for where to get it.

The Global has no First Officer yet, so Output Shift+C says *"No checklist for this aircraft."*

## How the Panels Are Organised {#g6k-panels}

Press Ctrl+1 for the Sections list and Ctrl+2 for the Panels list. The Global has four sections, and their panels are in the order the aircraft's Normal Procedures visit them: work down the list and you follow the flows.

- **Overhead**: Fire Protection, Hydraulics, Electrical, Exterior Lights, APU, Cabin Systems, Aural Warning, Fuel, Engine, Temperature, Bleed and Air Conditioning, Anti-Ice, Pressurization, Windshield Heat, Passenger Signs and Emergency Lights, Standby Compass, Reading Lights, Oxygen, Recorders.
- **Glareshield**: Captain's Tuning Panel, Radios, Transponder, Minimums, Weather Radar, Flight Control Panel, First Officer's Tuning Panel. The four in the middle are described in [The Tuning Panels](#g6k-tuning).
- **Main Panel**: Pilot Side Panels, HUD, Standby Instrument, TAWS, Landing Gear, Yokes.
- **Pedestal**: Engine Run, Flight Spoiler, RAT and Gear Release, Cockpit Lights, Parking Brake, Reversion Switch Panel, Ground Lift Dump, Trims, Thrust Levers, Crew Area.

Within a panel, the controls are in flow order too, and a guard always comes directly before the switch it covers: open the guard, then set the switch.

Some things to know about the controls:

- **Push-buttons say "pressed".** A button with no state you can read, such as a test button, says *"Voice Recorder Test pressed"*. BA holds it for you: a quarter of a second for an ordinary button, two seconds for the voice recorder and oxygen tests.
- **Spring-loaded switches come back by themselves.** The manual pressurization and pack temperature switches spring back to their middle position about a second after you move them, as on the aircraft.
- **The APU start.** Set the APU knob to Start and leave it: the aircraft returns it to Run by itself once the start begins. Do not set it back to Run yourself during the start, or the start stops.
- **The RAT.** RAT Release deploys the ram air turbine, which stays out until you retract it from the aircraft's EFB.

## The Tuning Panels {#g6k-tuning}

The Radios, Transponder, Minimums and Weather Radar panels in the Glareshield section set what the aircraft's tuning panels set. A field you type in shows its current value when you tab to it; type the new value over it and press Enter. BA then reads the value back from the aircraft once, for example *"VHF 1 Standby: 121.500"*, so you know the aircraft took it. If you type the value already set, BA says it straight away. If the aircraft does not take the value, for example because the radios have no power, BA says the value the aircraft still has after about three seconds, or *"no answer from the aircraft"*. If the value is not allowed, BA says why, for example *"NAV frequency must be 108.00 to 117.95."*, and nothing is changed. You can type a decimal point or a decimal comma.

- **Radios**: for VHF 1 and 2, the active frequency (read only), the standby frequency (118.000 to 136.975) and a Swap button, which reads back the new active frequency. NAV 1 and 2 are the same (108.00 to 117.95), each with a **NAV Tuning** choice: on **Auto** the FMS tunes that radio itself, and its changes are not announced; on **Manual** they are. Swapping a NAV radio puts it on Manual, as on the aircraft, and BA says so. Then ADF 1 and 2 (190.0 to 1799.5 kilohertz).
- **Transponder**: the squawk (four digits, each 0 to 7), the **Transponder Mode** and **Ident**, which says *"Ident pressed"*. The mode choices are the tuning panel's own: **Standby**, **On** (altitude reporting with no traffic alerts), **TA Only**, **TA/RA** and **Auto**. A mode changed in the cockpit is announced.
- **Minimums**: **Minimums Mode** (Off, Baro or Radio), **Baro Minimums** (10 to 18,000 feet, in steps of 10) and **Radio Minimums** (5 to 999 feet). Both pilots share them.
- **Weather Radar**: for the captain, then the first officer: **Radar Power** (Standby, On or Test), **Radar Mode** (WX, WX and TURB, TURB or MAP), **Radar Gain** (-3 to +3, with Normal in the middle), **Radar Tilt** (type -15 to +15 degrees, minus for down, in half degrees) and **Radar Auto Tilt**. Turning a radar on turns that side's auto tilt on, as the aircraft does.

A frequency set from outside BA, for example by SayIntentions or vPilot, is announced once.

<div class="callout note" role="note" markdown="1">

**Note:** The transponder mode and the Weather Radar panel work through the same connection that reads the warning and caution messages, so their changes reach the aircraft, and the cockpit's reach BA, while that connection is up, within about a second. When that connection is down, the radar settings and the traffic modes say *"Not available: BA has no connection to the aircraft's displays."* and nothing is changed; Standby and On still work.

</div>

## What You Will Hear {#g6k-announcements}

When a switch changes in the cockpit, whether you clicked it in the simulator or the aircraft moved it, BA says its name and new position: *"Beacon: Red"*. A change you make in BA's own panels is not repeated, because your screen reader has already read it.

The autopilot is announced as it changes: the autopilot itself (*"Autopilot: Engaged"*), the flight director, each lateral and vertical mode (*"Heading Mode: On"*), half bank, the side the autopilot is coupled to, and VNAV.

When a system test runs from either EMS, BA says *"Fire test running"* as it starts and *"Fire test ended"* as it ends; the same for the stall, aural warning, lamp and RAT tests. The Monitor Manager row **EMS tests** silences both.

When many switches change at once, for example when you set a panel state from the aircraft's EFB, you hear the first five, then a pause, then one line with the total: *"34 cockpit switches changed"*.

Use [The Monitor Manager](core-concepts.md#monitor-manager), Output Ctrl+M, to silence any of these. A switch you silence is not counted in the total either.

### Warning and Caution Messages {#g6k-cas}

When a message appears on the aircraft's crew alerting display, BA reads it with its level: *"Caution: R HYD SOV FAIL"*, *"Warning: R ENG FIRE"*, *"Advisory: SPLRS STAB BIT"* or *"Status: L ENG SHUTDOWN"*. You hear it within about a second of the chime. A warning interrupts whatever BA is saying, and a second warning posting with it follows straight after; the other messages wait their turn. Nothing is said when a message clears.

The messages already showing when BA connects, or when you load the aircraft, are not read out; you will find them in the messages window. A message that goes away and comes back within a few seconds is not repeated.

When many messages appear together, for example as an engine shuts down, you hear the first three, then one line with the rest: *"5 more messages"*. A warning is always read, even in the middle of these.

Press **Output Alt+E** for the messages window, titled **Global 6000 CAS messages**. It lists every current message under **Warnings**, **Cautions**, **Advisories** and **Status**, each with a count, and updates while it is open. Read it with the arrow keys; Escape closes it.

The last four rows of the Monitor Manager, Output Ctrl+M, silence the messages by level: **CAS warnings**, **CAS cautions**, **CAS advisories** and **CAS status messages**. A silenced message still shows in the messages window, and is not counted in *"more messages"*.

<div class="callout note" role="note" markdown="1">

**Note:** The words come from the aircraft's own name for each message, so a few read a little differently from the screen: where the display shows an arrow for a side, BA says *"L"* or *"R"*.

</div>

## The Autopilot Window {#g6k-autopilot}

Press Input Ctrl+P. The window opens on the lateral modes. From the top:

- **Lateral modes**: the lateral modes engaged now, such as *"Heading"* or *"Approach"*, or *"None"*.
- **Vertical modes**: the same for altitude hold, flight level change, vertical speed, glideslope and VNAV.
- **Autothrottle**: the aircraft does not publish whether the autothrottle is engaged, so this says so.
- **The four targets**: heading, speed, altitude and vertical speed, each followed by a **Set** button that opens the same dialog as Input Ctrl+H, Ctrl+S, Ctrl+A or Ctrl+V.

Then come the flight control panel buttons, in the panel's own left-to-right order, followed by the thrust lever buttons: Autothrottle, Autothrottle Disconnect and Go-Around. A button whose state BA can read shows it, for example *"Heading: On"* or *"Coupled Side: Captain"*. The Yaw Damper, the Autothrottle, the Heading Sync and the push-buttons cannot be read, so they say *"pressed"*.

<div class="callout note" role="note" markdown="1">

**Note:** Turning the yaw damper off also disconnects the autopilot, as on the real aircraft.

</div>

The altitude you type is rounded to the nearest 100 feet. Escape closes the window.

## The EFB {#g6k-efb}

**Input Shift+T** opens the Captain's EFB and **Input Ctrl+Shift+T** the First Officer's, in windows titled **Global 6000 EFB, Captain** and **Global 6000 EFB, First Officer**. They work like the other EFB windows described in [Aircraft EFBs](planning-your-flight.md#aircraft-efb): browse mode to read, Enter to press, F5 to re-read. Nothing needs installing in your Community folder.

The window shows whichever page is open on the EFB and announces the page as it changes: Dashboard, Flight Ops, Ground Ops, SysView, Throttle Calibration, Settings or Charts. Move between them with the dashboard's own buttons, and with **Back** and **Menu** at the top of every page. Every page ends with the same group, under the heading **EFB controls**: brightness, EFB Power, Turnaround, Adjust EFB mount, Settings, time acceleration and the **Panel States** buttons (Cold and Dark, Ready for Takeoff, On APU, On GPU).

What you will find:

- **Ground Ops, Ground Services**: the doors, the GPUs, the batteries, the covers, the chocks and the RAT. Each button says its state, for example *"AC GPU: off"*, and when you press it BA says the new state. The pushback buttons are named *"Pushback left"*, *"Pushback stop"*, *"Pushback right"* and *"Pushback straight back"*.
- **Ground Ops, Weight & Balance**: one edit field for each planned value, named with its row and its maximum, for example *"Fuel planned (max 20456 kg)"*. Type the value and press Enter. The loaded values beside them are read as plain lines, such as *"Fuel loaded: 6133 kg"*, because the EFB does not let you type in them. Then **Load Aircraft** loads what you planned.
- **Ground Ops, Maintenance**: each card is a heading with its status, for example *"Engine Oil: Normal"*, followed by its readings and its buttons.
- **SysView**: the fuel system page as text: the tank quantities, the transfer and crossfeed selections, the pumps and valves by name, and each engine's fuel flow.
- **Settings**: the switches are check boxes and the choices are drop-down lists you can change.

When you press a Panel State, the EFB asks you to confirm. BA reads the question out, and the **Cancel** and **Confirm** buttons come first on the page. The switches the preset moves are then summed up as described in [What You Will Hear](#g6k-announcements).

<div class="callout note" role="note" markdown="1">

**Note:** SysView shows whether a pump runs or a valve is open only by colour, so BA cannot tell you yet. The other SysView pages (electrical, pneumatic and hydraulic) are read as plain text for now.

</div>

## The FMS {#g6k-fms}

**Input Shift+M** opens the **Global FMS** window. It reads the FMS on the pedestal display, the one between the seats, and works like the FlyByWire A380's MFD window: a list of lines to arrow through, a scratchpad to type in, and buttons for the keypad's keys. F5 re-reads the page. Your presses act on the keypad of the seat the pedestal display follows, which is the Captain's unless you have changed it.

### Installing the Display Reader {#g6k-fms-install}

The Global's displays cannot be read from outside, so BA adds a small display reader to your Community folder, named **zzz-msfsba-g6000-du-bridge**. The first time you press Input Shift+M, BA asks whether to install it. Answer **Yes**, then restart the simulator once; after that, Input Shift+M opens the window straight away. BA asks again, saying *"The Global or BA has been updated"*, only when a new version of BA brings a new reader or an iniBuilds update changes the page that starts the Global's displays. Answer **Yes** and restart the simulator once more.

Until the simulator has loaded the reader, the window says what it is waiting for: *"Restart the simulator to finish installing BA's display reader."* If the pedestal display shows a map instead of the FMS, the window says so and offers a **Show FMS** button.

<div class="callout note" role="note" markdown="1">

**Note:** The display reader replaces the page that starts the Global's displays with the aircraft's own page plus one line of BA's, and BA rebuilds it from your installed aircraft each time you press Input Shift+M, so an aircraft update needs only that one restart. If the displays ever stay blank or behave strangely, delete the **zzz-msfsba-g6000-du-bridge** folder from your Community folder and restart the simulator: the aircraft works as before, without the FMS window, and Input Shift+M offers to install the reader again.

</div>

### Reading a Page {#g6k-fms-reading}

From the top, the window has a status line, the **Go to FMS page** list, the **FMS display**, the **Scratchpad input** and the keypad buttons. Choose a page in Go to FMS page to go to it. When the page changes, BA says its name and the display goes back to its first line.

The display has one line per item, in the order the pedestal display shows them, each saying what it is:

- An edit field: *"ORIG: CYUL, edit"*, or *"Leg 8 via: empty, edit"*.
- A choice: *"RWY CONDITION: DRY, combo box, collapsed"*. The first two lines of every page are the choices **Page** (INIT, FPLN SETUP, VNAV-THRST, WT & BAL, DEP PERF, ARR PERF and the others) and **Plan** (ACT or SEC).
- A button: *"ACTIVATE SEC, button"*. A control the FMS does not take now ends with *"dimmed"*.
- Plain text, such as a value the FMS does not let you change: *"DEST2: empty"*.

A page with several sheets says *"Page 1 of 3"*. The page ends with **Page keys** and the buttons along the bottom of the display (INIT, IDX, MSG and so on).

When a pop-up opens, such as the INDEX list or FPLN UPLINK, the display shows only the pop-up, as the cockpit does, and the cursor goes to its first line, its title. Its **Close** button, or **Escape**, closes it; INDEX has no Close button, and Escape presses IDX to close it. When it closes, the page comes back with the cursor on the line you were on.

### Pressing, Choosing and Entering {#g6k-fms-entering}

- **Enter on a button** presses it.
- **Enter on a choice** expands it: its options follow as lines, such as *"DRY, option, selected"* and *"WET, option"*, and the cursor goes to the selected one. Enter on an option chooses it and collapses the list; **Escape** collapses it without choosing.
- **To enter a value**, type it in the scratchpad (**Alt+S** takes you there), go back to the display, move to the field and press **Enter**. BA says what you entered, types it on the FMS keypad and presses the field, as you would in the cockpit. Enter in the scratchpad itself sends the text to the line selected in the display. A choice takes a typed value too, such as WET. Enter on a field with the scratchpad empty copies the field's value into the scratchpad and takes you there, so you can change it and press Enter to send it back.
- If the FMS refuses an entry, you hear its message, for example *"INVALID ENTRY"* or *"NOT IN DATA BASE"*, and the field keeps its old value.
- **Delete** clears the selected field: BA arms the FMS's delete key and presses the field. **Backspace** is CLR: it empties the scratchpad first, then clears the field. **Escape** in the scratchpad empties it; with the scratchpad already empty, it closes an open pop-up.

### The Keypad Keys {#g6k-fms-keys}

The buttons below the scratchpad, with their keys, work from anywhere in the window:

- **Alt+E**: EXEC. **Alt+C**: CNCL.
- **Alt+D**: DIR. **Alt+A**: DEP/ARR. **Alt+R**: ROUTE. **Alt+F**: FMS. **Alt+M**: MSG. **Alt+I**: IDX.
- **Page Down** and **Page Up**, or **Ctrl+Down** and **Ctrl+Up**: the next and previous page of a page with several, such as *"Page 1 of 2"*. BA presses the page-turn button beside the page number, which goes round in a circle, so Page Down on the last page goes back to the first. On a page with only one, they press NEXT and PREV on the keypad.
- **Alt+S**: the scratchpad. **F5**: re-read the page.

### Loading a Flight Plan from SimBrief {#g6k-fms-simbrief}

Plan the flight on SimBrief first. Then, in the FMS window:

1. Choose **FPLN SETUP** in Go to FMS page.
2. Press **FPLN UPLINK**. A pop-up opens with two buttons: **MSFS EFB**, which pulls the route staged on the simulator's own tablet, and **SIMBRIEF**, which pulls your latest SimBrief flight plan.
3. Press **SIMBRIEF**. You hear *"FMS message: DL FPLN LOADED"*. The flight plan goes into the **secondary** plan, not the active one.
4. To check it, choose **SEC** in the Plan choice. The page then reads the origin, destination, cruise level and alternate, and the route one leg at a time: *"Leg 1 via: DIRECT"*, *"Leg 1 to: RORMA"*, and so on, with the arrival as for example *"Leg 7 via: OTNIK.BOXUM7"*. A long route has two pages; Page Down shows the rest.
5. Press **ACTIVATE SEC**, at the bottom of the page. You hear *"Flight plan modified, EXEC to confirm"*.
6. Press **Alt+E** (EXEC). The plan becomes the active one, and the Plan choice says ACT.

### Typing a Route by Hand {#g6k-fms-route}

1. On **FPLN SETUP**, enter the departure airport in **ORIG**, the destination in **DEST** and your cruise level in **CRZ ALT**, each through the scratchpad as described above.
2. The route lines below, **Leg 1 via** and **Leg 1 to**, become edit fields once the plan has an origin. Type an airway in the via field and the fix where you leave it in the to field, or leave via empty and type a fix to fly direct to it. After the last leg there is always an empty pair, such as **Leg 8 via** and **Leg 8 to**, for the next one.
3. Choose departure and arrival procedures with **Alt+A** (DEP/ARR), described below.
4. Press **Alt+E** (EXEC).

### Departures, Arrivals and Takeoff Data {#g6k-fms-dep-arr}

**Alt+A** (DEP/ARR) opens the **DEPARTURES** pop-up for the active plan's origin, over the **DEP PERF** page. It lists the runways, then the departures, then the transitions, each as a button; the chosen ones say so, for example *"RW13, selected"*. **ARRIVALS** switches to the destination's arrivals, and **Close** closes the pop-up.

**DEP PERF**, the takeoff data page, has edit fields for the airfield (OAT, wind, QNH, runway length and the others) and choices you expand with Enter: **RWY CONDITION** (DRY or WET), **SLATS/FLAPS**, **THRUST REV**, **ENG BLEED**, **OVERSPEED**, **APU** and **THRUST MODE** (NORM or FLEX). Then come V1, VR, V2, the takeoff weight and VFTO.

### What You Hear Without the Window {#g6k-fms-announcements}

With the window closed, BA still says what the FMS tells you:

- *"Flight plan modified, EXEC to confirm"* when a change waits for EXEC.
- *"FMS message: "* and the message, when a new one appears, for example *"FMS message: CHECK SPEEDS"*.
- The scratchpad's reply to an entry, such as *"INVALID ENTRY"*. While the window is open, the window says it instead.

## The EMS {#g6k-ems}

The EMS is the electrical management system: the two small screens with keys beside the pilots' knees, which show the circuit breakers and run the system tests. BA reads the Captain's EMS. Press **Input Ctrl+Shift+F** for the **Global windows** list, arrow to **EMS** and press Enter. The EMS window uses the same display reader as the FMS, so if you have never opened the FMS window, it first offers to install it, as described in [Installing the Display Reader](#g6k-fms-install). If you hear *"Global EMS not available"*, part of BA's own installation is missing: the FMS window still works, and reinstalling BA brings the EMS back.

### Reading the EMS {#g6k-ems-reading}

The window shows the EMS screen one row per line, in the screen's own words: *"FIRE TEST: OFF"*, or for a circuit breaker its name, bus and panel and whether it is in: *"FIREX CH A, DC EMER, DCPC: IN"*. A row the EMS has selected ends with *", selected"*. A page with more than one sheet ends with a line such as *"Page 1 of 2"*. When the EMS has no power you hear *"EMS off"*, and while it starts up, *"EMS starting"*.

The six mode keys are buttons in the window and keys anywhere in it:

- **Alt+S**: STAT, the circuit breakers that are out (*"NO CIRCUIT BREAKERS OUT"* when there are none).
- **Alt+Y**: SYS, the breakers by system. **Alt+B**: BUS, the breakers by electrical bus. Both open a list of systems or buses; press Enter on one to open its page.
- **Alt+C**: CNTL, switch control (slat and flap reset, stall warning advance, foot warmers and others).
- **Alt+T**: TEST, the system tests.
- **Alt+E**: EMER, bus isolation control.
- **Page Up** and **Page Down**: the previous and next sheet.
- **F5** reads the screen again, and **Escape** closes the window.

When a key changes the page, BA says the new page's title and sheet, for example *"TEST CONTROL, Page 1 of 2"*.

### Pressing a Row {#g6k-ems-rows}

Each row has a key on its left and one on its right. **Enter** presses the left key, which selects the row, or clears it when it is already selected. **Shift+Enter** presses the right key, which acts on the selected row: it runs a test, pulls or resets a circuit breaker, or switches a control. After either, BA says the row's new state, such as *"FIRE TEST: TEST, selected"*.

To run the **fire test**: press **Alt+T**. The EMS selects FIRE TEST by itself, so press **Shift+Enter** on it. You hear *"Fire test running"*, the fire bells sound, and about 15 seconds later *"Fire test ended"*. For any other test, arrow to it, press Enter to select it, then Shift+Enter. The RAT test is on the second sheet: press Page Down. The stall test works only on the ground.

## Hotkeys {#g6k-hotkeys}

The Global uses the general hotkeys, with these:

- **Input Shift+A**: autopilot on or off.
- **Input Shift+P**: approach mode.
- **Input Ctrl+J**: the autothrottle, through the thrust lever button.
- **Input Shift+T** and **Input Ctrl+Shift+T**: the Captain's and the First Officer's EFB.
- **Input Shift+M**: the FMS window; its own keys are in [The Keypad Keys](#g6k-fms-keys).
- **Input Ctrl+Shift+F**: the Global windows list, with the FMS and the [EMS](#g6k-ems).
- **Output Shift+H, Shift+S, Shift+A**: the selected heading, speed and altitude.
- **Output Alt+E**: the warning and caution messages window.

## What Does Not Work Yet {#g6k-gaps}

These are still being built:

- **The other displays**: the PFD, the synoptic pages, the engine display and the First Officer's EMS. The warning and caution messages are read already; see [Warning and Caution Messages](#g6k-cas).
- **The audio panels and the tuning panel menus.** The radios, the transponder, the minimums and the weather radar are in [The Tuning Panels](#g6k-tuning).
- **The armed autopilot modes and the autothrottle mode.** The aircraft shows a glideslope that is armed and one that is captured the same way, so BA calls it *"Glideslope Armed or Captured"*.

Not working yet: the **ELT** switch, which is left out of the panels.

<nav class="guide-nav" aria-label="Guide chapters" markdown="1">

- [Previous chapter: Boeing Aircraft and the MD-11](boeing-aircraft-and-the-md-11.md)
- [Next chapter: General Flying Concepts](general-flying-concepts.md)
- [Guide contents](index.md)

</nav>
