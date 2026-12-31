# BatteryInfo

A personal Windows 11 tray app that shows the battery level of every connected peripheral
(Razer, Logitech, ROG, HUAWEI FreeClip 2, Betop/Beitong controllers, SteelSeries headsets, Apple AirPods and Beats, Samsung Galaxy Buds On, Sony WF-1000XM6)
in one flyout.

It talks to each device the way the vendor's own software does, so Synapse, G HUB, Armoury Crate,
BetopGame and SteelSeries GG do not need to be running. It only ever sends read commands, and to AirPods, Galaxy Buds On and Sony earbuds nothing
at all: see [docs/protocols](docs/protocols/README.md).

## Supported devices

| Vendor | Devices | Read through |
|---|---|---|
| Logitech | LIGHTSPEED and Unifying receivers and their HID++ devices, e.g. PRO X2 SUPERSTRIKE; also a mouse on its own cable | HID++ battery features 0x1004, 0x1000, 0x1001, 0x1F20 |
| ROG | OMNI receivers and the keyboards/mice paired to them, e.g. Azoth X; Azoth X on USB; Cetra Open Wireless earbuds (left/right/case) | ROG vendor reports `12 01` / `12 07`, Cetra `0xCC` |
| HUAWEI | FreeBuds/FreeClip earbuds over Bluetooth, e.g. FreeClip 2 (left/right/case) | HUAWEI serial protocol over RFCOMM; Windows' own (approximate) value as a fallback |
| Betop (Beitong) | 2.4 GHz controllers with plain-byte dongles, e.g. KP70C2 (also KP20/KP40/KP50/KP70 variants, untested) | Betop vendor report `02 15` |
| Razer | Basilisk V3 Pro 35K on its HyperSpeed dongle or cable (not yet tested on hardware) | Razer 90-byte feature report `07/80`, `07/84` |
| SteelSeries | Arctis Nova Pro Omni through its USB-1 GameHub, Nova 5X and Nova 5 (untested) through their wireless base stations | Headset battery from status report `01 B0` (Omni) or `00 B0` (5 series) |
| Apple | AirPods (1st generation to AirPods 5), AirPods Pro 1-3, AirPods Max and Beats earbuds and headphones paired with the PC (tested with AirPods 4 ANC) | the battery broadcast AirPods send to nearby Apple devices, only listened to, in 10 % steps |
| Samsung | Galaxy Buds On (SM-U600) connected over Bluetooth LE | one battery percentage from Windows, with no separate bud or case levels |
| Sony | WF-1000XM6 earbuds connected over LE Audio (left/right; no case) | each earbud's standard Bluetooth battery level, as Windows already keeps it; nothing is sent |

## Install and run

