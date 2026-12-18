using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CodServerFilter
{
    internal static class GameFiles
    {
        private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private static readonly string SettingsDirectory =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodServerFilter");
        private static readonly string PathFile = Path.Combine(SettingsDirectory, "game.txt");

        internal static bool IsGame(string path)
        {
            return !String.IsNullOrWhiteSpace(path) && File.Exists(path) &&
                String.Equals(Path.GetFileName(path), "cod.exe", StringComparison.OrdinalIgnoreCase);
        }

        internal static void Remember(string path)
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                File.WriteAllText(PathFile, path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static string Find()
        {
            try
            {
                if (File.Exists(PathFile))
                {
                    var saved = File.ReadAllText(PathFile).Trim();
                    if (IsGame(saved)) return saved;
                }

                var candidates = FindSteam().Concat(FindRegisteredGames())
                    .Where(IsGame).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                return candidates.Length == 1 ? candidates[0] : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static IEnumerable<string> FindSteam()
        {
            var locations = new List<string>();
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                if (key != null) locations.Add(key.GetValue("SteamPath") as string);
            using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
                if (key != null) locations.Add(key.GetValue("InstallPath") as string);
            locations.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));

            var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var steam in locations.Where(Directory.Exists))
            {
                libraries.Add(steam);
                var folders = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(folders)) continue;
                foreach (Match match in Regex.Matches(File.ReadAllText(folders), @"(?im)^\s*""path""\s*""([^""]+)"""))
                    libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
            }

            foreach (var library in libraries)
            {
                var steamapps = Path.Combine(library, "steamapps");
                var manifest = Path.Combine(steamapps, "appmanifest_1938090.acf");
                if (!File.Exists(manifest)) continue;
                var directory = Regex.Match(File.ReadAllText(manifest), @"(?im)^\s*""installdir""\s*""([^""]+)""");
                if (directory.Success)
                {
                    var root = Path.Combine(steamapps, "common", directory.Groups[1].Value);
                    foreach (var candidate in GamePaths(root)) yield return candidate;
                }
            }
        }

        private static IEnumerable<string> FindRegisteredGames()
        {
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (var branch in new[] { Uninstall, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                {
                    using (var installed = hive.OpenSubKey(branch))
                    {
                        if (installed == null) continue;
                        foreach (var name in installed.GetSubKeyNames())
                        {
                            using (var entry = installed.OpenSubKey(name))
                            {
                                if (entry == null) continue;
                                var product = entry.GetValue("DisplayName") as string;
                                var root = entry.GetValue("InstallLocation") as string;
                                if (String.IsNullOrWhiteSpace(root) ||
                                    product == null || !product.StartsWith("Call of Duty", StringComparison.OrdinalIgnoreCase))
                                    continue;
                                foreach (var candidate in GamePaths(Environment.ExpandEnvironmentVariables(root.Trim('"'))))
                                    yield return candidate;
                            }
                        }
                    }
                }
            }
        }

        private static IEnumerable<string> GamePaths(string root)
        {
            yield return Path.Combine(root, "cod.exe");
            yield return Path.Combine(root, "_retail_", "cod.exe");
            yield return Path.Combine(root, "Content", "cod.exe");
        }
    }
}
