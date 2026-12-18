"""Build the embedded map and regional address catalog from public provider feeds."""

import csv
import gzip
import ipaddress
import json
import math
import sys
from pathlib import Path


# Locations represent hosting areas, not verified live matches. Stable keys keep
# rules from earlier builds recognizable even when their display names change.
# Each map uses the same Lambert azimuthal equal-area projection for boundaries
# and markers. Parameters are centre latitude, longitude and width in degrees.
MAPS = {
    "Europe": (51, 12, 45),
    "North America": (40.5, -97.5, 54),
    "South America": (-23, -59, 76),
    "Asia": (23, 120, 78),
    "Middle East": (26.1, 51.4, 23),
    "Africa": (-14, 23, 75),
    "Oceania": (-27.4, 140, 55),
}

# Region, internal ID, English label, country, latitude, longitude,
# Azure service tags, Google scopes and Vultr geofeed locations.
CITIES = [
    ("Europe", "milano", "Milan", "Italy", 45.464, 9.190, ("italynorth",), (), (("IT-MI", "Milan"),)),
    ("Europe", "amsterdam", "Amsterdam", "Netherlands", 52.370, 4.895, (), (), (("NL-NH", "Amsterdam"),)),
    ("Europe", "belgio", "Saint-Ghislain", "Belgium", 50.448, 3.819, (), ("europe-west1",), ()),
    ("Europe", "francoforte", "Frankfurt", "Germany", 50.110, 8.682, ("germanywc",), ("europe-west3",), (("DE-HE", "Frankfurt"),)),
    ("Europe", "finlandia", "Hamina", "Finland", 60.570, 27.197, (), ("europe-north1",), ()),
    ("Europe", "londra", "London", "United Kingdom", 51.507, -0.128, ("uksouth",), ("europe-west2",), (("GB-LND", "London"),)),
    ("Europe", "madrid", "Madrid", "Spain", 40.417, -3.704, ("spaincentral",), (), (("ES-M", "Madrid"),)),
    ("Europe", "parigi", "Paris", "France", 48.857, 2.352, ("centralfrance",), (), (("FR-93", "Aubervilliers"),)),
    ("Europe", "svezia", "Central Sweden", "Sweden", 60.674, 17.142, ("swedencentral",), (), ()),
    ("Europe", "varsavia", "Warsaw", "Poland", 52.230, 21.012, ("polandcentral",), (), ()),
    ("Europe", "zurigo", "Zurich", "Switzerland", 47.377, 8.542, (), ("europe-west6",), ()),

    ("North America", "chicago", "Chicago", "United States", 41.88, -87.63, ("northcentralus",), (), (("US-IL", "Elk Grove Village"),)),
    ("North America", "virginia", "Virginia", "United States", 39.04, -77.49, ("eastus", "eastus2"), ("us-east4",), ()),
    ("North America", "ohio", "Columbus", "United States", 39.96, -83.00, (), ("us-east5",), ()),
    ("North America", "iowa", "Iowa", "United States", 41.26, -95.86, (), ("us-central1",), ()),
    ("North America", "atlanta", "Atlanta", "United States", 33.75, -84.39, (), (), (("US-GA", "Atlanta"),)),
    ("North America", "new-jersey", "New Jersey", "United States", 40.54, -74.46, (), (), (("US-NJ", "Piscataway"),)),
    ("North America", "miami", "Miami", "United States", 25.76, -80.19, (), (), (("US-FL", "Miami"),)),
    ("North America", "st-louis", "St. Louis", "United States", 38.63, -90.20, (), (), (("US-MO", "Maryland Heights"),)),
    ("North America", "dallas", "Dallas", "United States", 32.78, -96.80, (), (), (("US-TX", "Dallas"),)),
    ("North America", "seattle", "Seattle", "United States", 47.61, -122.33, ("westus2",), (), (("US-WA", "Kent"),)),
    ("North America", "bay-area", "Bay Area", "United States", 37.35, -121.96, ("westus",), (), (("US-CA", "Santa Clara"),)),
    ("North America", "los-angeles", "Los Angeles", "United States", 34.05, -118.24, (), ("us-west2",), (("US-CA", "Los Angeles"),)),
    ("North America", "phoenix", "Phoenix", "United States", 33.45, -112.07, ("westus3",), (), ()),
    ("North America", "wyoming", "Wyoming", "United States", 41.14, -104.82, ("westcentralus",), (), ()),
    ("North America", "salt-lake-city", "Salt Lake City", "United States", 40.76, -111.89, (), ("us-west3",), ()),

    ("South America", "sao-paulo", "São Paulo", "Brazil", -23.55, -46.63, ("brazilsouth",), ("southamerica-east1",), (("BR-SP", "Osasco"),)),
    ("South America", "santiago", "Santiago", "Chile", -33.45, -70.67, (), ("southamerica-west1",), (("CL-RM", "Santiago"),)),
    ("Asia", "tokyo", "Tokyo", "Japan", 35.68, 139.69, ("japaneast",), ("asia-northeast1",), (("JP-13", "Shinagawa-ku"),)),
    ("Asia", "seoul", "Seoul", "South Korea", 37.57, 126.98, ("koreacentral",), ("asia-northeast3",), (("KR-11", "Seoul"),)),
    ("Asia", "hong-kong", "Hong Kong", "Hong Kong SAR", 22.32, 114.17, ("eastasia",), ("asia-east2",), ()),
    ("Asia", "singapore", "Singapore", "Singapore", 1.35, 103.82, ("southeastasia",), ("asia-southeast1",), (("SG-05", "Singapore"),)),
    ("Middle East", "doha", "Doha", "Qatar", 25.29, 51.53, (), ("me-central1",), ()),
    ("Middle East", "dammam", "Dammam", "Saudi Arabia", 26.42, 50.09, (), ("me-central2",), ()),
    ("Africa", "johannesburg", "Johannesburg", "South Africa", -26.20, 28.05, ("southafricanorth",), (), (("ZA-GP", "Isando Gauteng"),)),
    ("Oceania", "sydney", "Sydney", "Australia", -33.87, 151.21, (), ("australia-southeast1",), (("AU-NSW", "Alexandria"),)),
]