Download `BatteryInfoApp-win-Setup.exe` from the latest
[release](https://github.com/whisperers26/BatteryInfo/releases/latest) and run it. It installs BatteryInfo for
your user only (no admin rights), installs the .NET 10 Desktop Runtime if it is missing, and starts the app
in the tray. The installer is not code-signed, so Windows SmartScreen may ask you to confirm the first time
(**More info**, then **Run anyway**). Turn on **Start with Windows** in the flyout (or the tray menu) to
launch it at sign-in. Uninstall it from Windows Settings > Apps.

Run the installer from Explorer or your browser. An app that sandboxes what it starts (such as the Claude desktop
app's terminal) would install BatteryInfo only inside its sandbox, where Windows cannot see it: the Start menu
shortcut then has no icon and does not start it. BatteryInfo shows a warning when it finds itself installed that way.

### Building it yourself

```
powershell -File scripts/publish.ps1 -Start
```

This publishes a local build to `%LOCALAPPDATA%\Programs\BatteryInfo` and starts it, closing a running copy
of that build first. A local build does not update itself.

## Using the tray app

- Click the battery icon in the tray for the flyout; right-click it for Refresh, Start with Windows and Exit.
  Hovering shows every device's level in the tooltip.
- Only connected devices are listed: one that is asleep, switched off or unplugged disappears until it connects
  again (a device Windows will not let the app read stays, with the reason). Each row shows the level and
  whether the device is charging. Earbuds show left, right and case. Click a row for its last 7 days.
- Drag a row up or down to reorder the devices. The order is remembered, including for devices that are
  disconnected: one that comes back takes its old place.
- A level marked ≈ is approximate. "Estimated" means the device reports only a voltage or a coarse level.
  "Approx. from Windows" means the earbuds' own value could not be read (the HUAWEI battery channel is held by
  another app, or no AirPods broadcast is fresh), so Windows' value is shown, which can be about 5 points high;
  their 7-day chart shows only the left, right and case values, so it has a gap for that time.
- The gear button next to refresh opens the settings; they fold away again whenever the flyout closes. They set
  the low-battery alert level (10-30 %) and turn the alerts on or off. An alert fires once per discharge, when a
  device that is not charging reaches the level (see Notifications below). **Show first device's level in
  tray** fills the tray battery to the level of the first device in the list that has a live value (with a bolt
  while it charges, and red at or below the alert level while it does not); off (the default), the tray battery
  is always full. For earbuds that is the lower earbud: the case counts only when neither earbud has a value,
  though it still raises its own low-battery alert.
- Switching Caps Lock on or off shows a short, silent popup, "Caps Lock on" or "Caps Lock off" (see Notifications
  below). **Caps Lock notifications** in the settings turns them off. The app only checks whether Caps Lock is on,
  ten times a second; it never sees what you type.
- When an app starts using your Bluetooth earbuds' microphone, a silent popup shows **Earbuds mic in use**
  and the device name. It shows **Earbuds mic no longer in use** when the last app stops using that mic.
  LE Audio can keep playing stereo during calls. The popup follows microphone use, even if the app mutes
  your voice but keeps its audio stream running. Playback alone never triggers it.
  **Bluetooth mic notifications** in settings turns off both the popup and the check.
  BatteryInfo checks Windows capture session activity every half second for Bluetooth headsets, including
  ones without a battery provider. It never opens the microphone or records sound.
- Switching a Logitech mouse's DPI (with its DPI button) shows the same short, silent popup with the new DPI, such
  as "1600 DPI", and the mouse's name. **DPI change notifications** in the settings turns them off, and
  with them off the app stops listening and closes the receiver. The app only listens for the notice the mouse sends
  by itself and never changes a mouse setting. Tested with the PRO X2
  SUPERSTRIKE on its LIGHTSPEED receiver; a mouse without Logitech's extended DPI feature shows nothing.
- Settings, history (kept 90 days), logs and the low-battery alerts already shown are in
  `%LOCALAPPDATA%\BatteryInfo`. The alerts are kept so that restarting the app does not repeat them.
- Updates come from this repository's releases. With **Update automatically** on (the default), the app
  checks a minute after it starts and every six hours, downloads a new version in the background and installs
  it the next time it starts; an alert says when one is ready, and clicking it opens the settings with
  **Restart to update**. **Check for updates** in the flyout's settings or
  the tray menu checks now, and **Restart to update** installs a downloaded version right away.
- AirPods and Beats show what they broadcast to nearby Apple devices, so their levels come in 10 % steps: "≈80 %"
  means 80-89 %, and the row says "In 10 % steps". The app only listens, with Bluetooth on, and sends them nothing.
  - **Case:** AirPods report the case only while a pod is in it; an open, empty case reports nothing. So while you
    wear them, the case shows the level from the last time a pod was in it, for up to 6 hours, and the row says
    "Case read at 14:05". After that, or if it was never read, it shows "–".
  - **Telling yours apart:** AirPods change their broadcast address every few minutes and whenever a pod goes into
    the case or comes out. The app follows the address that appeared when they connected, or whose levels match the
    last ones shown, and otherwise the strongest one nearby (always so when the app starts with them already
    connected). A nearby pair of the same model can still be taken for yours.
  - **No broadcast:** the row says "Waiting for its Bluetooth battery broadcast", or for how long none has come, and
    keeps the last levels, dimmed; if Windows has its own value for them, that is shown instead. One report says
    some AirPods 4 firmware sends none to non-Apple devices.
- Sony WF-1000XM6 show the left and right earbud while they are connected over LE Audio. The case level is not
  shown: only Sony's own protocol reports it, over a Bluetooth link that is not connected while LE Audio is in
  use. An earbud in its closed case shows "–" (Windows keeps its last level, which would be stale).
- `BatteryInfo.exe --demo` shows sample devices in every state; `--theme=light|dark` overrides the Windows theme.
- In the demo, Start with Windows only flips the switch: it is not saved and does not change what starts at sign-in.
- The demo's alerts make no sound.

### Notifications

BatteryInfo shows its notifications in its own small windows, not as Windows notifications. None of them takes the
focus from what you are typing in.

- **Status popups** (Caps Lock, Bluetooth mic, DPI) appear centred near the bottom of the screen the pointer is on, like the
  Windows volume popup, for 1.5 seconds, then fade. They sit above the taskbar; with an auto-hiding taskbar they rise
  when it slides in and drop back when it hides. They are silent, and clicks go through them. A new one replaces
  the one on screen at once, however fast you press, so it always shows the latest state.
- **Alerts** (low battery, update ready, and the sandbox warning) appear as cards in the corner by the notification
  area, with Windows' notification sound, for as long as Windows shows its own notifications (Settings >
  Accessibility > Visual effects > **Dismiss notifications after this amount of time**, 5 seconds by default).
  Pointing at a card keeps it until you move away; clicking it opens the flyout, and its × closes it. Up to three
  stack up, newest nearest the taskbar.
- They are not kept in Notification Center (Win+N), and Do not disturb does not hold them back: an alert missed
  while you were away is gone, though the flyout still shows each device's level.

## Command line

```
dotnet run --project src/BatteryInfo.Cli -- list              # read every device once
dotnet run --project src/BatteryInfo.Cli -- list --json       # the same as JSON
dotnet run --project src/BatteryInfo.Cli -- list --vendor Logitech --trace   # one vendor, with device frames
dotnet run --project src/BatteryInfo.Cli -- apple-scan 30     # print the AirPods/Beats broadcasts in range for 30 s
dotnet run --project src/BatteryInfo.Cli -- watch 30 --trace  # print Caps Lock, Bluetooth mic and Logitech DPI changes
```
