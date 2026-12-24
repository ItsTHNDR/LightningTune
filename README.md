<p align="center">
  <img src="screenshots/logo.png" width="110" alt="LightningTune">
</p>

<h1 align="center">LightningTune</h1>

<p align="center">PC cleaner and tune-up. Finds the junk on your PC.</p>

<p align="center">
  <a href="https://github.com/ItsTHNDR/LightningTune/releases/latest"><img src="https://img.shields.io/badge/dynamic/regex?url=https%3A%2F%2Fgithub.com%2FItsTHNDR%2FLightningTune%2Freleases%2Flatest&search=LightningTune%20(v%5B0-9.%5D%2B)&replace=%241&label=Download&color=14B8A6&style=for-the-badge" alt="Download"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-1F2937?style=for-the-badge" alt="Windows 10 / 11">
</p>

<p align="center">
  <img src="screenshots/home.png" width="860" alt="Home">
</p>

<p align="center">If it helped, leave a star ⭐</p>

## Use
Download `LightningTune.exe` from [Releases](https://github.com/ItsTHNDR/LightningTune/releases/latest) and run it.
- **Home**: your PC health score.
- **Cleaner**: scan runs on open. Disk, Browser, Driver, Windows and Privacy tabs.
- **Storage**: biggest files, a folder map, duplicate files and empty folders apps left behind.
- **Uninstaller**: your apps and how big they are. Bloatware tab for apps Windows came with.
- **Startup**: flip switches to turn startup apps on/off. Services tab for Windows services you can turn off.
- **App Updates**: outdated apps from winget.
- **Driver Updates**: driver updates from Windows Update, plus Device Manager problems (needs admin). Back up your drivers in one click.
- **Shortcuts**: dead desktop/Start menu shortcuts, and what apps added to your right-click menu.
- **Disk Health**: health, free space, and with admin temperature and wear for each disk. Scan for errors, fix them, optimize.
- **Network**: ping, clear DNS cache, new IP, network reset and DNS switch.
- **Battery**: laptops only. How much your battery holds compared to new.

All-users startup apps and shortcuts need admin. Ignore any app or driver update you don't want, Settings > Ignored brings it back.

Each tab has a **Sort** button. The gear opens **Settings**: always run as admin, run on startup, start in tray, close and minimize to tray, CPU, RAM and GPU on the tray icon, background checks, auto sort, 12 themes or make your own, restore point and driver backup first, your own junk folders, and **auto-clean** (Customize picks exactly which spots it deletes, logs in `%APPDATA%\PcTuneUp\autoclean.log`). Settings live in `%APPDATA%\PcTuneUp\settings.json`.

## Screenshots
<table>
  <tr>
    <td><img src="screenshots/cleaner.png" alt="Cleaner"></td>
    <td><img src="screenshots/storage.png" alt="Storage"></td>
  </tr>
  <tr>
    <td align="center"><b>Cleaner</b></td>
    <td align="center"><b>Storage</b></td>
  </tr>
  <tr>
    <td><img src="screenshots/uninstaller.png" alt="Uninstaller"></td>
    <td><img src="screenshots/bloatware.png" alt="Bloatware"></td>
  </tr>
  <tr>
    <td align="center"><b>Uninstaller</b></td>
    <td align="center"><b>Bloatware</b></td>
  </tr>
  <tr>
    <td><img src="screenshots/rightclick.png" alt="Right-click menu"></td>
    <td><img src="screenshots/settings.png" alt="Settings"></td>
  </tr>
  <tr>
    <td align="center"><b>Right-click menu</b></td>
    <td align="center"><b>Settings</b></td>
  </tr>
  <tr>
    <td><img src="screenshots/themes.png" alt="Themes"></td>
    <td><img src="screenshots/update.png" alt="Update popup"></td>
  </tr>
  <tr>
    <td align="center"><b>Themes</b></td>
    <td align="center"><b>Update popup</b></td>
  </tr>
</table>

## Safety rules
- Skips a cache while its app is open (Discord, Edge, Chrome, Unity, After Effects).
- Recycle Bin, old restore points and Windows setup files are off by default.
- Deletes in Storage go to the Recycle Bin. Duplicates always keep one copy.
- Makes a restore point before drivers, disk fixes, removing apps, services and network reset.
- Services and right-click entries get switched off, never deleted.

## How the junk list works
Nothing is hardcoded per PC. Each scan checks a catalog of known cache spots (GPU shader caches, browsers, Discord, Spotify, Steam, Epic, VS Code, dev package caches, Windows and program logs and more) and only shows the ones that exist on this machine. The After Effects cache folder is read from its prefs. You can add your own folders in Settings (drives, Windows, Program Files and personal folders are refused). System spots only unlock when running as admin, and auto-clean never touches them.