def load_feeds(folder):
    azure = json.loads((folder / "azure.json").read_text(encoding="utf-8-sig"))
    azure_ranges = {
        item["name"].split(".")[1]: item["properties"]["addressPrefixes"]
        for item in azure["values"] if item["name"].startswith("AzureCloud.")
    }

    google = json.loads((folder / "google.json").read_text(encoding="utf-8-sig"))
    google_ranges = {}
    for row in google["prefixes"]:
        prefix = row.get("ipv4Prefix") or row.get("ipv6Prefix")
        google_ranges.setdefault(row["scope"], []).append(prefix)

    vultr_ranges = {}
    with (folder / "vultr.csv").open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.reader(line for line in stream if not line.startswith("#")):
            if len(row) >= 4:
                subnet, _, region, city = row[:4]
                vultr_ranges.setdefault((region, city.casefold()), []).append(subnet)

    return azure_ranges, google_ranges, vultr_ranges


def resolve_ranges(feeds, azure_names, google_names, vultr_names):
    azure, google, vultr = feeds
    records = [azure[name] for name in azure_names] + [google[name] for name in google_names]
    records += [vultr[(region, city.casefold())] for region, city in vultr_names]
    networks = {ipaddress.ip_network(cidr, strict=False) for ranges in records for cidr in ranges}
    if not networks or any(not item.is_global or item.prefixlen == 0 for item in networks):
        raise ValueError("A location has missing or non-public IP ranges")
    return networks


def intervals(networks, version):
    result = []
    ordered = sorted((int(net.network_address), int(net.broadcast_address))
                     for net in networks if net.version == version)
    for low, high in ordered:
        if result and low <= result[-1][1] + 1:
            result[-1] = (result[-1][0], max(result[-1][1], high))
        else:
            result.append((low, high))
    return result


def subtract_intervals(covered, allowed):
    index = 0
    for low, high in covered:
        while index < len(allowed) and allowed[index][1] < low:
            index += 1
        edge = low
        while index < len(allowed) and allowed[index][0] <= high:
            allow_low, allow_high = allowed[index]
            if edge < allow_low:
                yield edge, allow_low - 1
            edge = max(edge, allow_high + 1)
            if allow_high > high:
                break
            index += 1
        if edge <= high:
            yield edge, high


def prefixes(interval_list, version):
    cls = ipaddress.IPv4Address if version == 4 else ipaddress.IPv6Address
    return [str(net) for low, high in interval_list
            for net in ipaddress.summarize_address_range(cls(low), cls(high))]


def make_catalog(feeds):
    allocations = {city[1]: resolve_ranges(feeds, *city[6:]) for city in CITIES}
    assert len(allocations) == len(CITIES) and {city[0] for city in CITIES} == set(MAPS)
    networks = set().union(*allocations.values())
    covered = {v: intervals(networks, v) for v in (4, 6)}
    base = [cidr for v in covered for cidr in prefixes(covered[v], v)]
    common = set(base)

    # A shared aggregate and small per-location differences avoid embedding
    # the same six thousand networks once for each available destination.
    locations = []
    for region, key, name, country, latitude, longitude, *_ in CITIES:
        blocked, local = [], []
        for v in covered:
            keep = intervals(allocations[key], v)
            ranges = list(subtract_intervals(covered[v], keep))
            assert sum(b - a + 1 for a, b in ranges + keep) == sum(b - a + 1 for a, b in covered[v])
            blocked.extend(prefixes(ranges, v))
            local.extend(prefixes(keep, v))
        point = project(region, longitude, latitude)
        assert all(0.035 < p < 0.965 for p in point), (name, point)
        assert point[0] > 0.36 or point[1] > 0.17, (name, "overlaps region menu")
        locations.append(dict(Region=region, Id=key, Name=name, Country=country, Point=point,
                              Networks=local, Exclude=sorted(common.difference(blocked)),
                              Add=[cidr for cidr in blocked if cidr not in common]))
    return dict(Base=base, Locations=locations)


