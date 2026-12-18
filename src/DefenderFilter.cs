using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace CodServerFilter
{
    internal enum FilterResult
    {
        Success = 0,
        InvalidSelection,
        RequiresAdministrator,
        DefenderOff,
        ManagedPolicy,
        InProgress,
        FirewallError,
        Cancelled,
        VerificationFailed
    }

    internal sealed class FilterState
    {
        internal bool DefenderEnabled;
        internal int Profiles;
        internal int DisabledProfiles;
        internal bool Managed;
        internal bool GroupEnabled;
        internal bool Malformed;
        internal string ReadError;
        internal int ActiveRules;
        internal int ExpectedRules;
        internal HashSet<string> Overlap = new HashSet<string>();
        internal string LocationId;
        internal string GamePath;

        internal bool Ready
        {
            get
            {
                return ReadError == null && DefenderEnabled && !Managed && GroupEnabled && !Malformed &&
                    ExpectedRules > 0 && ActiveRules == ExpectedRules && GameFiles.IsGame(GamePath);
            }
        }

        internal bool Matches(ServerLocation location, string game)
        {
            return Ready && location != null && LocationId == location.Id &&
                String.Equals(GamePath, game, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static class DefenderFilter
    {
        private const string Group = "CodServerFilter";
        private const string RuleDescription = "CodServerFilter ";
        private const int Udp = 17;
        private const int Outbound = 2;
        private const int Block = 0;
        private const int AllProfiles = Int32.MaxValue;
        private const int AddressesPerRule = 600;

        internal static FilterState GetState(ServerLocation[] locations, string game)
        {
            return Inspect(NewPolicy(), locations, game);
        }

        internal static FilterState Inspect(object rawPolicy, ServerLocation[] locations, string game)
        {
            dynamic policy = rawPolicy;
            var state = new FilterState { Profiles = policy.CurrentProfileTypes };
            state.DisabledProfiles = DisabledProfiles(rawPolicy, state.Profiles);
            state.DefenderEnabled = state.Profiles != 0 && state.DisabledProfiles == 0;
            state.Managed = (int)policy.LocalPolicyModifyState == 1;
            var otherBlocks = new NetworkOverlap();
            var addresses = new List<string>();
            foreach (dynamic rule in (IEnumerable)policy.Rules)
            {
                if (!(bool)rule.Enabled) continue;
                if (!String.Equals((string)rule.Grouping, Group, StringComparison.Ordinal))
                {
                    if (!String.IsNullOrEmpty(game) && (int)rule.Direction == Outbound &&
                        (int)rule.Action == Block && ((int)rule.Protocol == Udp || (int)rule.Protocol == 256) &&
                        ((int)rule.Profiles & state.Profiles) != 0 &&
                        String.Equals((string)rule.ApplicationName, game, StringComparison.OrdinalIgnoreCase))
                        otherBlocks.Add((string)rule.RemoteAddresses);
                    continue;
                }
                string path = rule.ApplicationName;
                string description = rule.Description;
                string id = description != null && description.StartsWith(RuleDescription, StringComparison.Ordinal)
                    ? description.Substring(RuleDescription.Length) : null;
                if (state.ActiveRules == 0)
                {
                    state.GamePath = path;
                    state.LocationId = id;
                }
                state.ActiveRules++;
                if (id == null || state.LocationId != id ||
                    !String.Equals(path, state.GamePath, StringComparison.OrdinalIgnoreCase) ||
                    !IsGameBlock(rule))
                    state.Malformed = true;
                addresses.Add((string)rule.RemoteAddresses);
            }
            state.Overlap = otherBlocks.Find(locations);
            if (state.ActiveRules > 0)
            {
                var location = locations.FirstOrDefault(item => item.Id == state.LocationId);
                state.ExpectedRules = AddressBatches(location).Length;
                if (!state.Malformed && !AddressesMatch(location, addresses)) state.Malformed = true;
                state.GroupEnabled = state.Profiles != 0;
                foreach (int profile in new[] { 1, 2, 4 })
                    if ((state.Profiles & profile) != 0 && !(bool)policy.IsRuleGroupEnabled(profile, Group))
                        state.GroupEnabled = false;
            }
            return state;
        }

        internal static FilterResult Write(ServerLocation selection, string game)
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(identity);
                if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
                    return FilterResult.RequiresAdministrator;
            }
            if (selection != null && !GameFiles.IsGame(game)) return FilterResult.InvalidSelection;

            using (var mutex = new Mutex(false, @"Global\CodServerFilter.Rules"))
            {
                bool acquired = false;
                try
                {
                    try { acquired = mutex.WaitOne(0); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired) return FilterResult.InProgress;

                    dynamic policy = NewPolicy();
                    if (selection != null)
                    {
                        int profiles = policy.CurrentProfileTypes;
                        if (profiles == 0 || DisabledProfiles((object)policy, profiles) != 0)
                            return FilterResult.DefenderOff;
                        if ((int)policy.LocalPolicyModifyState == 1) return FilterResult.ManagedPolicy;
                    }
                    ReplaceGroup(policy.Rules, selection, game);
                    return FilterResult.Success;
                }
                catch (COMException error)
                {
                    return error.ErrorCode == unchecked((int)0x80070005)
                        ? FilterResult.RequiresAdministrator : (FilterResult)error.ErrorCode;
                }
                catch (InvalidOperationException)
                {
                    return FilterResult.VerificationFailed;
                }
                catch (Exception)
                {
                    return FilterResult.FirewallError;
                }
                finally { if (acquired) mutex.ReleaseMutex(); }
            }
        }

        internal static string[] AddressBatches(ServerLocation location)
        {
            if (location == null) return new string[0];
            var batches = new List<string>();
            for (int start = 0; start < location.Blocked.Length; start += AddressesPerRule)
            {
                int count = Math.Min(AddressesPerRule, location.Blocked.Length - start);
                batches.Add(String.Join(",", location.Blocked, start, count));
            }
            return batches.ToArray();
        }

        private static bool IsGameBlock(dynamic rule)
        {
            return (int)rule.Protocol == Udp && (int)rule.Direction == Outbound && (int)rule.Action == Block &&
                (int)rule.Profiles == AllProfiles && (string)rule.LocalAddresses == "*" &&
                (string)rule.LocalPorts == "*" && (string)rule.RemotePorts == "*" &&
                String.Equals((string)rule.InterfaceTypes, "All", StringComparison.OrdinalIgnoreCase);
        }

        private static bool AddressesMatch(ServerLocation location, List<string> actual)
        {
            var requested = AddressBatches(location);
            if (actual.Count != requested.Length) return false;
            if (actual.Count == 0) return location == null;
            if (actual.Any(value => String.IsNullOrEmpty(value) || value == "*")) return false;

            // Windows normalizes IPv4 masks and ordering. Use an uninstalled rule as a parser.
            dynamic parser = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", true));
            var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string batch in requested)
            {
                parser.RemoteAddresses = batch;
                expected.UnionWith(((string)parser.RemoteAddresses).Split(','));
            }
            return expected.SetEquals(actual.SelectMany(value => value.Split(',')));
        }

        private static void ReplaceGroup(dynamic rules, ServerLocation location, string game)
        {
            var old = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (dynamic rule in (IEnumerable)rules)
                if (String.Equals((string)rule.Grouping, Group, StringComparison.Ordinal))
                    old.Add((string)rule.Name, (bool)rule.Enabled);

            var staged = new List<string>();
            var changed = new List<string>();
            try
            {
                string generation = Group + " " + Guid.NewGuid().ToString("N");
                foreach (string addresses in AddressBatches(location))
                {
                    dynamic rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", true));
                    string name = generation + " " + (staged.Count + 1).ToString(CultureInfo.InvariantCulture);
                    rule.Name = name;
                    rule.Description = RuleDescription + location.Id;
                    rule.Grouping = Group;
                    rule.Direction = Outbound;
                    rule.Action = Block;
                    rule.Protocol = Udp;
                    rule.RemoteAddresses = addresses;
                    rule.ApplicationName = Path.GetFullPath(game);
                    rule.Profiles = AllProfiles;
                    rule.Enabled = false;
                    rules.Add(rule);
                    staged.Add(name);
                }

                foreach (var name in staged) rules.Item(name).Enabled = true;
                foreach (var entry in old.Where(entry => entry.Value))
                {
                    rules.Item(entry.Key).Enabled = false;
                    changed.Add(entry.Key);
                }

                var active = new HashSet<string>(StringComparer.Ordinal);
                var remote = new List<string>();
                foreach (dynamic rule in (IEnumerable)rules)
                {
                    if (String.Equals((string)rule.Grouping, Group, StringComparison.Ordinal) && (bool)rule.Enabled)
                    {
                        if (location == null || !IsGameBlock(rule) ||
                            !String.Equals((string)rule.ApplicationName, game, StringComparison.OrdinalIgnoreCase) ||
                            (string)rule.Description != RuleDescription + location.Id)
                            throw new InvalidOperationException("Unexpected firewall rule settings.");
                        remote.Add((string)rule.RemoteAddresses);
                        active.Add((string)rule.Name);
                    }
                }
                if (!active.SetEquals(staged) || !AddressesMatch(location, remote))
                    throw new InvalidOperationException("The active rules do not match the selection.");
            }
            catch
            {
                foreach (var name in changed)
                {
                    try { rules.Item(name).Enabled = true; }
                    catch (COMException) { }
                }
                foreach (var name in staged) TryRemove(rules, name);
                throw;
            }

            foreach (var name in old.Keys) TryRemove(rules, name);
        }

        private static void TryRemove(dynamic rules, string name)
        {
            try { rules.Remove(name); }
            catch (COMException) { }
        }

        private static object NewPolicy()
        {
            return Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true));
        }

        private static int DisabledProfiles(object rawPolicy, int current)
        {
            int disabled = 0;
            foreach (int profile in new[] { 1, 2, 4 })
            {
                if ((current & profile) != 0 && !(bool)rawPolicy.GetType().InvokeMember(
                    "FirewallEnabled", BindingFlags.GetProperty, null, rawPolicy, new object[] { profile }))
                    disabled |= profile;
            }
            return disabled;
        }
    }
}
