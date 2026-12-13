# LightningTune

PC cleaner and tune-up (used to be called PC TuneUp). Finds the junk on your PC, shows sizes, deletes only what you tick after you confirm.

## Use
Download `LightningTune.exe` from Releases and run it. Settings > **Check for updates** keeps it current.
- **Cleaner**: scan runs on open. Tick items (or Select all), hit **Clean selected**.
- **Startup**: flip switches to turn startup apps on/off. Same flag Task Manager uses, nothing deleted.
- **App Updates**: outdated apps from winget. Tick, hit **Update selected**.
- **Driver Updates**: driver updates from Windows Update. Tick, hit **Install selected** (needs admin).
- **Shortcuts**: dead desktop/Start menu shortcuts. Removed ones go to the Recycle Bin.
- **Disk Health**: health, free space, and with admin temperature and wear for each disk.

All-users startup apps and shortcuts need admin.

Each tab has a **Sort** button. The gear opens **Settings**: always run as admin, run on startup, auto sort, themes, your own junk folders, and **auto-clean** (Customize picks exactly which spots it deletes), logs in `%APPDATA%\PcTuneUp\autoclean.log`). Settings live in `%APPDATA%\PcTuneUp\settings.json`.

## Safety rules
- Skips a cache while its app is open (Discord, Edge, Chrome, Unity, After Effects).
- Recycle Bin is off by default.

## How the junk list works
Nothing is hardcoded per PC. Each scan checks a catalog of known cache spots (GPU shader caches, browsers, Discord, Spotify, Steam, Epic, VS Code, dev package caches and more) and only shows the ones that exist on this machine. The After Effects cache folder is read from its prefs. You can add your own folders in Settings (drives, Windows, Program Files and personal folders are refused). System spots only unlock when running as admin, and auto-clean never touches them.
