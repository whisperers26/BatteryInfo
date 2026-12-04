# Sony WF-1000XM6 (LE Audio): battery from Windows' GATT cache

Status: read live on this PC (2026-12-04). Nothing is ever sent to the earbuds.

## 1. What the earbuds look like to Windows

The owner's WF-1000XM6 pair is connected over **LE Audio**. Each bud is its own LE device; the classic
(BR/EDR) link exists but is normally *not* connected.

| Node | Address | Connected (`{83DA6326-97A6-4088-9453-A1923F573B29} 15`) |
|---|---|---|
| `BTHENUM\DEV_581862BA4966\…` (classic) | 58:18:62:BA:49:66 | False |
| `BTHLE\DEV_581862BA4966\…` (bud A) | 58:18:62:BA:49:66 | True |
| `BTHLE\DEV_C8FC2DE12A72\…` (bud B) | C8:FC:2D:E1:2A:72 | True |

- Both LE nodes share one `DEVPKEY_Device_ContainerId` ({AC002F4A-…}): that is how they are grouped into one
  device. Name `WF-1000XM6` (`DEVPKEY_NAME`), container category `Audio.Earbuds`.
- GATT service children are `BTHLEDEVICE\{<service uuid>}_DEV_VID&02054C_PID&0F86_REV&0205_<address>\…`:
  vendor id source 2 (USB-IF), vendor 0x054C = Sony, product 0x0F86, firmware 2.0.5 (also in DIS 0x2A50 =
  `02 4C05 860F 0502`).
- Each bud has the standard Battery Service 0x180F; Windows subscribes to its Battery Level (0x2A19) and keeps
  the value on the bud's `BTHLE\DEV_` node:
  - `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`: DEVPROP_TYPE_BYTE, 0..100 (read: 96 and 100);
  - `{104EA319-…} 7`: FILETIME of the last update;
  - `{104EA319-…} 3`: boolean, False on both buds. Meaning unknown; not used.
- A cached WinRT read (`ReadValueAsync(BluetoothCacheMode.Cached)`) of 0x2A19 returned the same values
  (`60` = 96, `64` = 100), confirming the property mirrors the GATT characteristic.

## 2. Left and right

No readable value names a bud's side:

- PACS (0x1850, Sink Audio Locations 0x2BDA), CSIS (0x1846) and the other LE Audio services return no
  characteristics to an app: Windows owns them.
- `{995EF0B0-7EB3-4A8B-B9CE-068BB3F4AF69} 4` differs between the buds (0 on bud A, 1 on bud B), and
  `{995EF0B0-…} 11` too (6 and 5). Their meaning is undocumented.
- Live (§5), pid 4 = **1 on the left bud, 0 on the right**, and it is not the connection order: it stayed the
  same when the left bud connected first. The provider uses it; only one pair has been checked. When the two
  buds do not carry 0 and 1, the provider shows one value (the lower of the connected buds) instead of
  guessing sides.

## 3. What the provider does

1. List present `BTHLEDEVICE` ids carrying `_DEV_VID&02054C_` and take the address after `REV&xxxx_`.
2. For each address read, from its `BTHLE\DEV_<address>` node: name, container id, connected flag, battery
   byte, and the `{995EF0B0-…} 4` rank.
3. Group the buds by container id. A group with no connected bud gives no reading (the store shows it as not
   connected with its last value). A connected bud's battery byte becomes its component; a bud that is not
   connected (in its case) shows no value.
4. Source: `GATT (Windows)`. Charging state is unknown.
5. A bud's LE connection change (WinRT `BluetoothLEDevice.ConnectionStatusChanged`) asks for an early poll.

No frame of any kind is sent: no RFCOMM, no GATT read, write or subscription by the app. `BluetoothLEDevice`
objects are created only to watch connection events, which reads Windows' record and does not connect.

## 4. Not used: Sony's own protocol

Sony Sound Connect speaks Sony's "MDR" protocol over RFCOMM (service `956C7B26-D49A-4BA8-B03F-B17D393CB6E2`,
present on the classic node) and over Sony GATT services (`5B833E05`/`5B833E06`/`5B833E20`/`5B833E27-6BC7-4802-
8E9A-723CECA4BD8F`). It reports left, right **and case** with charging flags, but:

- the classic link is not connected while LE Audio is in use, and an RFCOMM connect would page the buds
  (hardware-safety.md: never connect RFCOMM to earbuds Windows does not report connected);
- it needs a handshake and acknowledgement frames, and neighbouring commands change settings (noise
  cancelling, EQ, touch controls) or start firmware updates.

So the case level is not shown.

## 5. Live check (2026-12-04)

- Both buds worn: bud A 96 %, bud B 100 %.
- Left bud put in the closed case: C8:FC:2D:E1:2A:72 (pid 4 = 1) went to connected = False and kept its
  last value (100) in the property, so a disconnected bud's value is stale and is not shown. Bud A
  (58:18:62:BA:49:66, pid 4 = 0) is the right bud.
- Both buds in the case, then left out first, right 10 s later: left connected at 21:05:46 and right at
  21:05:56, pid 4 unchanged (left 1, right 0). Both levels were re-reported on reconnect (right 95, left 99).
- The classic link stayed disconnected throughout.
