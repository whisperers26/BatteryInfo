# Known issues and open questions

Behaviour that is implemented from vendor code or open-source references but not yet seen on the
owner's hardware. Back to [AGENTS.md](../../AGENTS.md). Remove an entry once it is verified or fixed.

## Unverified on hardware

- **Razer**: nothing exchanged live; the dongle was unplugged during research. Non-elevated access
  relies on the device permissions Razer's driver package installs; without it the device shows
  "needs access".
- **Charging states**: not observed for Logitech, ROG, Betop or FreeClip; the mappings follow the
  vendor code and references.
- **Asleep/off replies**: seen live for Logitech (`0x8F` error 0x08 on a paired slot) and the ROG
  Azoth X (connection type 0xFF); the Logitech 0x09/0x04 codes other receivers may use are not.
- **ROG beyond the OMNI keyboard**: mice behind the OMNI, the wired Azoth X (report id 0), older
  own-dongle mice and the Cetra Open Wireless are tested with fakes only.
- **Logitech online read through the provider**: the PRO X2 SUPERSTRIKE was asleep during every
  provider run, so feature resolution, the name read and the 0x1004 decode have only run against the
  fake receiver (the same frames were read live during the protocol research).
- **Wired modes**: Logitech mouse on its cable (046D:C0A8), Azoth X on USB (0B05:1C24, report id 0),
  Betop wired pad (20BC:518C), ROG Cetra Open Wireless (0B05:1CAC).
- **SteelSeries**: the Nova 5X headset switched off (link byte `02`) and charging (byte 5 `01`) come
  from HeadsetControl only; the Arctis Nova 5 (1038:2232) is untested. The Nova Pro Omni was verified while connected
  and discharging. Cable power and offline handling have been tested with fakes only.
- **Betop**: charging (byte 4 low nibble 1) comes from BetopGame's UI code only; sibling models other
  than the KP70C2 are untested.
- **Apple**: only the owner's AirPods 4 (ANC) are tested, in their case on its charger and worn with music, for
  10 minutes. Not yet seen:
  - an address change while worn, and the pods taking turns broadcasting;
  - a connect while the app runs, which the "new at connect" rule depends on;
  - a same-model pair nearby;
  - any other model, and the one-battery layout (AirPods Max, Beats), which rests on published captures.

- **Samsung**: the Galaxy Buds On (SM-U600) reported one Windows level while connected.
  Separate bud and case levels, charging and the refresh interval remain unknown.
- **Sony**: only the owner's WF-1000XM6 (firmware 2.0.5) over LE Audio is tested. Not yet seen:
  - another pair or model, where the left/right rule (`{995EF0B0-7EB3-4A8B-B9CE-068BB3F4AF69} 4` = 1 on the left
    bud) may not hold; without ranks 1 and 0 the app shows one value, the lower bud;
  - headphones over LE Audio (one LE node, shown as a headset), and Sony earbuds paired over classic Bluetooth only,
    which are not shown at all;
  - how often Windows refreshes the level while the buds stay connected (it did on every reconnect).

