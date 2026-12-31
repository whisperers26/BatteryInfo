# Samsung Galaxy Buds On (SM-U600)

Windows 11 shows the connected pair as one LE device. On 2026-12-31 the four Battery Service
instances had handles 0041, 0046, 004B and 0050. Their instance IDs share this prefix and address:

```
BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&010075_PID&A013_REV&0100_2C4D7982A739\
```

Match the service and Samsung product ID, ignoring revision. Deduplicate by address.
Read the corresponding `BTHLE\DEV_<address>` node with cfgmgr32. Its friendly name survives
renaming, and its container ID identifies the pair across polls. Only use a level while
`{83DA6326-97A6-4088-9453-A1923F573B29} 15` is true.

Windows held one battery byte (96) on that node at `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`.
The service nodes exposed no separate levels. Show one value in 0–100%, with charging unknown.
The classic node had no level. Ignore its connection state.

Allowed commands: none. Read only Windows properties and listen for LE connection changes.
Never open a GATT session or Samsung's proprietary services.
