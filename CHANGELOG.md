# NetMeter v0.2 · Windows 11 x64

NetMeter helps you track a monthly allowance for traffic outside Russia. The ring in the system tray shows how much you’ve used. Hover over it to see the remaining allowance, or click it for a breakdown of uploads and downloads.

## Updated v0.2 build

- Fixed a tray icon crash at very low usage with a large monthly cap. Existing settings and usage history are preserved.
- Updated the bundled .NET runtimes to 10.0.16 and added permission checks for startup at sign-in.
- Start at sign-in now works independently of the extraction folder. NetMeter verifies the package and creates a private startup copy in your Windows profile.
- To upgrade, exit NetMeter, extract the complete ZIP, run the new copy, and save Settings with startup enabled.

## New in v0.2

- **English and Russian interface.** Open Settings, choose a language, and save. The tray menu, usage panel, history, alerts, and diagnostics switch languages without a restart.
- **Localized units and numbers.** The same amount appears as 35.5 GB in English and 35,5 ГБ in Russian.
- **Clearer monthly usage.** The ring is labeled “This month” so you can switch table periods without losing sight of your monthly allowance.

## How it works

- **Monthly allowance.** The ring changes color at 70%, 85%, and 95%. You can enable notifications at 50%, 80%, 90%, and 100%.
- **Offline country lookup.** NetMeter groups traffic into Russia, other countries, and unknown locations using a local IP database.
- **Usage history.** Switch between today, this week, and this month, or select a date range to compare daily totals.
- **Live speeds.** Separate charts show download and upload speeds over the last 60 seconds.
- **Adapter selection.** NetMeter automatically selects active physical adapters with a gateway. You can also choose one adapter manually.
- **Local storage.** SQLite stores daily totals. NetMeter does not save packets, IP addresses, or domain names.

## Installation

1. Download **NetMeter-v0.2-win-x64.zip** from the release assets and extract the entire archive.
2. Install [Npcap](https://npcap.com/#download) if you don’t already have it. Installing the driver requires administrator privileges.
3. Run **NetMeter.exe** and look for the ring in the system tray. To enable the optional monthly cap, right-click the ring and open Settings.

The ZIP includes .NET 10 and a country database. To preview the app without Npcap, exit any running copy and run `NetMeter.exe --demo`.

## Limitations

NetMeter counts IP bytes observed on your PC. Your ISP’s totals may differ. If you use a VPN, the country shown may be the location of the VPN endpoint. Updating the country database does not reclassify past traffic.

[IP Geolocation by DB-IP](https://db-ip.com/) · [IP to Country Lite](https://db-ip.com/db/download/ip-to-country-lite), December 2026 · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The database is unchanged after gzip decompression.
