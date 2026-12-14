<p align="center">
  <img src="screenshots/logo.png" width="110" alt="LightningTune">
</p>

<h1 align="center">LightningTune</h1>

<p align="center">PC cleaner and tune-up. Finds the junk on your PC.</p>

<p align="center">
  <a href="https://github.com/ItsTHNDR/LightningTune/releases/latest"><img src="https://img.shields.io/github/v/release/ItsTHNDR/LightningTune?label=Download&color=14B8A6&style=for-the-badge" alt="Download"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-1F2937?style=for-the-badge" alt="Windows 10 / 11">
  <img src="https://img.shields.io/badge/Portable-no%20install-1F2937?style=for-the-badge" alt="Portable">
</p>

<p align="center">
  <img src="screenshots/home.png" width="860" alt="Home">
</p>

## Use
Download `LightningTune.exe` from [Releases](https://github.com/ItsTHNDR/LightningTune/releases/latest) and run it.
- **Home**: your PC health score.
- **Cleaner**: scan runs on open. Disk, Browser, Driver and Windows tabs.
- **Big Files**: biggest files on a drive, grouped by folder.
- **Uninstaller**: your apps and how big they are. Search, typos are fine.
- **Startup**: flip switches to turn startup apps on/off.
- **Gaming Mode**: closes the apps you pick while you play.
- **App Updates**: outdated apps from winget. Tick, hit **Update selected**.
- **Driver Updates**: driver updates from Windows Update, plus Device Manager problems (needs admin).
- **Shortcuts**: dead desktop/Start menu shortcuts.
- **Disk Health**: health, free space, and with admin temperature and wear for each disk.

All-users startup apps and shortcuts need admin.

Each tab has a **Sort** button. The gear opens **Settings**: always run as admin, run on startup, start in tray, minimize to tray, auto sort, 12 themes, your own junk folders, and **auto-clean** (Customize picks exactly which spots it deletes, logs in `%APPDATA%\PcTuneUp\autoclean.log`). Settings live in `%APPDATA%\PcTuneUp\settings.json`.

## Screenshots
<table>
  <tr>
    <td><img src="screenshots/cleaner.png" alt="Cleaner"></td>
    <td><img src="screenshots/uninstaller.png" alt="Uninstaller"></td>
  </tr>
  <tr>
    <td align="center"><b>Cleaner</b></td>
    <td align="center"><b>Uninstaller</b></td>
  </tr>
  <tr>
    <td><img src="screenshots/themes.png" alt="Themes"></td>
    <td><img src="screenshots/update.png" alt="Update popup"></td>
  </tr>
  <tr>
    <td align="center"><b>Themes</b></td>
    <td align="center"><b>Update popup</b></td>
  </tr>
  <tr>
    <td><img src="screenshots/bigfiles.png" alt="Big Files"></td>
    <td><img src="screenshots/settings.png" alt="Settings"></td>
  </tr>
  <tr>
    <td align="center"><b>Big Files</b></td>
    <td align="center"><b>Settings</b></td>
  </tr>
</table>

## Safety rules
- Skips a cache while its app is open (Discord, Edge, Chrome, Unity, After Effects).
- Recycle Bin, old restore points and Windows setup files are off by default.
- Delete selected in Big Files goes to the Recycle Bin.

## How the junk list works
Nothing is hardcoded per PC. Each scan checks a catalog of known cache spots (GPU shader caches, browsers, Discord, Spotify, Steam, Epic, VS Code, dev package caches, Windows and program logs and more) and only shows the ones that exist on this machine. The After Effects cache folder is read from its prefs. You can add your own folders in Settings (drives, Windows, Program Files and personal folders are refused). System spots only unlock when running as admin, and auto-clean never touches them.