- **Tray app**: a physical click on the Windows 11 tray icon (tests sent the icon's callback message),
  refresh after a real sleep/resume, a taskbar theme change while running, and taskbars on the left,
  top or right (placement is unit-tested only).
- **Tray app beside an elevated copy**: while a copy runs as administrator, starting the app normally
  exits without showing that copy's flyout, because the elevated copy's objects refuse to be signalled
  by a non-elevated launch. Tested on objects given an elevated token's access rules, not on a real
  elevated copy.
- **Sandbox warning**: the final-path check was run by hand on a sandboxed install (it resolves into the
  Claude package's LocalCache) and is unit-tested; its alert card has not been seen yet.
- **Popups and alert cards** (the app's own windows, which replaced Windows toasts and tray balloons): seen in
  `--demo` on the owner's PC on 2026-12-16 (dark and light theme, taskbar at the bottom of the 3840x2160 primary):
  the low-battery card at start in the tray corner, gone after Windows' 5 s; one injected Caps Lock press showing the
  status popup within 0.4 s; six presses 120 ms apart ending on the last state ("Caps Lock off"); the popup gone
  2.5 s later; the foreground window unchanged throughout. Not seen yet:
  - the DPI popup with its second line (the mouse name), the update-ready and sandbox cards, two or three cards
    stacked, hovering a card (pauses it) and clicking it (opens the flyout); the hover and stack timing are
    unit-tested only;
  - the notification sound on an alert from the installed app (the demo never plays one);
  - the status popup with an auto-hiding taskbar sliding in or out. The popup keeps clear of the part of a bottom
    taskbar that is on screen (its window rectangle, Shell_TrayWnd or Shell_SecondaryTrayWnd, cut to the monitor)
    and looks again every 50 ms while it shows. Seen on 2026-12-16 with the owner's taskbar hidden only: the
    primary taskbar window at (0,2158)-(3840,2254) left a 2 px strip, the demo popup's window went to
    (1728,1982)-(2112,2134), its bottom 24 px (12 DIP) above the strip and the card inside it 24 DIP above it; the
    computed limit on the second monitor was 1438 (its strip). Not seen: the popup rising while the taskbar slides in and dropping when it
    hides (unit-tested on measured rectangles only), a taskbar on another edge, and how the Windows volume flyout
    handles an auto-hiding taskbar;
  - monitors stacked one above the other: the status popup tells a taskbar apart by its rectangle only (wider than
    tall, reaching the monitor's bottom edge), so an auto-hiding taskbar on the top edge of the lower monitor, hidden
    and pushed up into the upper one, counts as the upper monitor's bottom taskbar there and lifts the popup by about
    a taskbar's height. The owner's monitors are side by side. Telling them apart needs each taskbar's edge and
    monitor (for example `ABM_GETAUTOHIDEBAREX` per monitor and edge);
  - the second monitor (2560x1440, left of the primary), a taskbar on the left, top or right, and monitors with
    different scales, where placement is unit-tested only;
  - full-screen games (exclusive full screen may hide topmost windows), Remote Desktop, the lock screen and an
    elevated window in front;
  - Do not disturb and Focus are not honoured: alerts show and sound anyway, and are not kept in Notification
    Center, so one missed while away is gone.
- **Bluetooth mic popups**: Windows Core Audio identified the Galaxy Buds On as an idle Bluetooth
  headset. The two silent popups were checked with simulated changes, including a longer title replacing
  a shorter one. Start and stop during a real call, classic Bluetooth headsets and multiple simultaneous
  captures are unverified live. A capture shorter than the 500 ms polling interval may pass unseen.
  Only endpoints Windows labels as Bluetooth headsets are monitored. A mute button can leave capture active.
- **Logitech DPI popups**: the DPI events were captured live from the PRO X2 SUPERSTRIKE on its receiver
  (docs/protocols/logitech.md §12), and on 2026-12-16 six presses went through `batteryinfo watch --trace` (software
  id 9): the first press ran the lookup (getFeature 0x2202, FEATURE_SET confirm, name 'PRO X2 SUPERSTRIKE') and every
  press printed the right DPI (1600, 800, 1200, repeating). The popup itself has not been seen with the mouse yet. Not seen at all: the mouse on its cable (046D:C0A8, index 0xFF),
  other Logitech mice, mice with only ADJUSTABLE_DPI (0x2201, not read: they show nothing), the meaning of the event's
  last byte r5 (probably lift-off distance), a Y of 0 (taken as one DPI for both axes), and whether the events still
  come while G HUB runs. Holding the HID++ collections open all the time has not been tried beside G HUB or
  logi_lamparray_service either. The watcher's lookup and a battery poll are not serialised (separate channels, no
  shared lock), so they can both have a request outstanding on the receiver; that overlap has never been seen on
  the device, and could show as BUSY, a failed lookup (retried 30 s later) or a provider ping timing out.
  - The mouse announces its DPI each time it wakes from sleep (logitech.md §12); that event is skipped when it comes
    within 3 s of the wake and repeats the last DPI. Unit-tested only: the raw frames of a wake were not captured, and
    whether the popup stays away on a real wake is still to be seen. A press that lands on the same DPI within 3 s
    of a wake (a mouse with one DPI level) is skipped too.
- **Updating with publish.ps1**: the running tray app closing on its exit event and removing its icon.
  The event is unit-tested and the script was run against a stand-in process, not the real tray app.

## Open questions

- Does polling every 2 minutes delay the Azoth X's idle sleep? The interval is a setting.
- FreeClip: the SPP channel is exclusive per PC; while another app holds it, the HFP value is shown,
  which can overstate by about 5 points. Whether TLV 1 is min(L, R) or the right bud is unknown.
- FreeClip low-battery alert: once an earbud has alerted over SPP, the HFP value does not alert until
  SPP shows that bud charging or above the alert level + 5. If the buds are recharged in the case
  unseen and another app holds SPP for the whole next discharge, that discharge gets no alert. HFP
  cannot re-arm the bud's alert while it is unknown which bud the HFP value follows.
- FreeClip charging flags (TLV 3) have never been non-zero live, and only the FreeClip 2 is tested;
  other FreeBuds models may use another RFCOMM channel.
- Razer: which user-mode HID collection, if any, carries the dongle's battery-change notifications.
- AirPods 4: AndroPods reports that firmware 8B39 sends no Proximity Pairing frames at all. The owner's pair
  does (firmware unknown). A pair that sends none stays at "Waiting for its Bluetooth battery broadcast", unless
  a pair of the same model is in range at -80 dBm or better: its levels are then shown.
- AirPods: whether the broadcast levels keep updating over hours with a non-Apple host. The owner's pair went from
  90 to 80 while worn for 9 minutes; the MagicPods author says status stops updating on Windows.
- AirPods: a same-model pair nearby can be followed instead of the owner's when it appeared at the connect, has
  the same levels, or (with neither) is the strongest at -80 dBm or better, which is the only rule when the app
  starts with the AirPods already connected. Nothing short of Apple's identity key (AAP only) can rule that out.
  Addresses heard when the scan starts never count as new at the connect, but after 10 minutes without a frame
  of that model (for example after sleep) every address in range is new again. The `07 0F 00` frame and
  the `07 19 07` frame from the identity address at connect may carry a usable link; their layouts are unknown.
- Sony: the case level and charging state need Sony's own protocol (MDR, RFCOMM or Sony GATT), which is not
  used: the classic link is down under LE Audio and the protocol's other commands change settings.
- AirPods: whether Windows ever gets a level over hands-free (`AT+IPHONEACCEV`). It had none for the owner's
  connected AirPods 4; if it ever does, it is shown while no broadcast is fresh.
