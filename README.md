# PC TuneUp

Personal junk cleaner. Scans a fixed list of junk spots, shows sizes, deletes only what you tick after you confirm.

## Use
Run `publish\PcTuneUp.exe`. Scan runs on open. Tick items, hit **Clean selected**.

## Safety rules
- Only deletes inside the spots listed in `Targets.cs`.
- Temp: keeps Claude's folder, Blender autosaves, and anything touched since boot or in the last 24h.
- Skips a cache while its app is open (Discord, Edge, Chrome, Unity, After Effects).
- Never follows junctions or symlinks.
- Recycle Bin is off by default (permanent).

## Dev
- Build: `dotnet build -c Release`
- Publish: `dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish`
- Safety tests (sandbox only): `PcTuneUp.exe --selftest out.txt`
- Scan only, no deleting: `PcTuneUp.exe --report out.txt`
