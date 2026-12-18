# CoD Server Filter

Choose a preferred hosting area for Call of Duty on Windows. CoD Server Filter aims to support **competitive integrity** by helping players find matches with consistent, playable latency.

**[Download for Windows](https://raw.githubusercontent.com/illog1c/CodServerFilter/8fea57813bcd2f4a23ab61208767bfbbc9be9bd6/dist/CodServerFilter.exe)** · [SHA-256](https://raw.githubusercontent.com/illog1c/CodServerFilter/8fea57813bcd2f4a23ab61208767bfbbc9be9bd6/dist/CodServerFilter.exe.sha256) · [Release notes](https://github.com/illog1c/CodServerFilter/releases/latest) · [Build from source](#build-from-source)

![CoD Server Filter with Milan selected on the Europe map and the filter switched off](docs/europe.png)

## Start playing

1. Download `CodServerFilter.exe` and open it on Windows 10 or 11. Keep Windows Defender Firewall enabled for your active network.
2. Check that the **Game** field points to your copy of `cod.exe`. Hover over the file name to see the full path. Choose **Browse** or **Change** if needed.
3. Pick a region in the upper-left corner of the map. Click a marker or use the **Server** menu to select a location.
4. Click **Enable** and approve the Windows administrator prompt. Check the location shown next to **ON** before searching for a match.

To switch locations, choose another one and click **Enable** again. Selecting a marker alone leaves the current filter unchanged.

**Closing the app keeps the filter active.** Reopen it and click **Disable** to remove its firewall rules. Do this before deleting the executable. If you already deleted it, download the app again and use **Disable**.

## How it works

The app creates outbound UDP block rules in the `CodServerFilter` group for the selected `cod.exe` only. It excludes the chosen area's address ranges from those blocks. Windows enforces the rules without a background app, VPN or extra driver.

**ON** means the app verified its local firewall rules. The game still chooses the match. Servers outside the catalog can remain reachable, and cloud addresses can host multiple services. A specific server, ping or match location cannot be guaranteed.

If matchmaking takes longer than usual, try another location or click **Disable**. If an overlap warning appears, check whether another filter is blocking the same area. **Disable** only removes rules created by this app.

## Coverage

| Region | Locations |
| --- | --- |
| Europe | Amsterdam, Central Sweden, Frankfurt, Hamina, London, Madrid, Milan, Paris, Saint-Ghislain, Warsaw, Zurich |
| North America | Atlanta, Bay Area, Chicago, Columbus, Dallas, Iowa, Los Angeles, Miami, New Jersey, Phoenix, Salt Lake City, Seattle, St. Louis, Virginia, Wyoming |
| South America | Santiago, São Paulo |
| Asia | Hong Kong, Seoul, Singapore, Tokyo |
| Middle East | Dammam, Doha |
| Africa | Johannesburg |
| Oceania | Sydney |

These 36 locations represent hosting areas in the embedded catalog. Availability depends on the game, playlist and current infrastructure. The catalog uses public address ranges from [Microsoft Azure](https://www.microsoft.com/en-us/download/details.aspx?id=56519), [Google Cloud](https://www.gstatic.com/ipranges/cloud.json) and [Vultr](https://docs.vultr.com/vultr-ip-space). Map boundaries come from [Natural Earth](https://www.naturalearthdata.com/).

## Privacy and compatibility

The app runs locally. If you select the game manually, it saves the path in `%LOCALAPPDATA%\CodServerFilter\game.txt`. It does not collect telemetry, modify game files or read game memory.

This independent project is unaffiliated with Activision. Check the rules for your game and competition before use. Anti-cheat compatibility has not been certified.

## Build from source

The repository includes the compiled map and address data. From the repository root, run the following in PowerShell on Windows with the .NET Framework 4.x C# compiler available.

```powershell
.\src\Build.ps1
```

The build produces `CodServerFilter.exe` in the repository root. Python is only needed to [regenerate the bundled data](docs/data.md).

The release executable is unsigned. To check a downloaded copy, compare the result of the following command with the checksum on its release page.

```powershell
Get-FileHash -Algorithm SHA256 .\CodServerFilter.exe
```

---

Made by **illogic**