def project(region, longitude, latitude):
    lat0, lon0, width = MAPS[region]
    origin, angle, lat = map(math.radians, (lat0, longitude-lon0, latitude))
    s0, c0, sl, cl = math.sin(origin), math.cos(origin), math.sin(lat), math.cos(lat)
    k = math.sqrt(2 / max(1e-8, 1 + s0 * sl + c0 * cl * math.cos(angle))) / math.radians(width)
    x = k * cl * math.sin(angle)
    y = k * (c0 * sl - s0 * cl * math.cos(angle))
    return [round(0.5 + x, 5), round(0.5 - y * 496 / 338, 5)]


def crop(points):
    # Clip polygons just beyond the frame, leaving no artificial coastline.
    for axis, edge, sign in ((0, -0.02, 1), (0, 1.02, -1), (1, -0.02, 1), (1, 1.02, -1)):
        if not points:
            break
        output = []
        prev = points[-1]
        for p in points:
            inside = (p[axis] - edge) * sign >= 0
            if inside != ((prev[axis] - edge) * sign >= 0):
                frac = (edge - prev[axis]) / (p[axis] - prev[axis])
                output.append([round(a + frac * (b - a), 5) for a, b in zip(prev, p)])
            if inside:
                output.append(p)
            prev = p
        points = output
    return points


def make_maps(folder):
    countries, states = (json.loads((folder / f"{name}.geojson").read_text(encoding="utf-8-sig"))["features"]
                         for name in ("countries", "states"))
    maps = []
    for region, (lat, lon, width) in MAPS.items():
        land, borders = [], []
        for feature in countries:
            geo = feature["geometry"]
            if geo["type"] not in ("Polygon", "MultiPolygon"):
                continue
            polygons = geo["coordinates"] if geo["type"] == "MultiPolygon" else [geo["coordinates"]]
            for polygon in polygons:
                ring = polygon[0]
                # Drop remote polygons near the antipode before projecting them.
                if not any(abs(y - lat) < width * .61 and abs((x-lon+180) % 360 - 180) < width * 1.65
                           for x, y, *_ in ring):
                    continue
                points = crop([project(region, x, y) for x, y, *_ in ring])
                if len(points) < 3:
                    continue
                area = abs(sum(a[0]*b[1] - b[0]*a[1] for a, b in zip(points, points[1:] + points[:1])))
                if area > 0.000012:
                    land.append(points)
        outlines = {"North America": "USA", "South America": "BRA", "Oceania": "AUS"}
        for feature in states:
            if feature["properties"]["ADM0_A3"] != outlines.get(region, ""):
                continue
            geo = feature["geometry"]
            paths = [geo["coordinates"]] if geo["type"] == "LineString" else geo["coordinates"]
            for line in paths:
                points = [project(region, x, y) for x, y, *_ in line]
                if len(points) > 1 and any(0 <= x <= 1 and 0 <= y <= 1 for x, y in points):
                    borders.append(points)
        if not land:
            raise ValueError(f"No map geometry for {region}")
        maps.append(dict(Name=region, Land=land, Borders=borders))
    return maps


def write_resource(path, value):
    encoded = json.dumps(value, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
    path.write_bytes(gzip.compress(encoded, compresslevel=9, mtime=0))


def write_icon(path):
    from PIL import Image, ImageDraw

    icon = Image.new("RGBA", (256, 256))
    draw = ImageDraw.Draw(icon)
    draw.rounded_rectangle((14, 14, 242, 242), radius=52, fill="#0b1725", outline="#3484b5", width=9)
    draw.arc((61, 61, 195, 195), start=38, end=322, fill="#55c9ff", width=16)
    draw.ellipse((111, 111, 145, 145), fill="#c2f4ff")
    icon.save(path, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])


if __name__ == "__main__":
    inputs = Path(sys.argv[1])
    assets = Path(__file__).with_name("Assets")
    assets.mkdir(exist_ok=True)
    catalog = make_catalog(load_feeds(inputs))
    regions = make_maps(inputs)
    write_resource(assets / "Catalog.json.gz", catalog)
    write_resource(assets / "Regions.json.gz", regions)
    write_icon(assets / "CodServerFilter.ico")
    print(f"{len(catalog['Locations'])} selectable areas, {len(regions)} regional maps")
