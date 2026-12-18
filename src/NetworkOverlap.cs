using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace CodServerFilter
{
    // Read-only comparison. Windows returns dotted masks for IPv4, prefix
    // lengths for IPv6 and sometimes explicit start-end ranges.
    internal sealed class NetworkOverlap
    {
        private readonly List<Interval> ranges = new List<Interval>();
        private bool wildcard;

        private sealed class Interval
        {
            public byte[] Start;
            public byte[] End;
        }

        internal void Add(string addresses)
        {
            if (String.IsNullOrEmpty(addresses)) return;
            foreach (string value in addresses.Split(','))
            {
                if (value == "*") { wildcard = true; break; }
                var interval = Parse(value.Trim());
                if (interval != null) ranges.Add(interval);
            }
        }

        internal HashSet<string> Find(ServerLocation[] locations)
        {
            var matches = new HashSet<string>();
            if (wildcard) return new HashSet<string>(locations.Select(x => x.Id));
            if (ranges.Count == 0) return matches;
            ranges.Sort((a, b) => Compare(a.Start, b.Start));
            // A prefix maximum preserves overlaps when one subnet contains another.
            for (int i = 1; i < ranges.Count; i++)
                if (Compare(ranges[i].End, ranges[i-1].End) < 0) ranges[i].End = ranges[i-1].End;
            foreach (var location in locations)
                if (location.Networks.Any(Intersects)) matches.Add(location.Id);
            return matches;
        }

        private bool Intersects(string subnet)
        {
            var target = Parse(subnet);
            if (target == null) return false;
            int low = 0, high = ranges.Count;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (Compare(ranges[mid].Start, target.End) <= 0) low = mid + 1;
                else high = mid;
            }
            return low > 0 && Compare(ranges[low - 1].End, target.Start) >= 0;
        }

        private static int Compare(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return a.Length - b.Length;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return a[i] - b[i];
            return 0;
        }

        private static Interval Parse(string text)
        {
            string[] parts = text.Split('/', '-');
            IPAddress ip, other;
            if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out ip)) return null;
            byte[] start = ip.GetAddressBytes();
            if (parts.Length == 1) return new Interval { Start = start, End = start };
            if (text.Contains("-"))
            {
                if (!IPAddress.TryParse(parts[1], out other) || other.AddressFamily != ip.AddressFamily) return null;
                return new Interval { Start = start, End = other.GetAddressBytes() };
            }
            byte[] mask = null, end = new byte[start.Length];
            int bits;
            if (!Int32.TryParse(parts[1], out bits))
            {
                if (!IPAddress.TryParse(parts[1], out other) || other.AddressFamily != ip.AddressFamily) return null;
                mask = other.GetAddressBytes();
            }
            if (bits < 0 || bits > start.Length * 8) return null;
            for (int i = 0; i < start.Length; i++)
            {
                int count = Math.Min(8, Math.Max(0, bits - 8 * i));
                int m = mask == null ? 256 - (1 << (8 - count)) : mask[i];
                start[i] = (byte)(start[i] & m);
                end[i] = (byte)(start[i] | (255 - m));
            }
            return new Interval { Start = start, End = end };
        }
    }
}
