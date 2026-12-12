# PC TuneUp

Personal junk cleaner. Scans a fixed list of junk spots, shows sizes, deletes only what you tick after you confirm.

## Use
Run `publish\PcTuneUp.exe`.
- **Cleaner**: scan runs on open. Tick items (or Select all), hit **Clean selected**.
- **Startup**: flip switches to turn startup apps on/off. Same flag Task Manager uses, nothing deleted.
- **Updates**: outdated apps from winget. Tick, hit **Update selected**.
- **Shortcuts**: dead desktop/Start menu shortcuts. Removed ones go to the Recycle Bin.

All-users startup apps and shortcuts need admin: hit **Run as admin** (top right).

Each tab has a **Sort** button. The gear opens **Settings**: always run as admin, run on startup, auto sort, and **auto-clean** (Task Scheduler task running `PcTuneUp.exe --autoclean` daily/weekly/monthly, log in `%APPDATA%\PcTuneUp\autoclean.log`). Settings live in `%APPDATA%\PcTuneUp\settings.json`.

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
- List startup / shortcuts / updates, no changes: `PcTuneUp.exe --list out.txt`
- Preview image of a tab: `PcTuneUp.exe --screenshot out.png 0` (0-3)

## Share with others
Portable build, nothing to install (.NET packed inside, ~55 MB):
`dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist`
Send `dist\PcTuneUp.exe`. Unsigned, so SmartScreen warns: More info, Run anyway.
