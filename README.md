# NetMeter

**Windows 11 x64 · English and Russian · Offline IP geolocation**

NetMeter tracks how much data your Windows 11 PC sends and receives. If your ISP sets a separate allowance for international traffic, the ring next to the clock shows how much of it you’ve used. Click the ring to see transfer speeds and totals for Russia, other countries, and addresses with no known location.

[Download NetMeter v0.2 for Windows 11 x64](https://github.com/KitsuKazu/NetMeter/releases/download/v0.2/NetMeter-v0.2-win-x64.zip) · [Release notes](https://github.com/KitsuKazu/NetMeter/releases/tag/v0.2)

<img src="docs/demo.png" width="380" alt="English demo showing 35.5 GB used out of a 50 GB monthly allowance"> <img src="docs/demo-ru.png" width="380" alt="The same panel in Russian">

## Getting started

1. Download **NetMeter-v0.2-win-x64.zip** from the release assets and extract the entire archive to a folder of your choice. Use a trusted location. The ZIP includes the .NET 10 runtime and the DB-IP Lite country database. GitHub’s source archives are for developers.
2. Install [Npcap](https://npcap.com/#download) to measure traffic. Installing the driver requires administrator privileges. Review the [Npcap license](https://npcap.com/license) before installing.
3. Run **NetMeter.exe**. Look for the ring in the system tray, including the hidden icons menu next to the clock.

Left-click the ring to show or hide the panel. Right-click for history, settings, and exit. To preview the app without a driver, exit any running copy and run `NetMeter.exe --demo`. Demo data stays in memory.

## Start at sign-in

Open Settings, select **Start when I sign in to Windows**, and save. NetMeter verifies and copies its release files to `%LOCALAPPDATA%\NetMeter\Startup` for the current user. The original folder can then be moved. No administrator access is required for this step.

To upgrade, exit the running copy, extract the new release, run it and save Settings with startup enabled. To turn startup off, clear the checkbox and save. Private copies remain on disk until removed. Use the complete release ZIP or the build script below. A plain development build does not include the startup manifest.

## Language

NetMeter starts in Russian on a Russian-language Windows installation and in English elsewhere. Right-click the tray icon, open **Settings** (Настройки), choose **English** or **Русский** under **Language / Язык**, and save. Changes apply immediately. Demo mode keeps your choice only for the current session.

## Reading the counters

- **Today, Week, and Month** change the table. Weeks start on Monday. The ring always covers the current calendar month.
- **International usage** includes both uploads and downloads to IP addresses located outside Russia. Set an optional monthly cap in decimal gigabytes. One GB equals one billion bytes.
- **Unknown** includes traffic for which the local database returned no country. Updating the database affects future traffic only.
- **Speed charts** show the last 60 seconds of downloads and uploads in Mbps.

NetMeter estimates location from the remote IP address. If you use a VPN, it may see only the VPN endpoint. Your ISP’s measurements can differ.

## Privacy and country data

NetMeter keeps daily totals and preferences in `%LOCALAPPDATA%\NetMeter`. It does not write packets, IP addresses, or domain names to disk.

[IP Geolocation by DB-IP](https://db-ip.com/). The release includes the December 2026 edition of [IP to Country Lite](https://db-ip.com/db/download/ip-to-country-lite) under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The MMDB file is unchanged after gzip decompression. The free edition has limited coverage and accuracy.

To update the database, download the MMDB edition from DB-IP, extract the .gz file, and select the .mmdb file in Settings. Imported databases take priority over the bundled copy. DB-IP Lite works without a MaxMind account.

## Building from source

On Windows x64, install the .NET 10 SDK and run this command in PowerShell from the repository root.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build.ps1
```

The script restores locked dependencies, builds the Release configuration, runs the tests, and writes a self-contained ZIP and its SHA-256 checksum to `dist`. It looks for `dbip-country-lite-2026-12.mmdb` in the repository root and in `dist`. If missing, it downloads the file from DB-IP and verifies its checksum. If the historical download is unavailable, extract the database from the v0.2 release into the repository root.

Tests use a small [MaxMind test database](https://github.com/maxmind/MaxMind-DB/blob/main/test-data/GeoIP2-Country-Test.mmdb) in `qa/test.mmdb` under the [MIT license](qa/test-license.txt).

[User guide and removal instructions](USER-GUIDE.txt) · [Third-party licenses](licenses/Components.txt) · [Changelog](CHANGELOG.md)
