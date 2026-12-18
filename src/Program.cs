using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("CodServerFilter")]
[assembly: AssemblyProduct("CodServerFilter")]
[assembly: AssemblyDescription("Call of Duty server filter for Windows")]
[assembly: AssemblyCompany("illogic")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace CodServerFilter
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length != 0) return HandleFirewallCommand(args);

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new FilterWindow(Catalog.ReadLocations(), Catalog.ReadMaps()));
                return 0;
            }
            catch (Exception error)
            {
                if (args.Length != 0) return (int)FilterResult.FirewallError;
                MessageBox.Show("Could not start the app (0x" + error.HResult.ToString("X8") + ").",
                    "CoD Server Filter", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int HandleFirewallCommand(string[] args)
        {
            if (args.Length == 1 && args[0] == "--off")
                return (int)DefenderFilter.Write(null, null);
            if (args.Length != 3 || args[0] != "--on" || !GameFiles.IsGame(args[2]))
                return (int)FilterResult.InvalidSelection;

            var selection = Catalog.ReadLocations().FirstOrDefault(location => location.Id == args[1]);
            if (selection == null) return (int)FilterResult.InvalidSelection;
            return (int)DefenderFilter.Write(selection, Path.GetFullPath(args[2]));
        }

        internal static FilterResult RequestFirewallChange(ServerLocation selection, string game)
        {
            try
            {
                var info = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = selection == null ? "--off" : "--on " + selection.Id + " \"" + game + "\"",
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var process = Process.Start(info))
                {
                    if (process == null) return FilterResult.FirewallError;
                    process.WaitForExit();
                    return (FilterResult)process.ExitCode;
                }
            }
            catch (Win32Exception error)
            {
                if (error.NativeErrorCode == 1223) return FilterResult.Cancelled;
                if (error.NativeErrorCode == 5 || error.NativeErrorCode == 740)
                    return FilterResult.RequiresAdministrator;
                return (FilterResult)(unchecked((int)0x80070000) | (error.NativeErrorCode & 0xFFFF));
            }
        }
    }
}
