# Rebuilding the regional catalog

The Windows build uses the files already in `src/Assets`. To refresh them, install Python 3 and Pillow, then place the following five files in a local `feeds` folder at the repository root.

| Local file | Source |
| --- | --- |
| `azure.json` | [Azure IP Ranges and Service Tags, Public Cloud](https://www.microsoft.com/en-us/download/details.aspx?id=56519). Rename the downloaded JSON file. |
| `google.json` | [Google Cloud regional address ranges](https://www.gstatic.com/ipranges/cloud.json) |
| `vultr.csv` | [Vultr geofeed](https://geofeed.constant.com/) |
| `countries.geojson` | [Natural Earth 1:50m country boundaries](https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson/ne_50m_admin_0_countries.geojson) |
| `states.geojson` | [Natural Earth 1:50m administrative boundary lines](https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson/ne_50m_admin_1_states_provinces_lines.geojson) |

Run these commands in PowerShell from the repository root.

```powershell
python .\src\prepare_assets.py .\feeds
.\src\Build.ps1
```

The generator maps provider region codes to approximate hosting areas. It combines public IPv4 and IPv6 ranges and subtracts the chosen area's ranges from the block list. The runtime reads the resulting local assets. It never downloads the provider feeds.

Review changes to the region codes, address coverage and map markers before distributing an updated build. The provider feeds change over time, so regenerating the assets may change the filter.
