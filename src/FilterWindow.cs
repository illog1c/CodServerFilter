using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodServerFilter
{
    internal sealed class FilterWindow : Form
    {
        private static readonly Color Ink = Color.FromArgb(12, 19, 30);
        private static readonly Color PanelColor = Color.FromArgb(22, 33, 48);
        private static readonly Color BorderColor = Color.FromArgb(57, 86, 109);
        private static readonly Color PrimaryText = Color.FromArgb(229, 239, 249);
        private static readonly Color QuietText = Color.FromArgb(172, 199, 222);
        private static readonly Color Accent = Color.FromArgb(123, 212, 252);
        private const string Purpose = "Designed to uphold the competitive integrity of the game by ensuring fair and reliable network conditions, allowing all players to compete with acceptable latency.";

        private readonly ServerLocation[] locations;
        private readonly ServerMap map;
        private readonly MapRegion[] regions;
        private readonly Button region;
        private readonly ContextMenuStrip regionMenu;
        private readonly Dictionary<string, ServerLocation> choices = new Dictionary<string, ServerLocation>();
        private readonly Button server;
        private readonly ContextMenuStrip serverMenu;
        private readonly Label country;
        private readonly Label path;
        private readonly Label actionMessage;
        private readonly Button apply;
        private readonly Button disable;
        private readonly Button chooseFile;
        private readonly FilterIndicator indicator;
        private readonly ToolTip tooltips = new ToolTip();
        private FilterState current;
        private ServerLocation selectedServer;
        private string game;
        private bool busy;

        internal FilterWindow(ServerLocation[] locations, MapRegion[] regions)
        {
            this.locations = locations;
            this.regions = regions;
            SuspendLayout();
            Text = "CoD Server Filter";
            AccessibleName = Text;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(ScreenLayout.Width, ScreenLayout.Height);
            BackColor = Ink;
            ForeColor = PrimaryText;
            Font = Mono(9f);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

            var header = new Panel { Bounds = new Rectangle(1, 1, 762, 56), BackColor = Color.Transparent };
            header.MouseDown += DragWindow;
            var mark = TextLabel("///", 17, 9, 44, 36, Accent, Mono(15f, true));
            mark.MouseDown += DragWindow;
            header.Controls.Add(mark);
            var title = TextLabel(Text, 62, 9, 325, 36, PrimaryText, Mono(15.5f, true));
            title.MouseDown += DragWindow;
            header.Controls.Add(title);
            var minimize = HeaderButton("−", "Minimize", 666);
            minimize.Click += delegate { WindowState = FormWindowState.Minimized; };
            header.Controls.Add(minimize);
            var close = HeaderButton("×", "Close", 707);
            close.Click += delegate { Close(); };
            header.Controls.Add(close);
            Controls.Add(header);

            map = new ServerMap() { Bounds = new Rectangle(17, 66, 496, 338), TabStop = false };
            map.SelectionRequested += SelectServer;
            region = Selector("Region", 11, 11, 157);
            region.TabIndex = 0;
            region.BackColor = Color.FromArgb(16, 32, 49);
            regionMenu = NewMenu();
            foreach (var area in regions)
            {
                var item = MenuItem(area.Name);
                item.Click += delegate { SelectRegion(area); };
                regionMenu.Items.Add(item);
            }
            region.Click += delegate { OpenMenu(regionMenu, region); };
            map.Controls.Add(region);
            Controls.Add(map);

            var settings = new Panel { Bounds = new Rectangle(527, 66, 220, 338), BackColor = PanelColor };
            settings.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (var pen = new Pen(BorderColor))
                    e.Graphics.DrawRectangle(pen, 0, 0, settings.Width - 1, settings.Height - 1);
            };
            settings.Controls.Add(Section("Server", 14));

            server = Selector("Server location", 15, 40, 190);
            server.TabIndex = 0;
            serverMenu = NewMenu();
            server.Click += delegate { OpenMenu(serverMenu, server); };
            settings.Controls.Add(server);
            country = TextLabel("", 15, 73, 190, 24, QuietText, Mono(10f));
            settings.Controls.Add(country);
            settings.Controls.Add(Rule(15, 111, 190));

            settings.Controls.Add(Section("Filter status", 123));
            indicator = new FilterIndicator { Bounds = new Rectangle(15, 153, 190, 40), AccessibleName = "Filter status" };
            settings.Controls.Add(indicator);

            apply = ActionButton("Enable", 15, 207, 91, true);
            apply.TabIndex = 1;
            apply.Click += async delegate { await ChangeFilter(true); };
            settings.Controls.Add(apply);
            disable = ActionButton("Disable", 114, 207, 91, false);
            disable.TabIndex = 2;
            disable.Click += async delegate { await ChangeFilter(false); };
            settings.Controls.Add(disable);
            settings.Controls.Add(Rule(15, 265, 190));

            settings.Controls.Add(Section("Game", 273));
            path = TextLabel("", 15, 297, 112, 30, PrimaryText, Mono(10f, true));
            path.AutoEllipsis = true;
            settings.Controls.Add(path);
            chooseFile = ActionButton("Browse", 128, 297, 77, false);
            chooseFile.Height = 30;
            chooseFile.TabIndex = 3;
            chooseFile.Click += delegate { ChooseGame(); };
            settings.Controls.Add(chooseFile);
            Controls.Add(settings);

            actionMessage = TextLabel("", 18, 407, 728, 23, QuietText, Mono(9.5f));
            actionMessage.TextAlign = ContentAlignment.MiddleCenter;
            actionMessage.AutoEllipsis = true;
            Controls.Add(actionMessage);
            var purpose = TextLabel(Purpose, 32, 429, 700, 56, PrimaryText, Mono(10f, true));
            purpose.TextAlign = ContentAlignment.MiddleCenter;
            Controls.Add(purpose);
            var signature = TextLabel("Made by illogic", 17, 487, 730, 21, QuietText,
                Mono(9f));
            signature.TextAlign = ContentAlignment.MiddleCenter;
            Controls.Add(signature);

            game = GameFiles.Find();
            RefreshState();
            var initial = locations.FirstOrDefault(location => location.Id == current.LocationId)
                ?? locations.FirstOrDefault(location => location.Id == "milano") ?? locations[0];
            SelectRegion(regions.First(area => area.Name == initial.Region), initial);
            UpdateGame();
            ResetMessage();
            ScreenLayout.Finish(this);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var background = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(19, 30, 45), Ink, LinearGradientMode.Vertical))
                e.Graphics.FillRectangle(background, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            double scale = ClientSize.Width / (double)ScreenLayout.Width;
            using (var border = new Pen(BorderColor))
            using (var highlight = new Pen(Accent, 2f))
            {
                e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
                e.Graphics.DrawLine(border, (int)(17 * scale), (int)(56 * scale),
                    ClientSize.Width - (int)(17 * scale), (int)(56 * scale));
                e.Graphics.DrawLine(highlight, (int)(18 * scale), (int)(56 * scale),
                    (int)(63 * scale), (int)(56 * scale));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tooltips.Dispose();
                if (serverMenu != null) serverMenu.Dispose();
                if (regionMenu != null) regionMenu.Dispose();
            }
            base.Dispose(disposing);
        }

        private void RefreshState()
        {
            try { current = DefenderFilter.GetState(locations, game); }
            catch (Exception error)
            {
                current = new FilterState { ReadError = "0x" + error.HResult.ToString("X8") };
                indicator.SetState("Unverified", false, true);
                UpdateActions();
                return;
            }

            if (game == null && GameFiles.IsGame(current.GamePath))
                game = current.GamePath;

            var active = locations.FirstOrDefault(location => location.Id == current.LocationId);
            bool ready = current.Matches(active, game);
            string label = ready ? "ON · " + active.Name :
                !current.DefenderEnabled ? (current.ActiveRules > 0 ? "Paused" : "Firewall off") :
                current.Managed ? "Managed" : current.ActiveRules > 0 ? "Check rules" : "OFF";
            indicator.SetState(label, ready, !ready && label != "OFF");
            UpdateActions();
        }

        private void UpdateActions()
        {
            apply.Enabled = !busy;
            disable.Enabled = !busy && (current.ActiveRules > 0 || current.ReadError != null);
            chooseFile.Enabled = !busy;
            region.Enabled = !busy;
            server.Enabled = !busy;
            map.Enabled = !busy;
        }

        private void UpdateGame()
        {
            path.Text = GameFiles.IsGame(game) ? "cod.exe" : "Not set";
            tooltips.SetToolTip(path, game);
            chooseFile.Text = GameFiles.IsGame(game) ? "Change" : "Browse";
        }

        private void SelectRegion(MapRegion area, ServerLocation initial = null)
        {
            if (busy) return;
            var servers = locations.Where(x => x.Region == area.Name).ToArray();
            if (servers.Length == 0) return;
            region.Text = area.Name;
            region.AccessibleDescription = area.Name;
            map.ShowRegion(area, servers);

            while (serverMenu.Items.Count != 0) serverMenu.Items[0].Dispose();
            foreach (var location in servers.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var item = MenuItem(location.Name);
                item.Click += delegate { SelectServer(location); };
                serverMenu.Items.Add(item);
            }
            ServerLocation last;
            if (initial == null && choices.TryGetValue(area.Name, out last)) initial = last;
            SelectServer(initial ?? servers[0]);
        }

        private void SelectServer(ServerLocation location)
        {
            if (busy || location.Region != region.Text) return;
            choices[location.Region] = location;
            selectedServer = location;
            server.Text = location.Name;
            server.AccessibleDescription = location.Name + ", " + location.Country;
            country.Text = location.Country;
            map.Selected = location;
            ResetMessage();
        }

        private static ContextMenuStrip NewMenu()
        {
            return new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new MenuColors()),
                ShowImageMargin = false,
                ShowCheckMargin = false,
                AutoSize = true,
                Font = Mono(10f, true)
            };
        }

        private static ToolStripMenuItem MenuItem(string name)
        {
            return new ToolStripMenuItem(name)
            {
                ForeColor = PrimaryText,
                Padding = new Padding(6, (int)(3 * ScreenLayout.Factor), 6, (int)(3 * ScreenLayout.Factor))
            };
        }

        private static void OpenMenu(ContextMenuStrip menu, Button source)
        {
            foreach (ToolStripMenuItem item in menu.Items)
            {
                item.ForeColor = item.Text == source.Text ? Accent : PrimaryText;
                item.BackColor = item.Text == source.Text ? Color.FromArgb(25, 50, 72) : PanelColor;
            }
            menu.MinimumSize = new Size(source.Width, 0);
            menu.Show(source, new Point(0, source.Height + 2));
        }

        private static Button Selector(string name, int left, int top, int width)
        {
            var button = ActionButton("", left, top, width, false);
            button.Height = 32;
            button.Font = Mono(10.5f, true);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Padding = new Padding(7, 0, 20, 0);
            button.AccessibleName = name;
            button.Paint += DrawServerArrow;
            return button;
        }

        private bool ChooseGame()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Select cod.exe",
                Filter = "Call of Duty (cod.exe)|cod.exe",
                CheckFileExists = true,
                RestoreDirectory = true,
                FileName = "cod.exe"
            })
            {
                if (game != null) dialog.InitialDirectory = System.IO.Path.GetDirectoryName(game);
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                if (!GameFiles.IsGame(dialog.FileName))
                {
                    SetMessage("Select cod.exe in your Call of Duty folder.", true);
                    return false;
                }
                game = System.IO.Path.GetFullPath(dialog.FileName);
                GameFiles.Remember(game);
                RefreshState();
                UpdateGame();
                ResetMessage();
                return true;
            }
        }

        private async Task ChangeFilter(bool enable)
        {
            if (busy) return;
            RefreshState();
            if (enable && (current.ReadError != null || !current.DefenderEnabled || current.Managed))
            {
                ResetMessage();
                return;
            }
            if (enable && !GameFiles.IsGame(game) && !ChooseGame()) return;

            var location = enable ? selectedServer : null;
            var gamePath = game;
            busy = true;
            UpdateActions();
            SetMessage("Confirm the Windows administrator prompt.", false);
            try
            {
                var result = await Task.Run(delegate { return Program.RequestFirewallChange(location, gamePath); });
                if (IsDisposed) return;
                RefreshState();
                UpdateGame();
                if (result != FilterResult.Success) SetMessage(MessageFor(result), true);
                else if (current.ReadError != null || (enable
                    ? !current.Matches(location, gamePath) : current.ActiveRules != 0))
                    SetMessage("Windows could not verify the firewall rules. Check the game path and try again.", true);
                else if (enable) ResetMessage();
                else SetMessage("Filter disabled.", false);
            }
            catch (Exception error)
            {
                if (!IsDisposed) SetMessage("Windows interrupted the operation (0x" + error.HResult.ToString("X8") + ").", true);
            }
            finally
            {
                busy = false;
                if (!IsDisposed) UpdateActions();
            }
        }

        private void ResetMessage()
        {
            if (current.ReadError != null)
                SetMessage("Could not read Windows Firewall (" + current.ReadError + ").", true);
            else if (!current.DefenderEnabled)
                SetMessage(MessageFor(FilterResult.DefenderOff), true);
            else if (current.Managed)
                SetMessage(MessageFor(FilterResult.ManagedPolicy), true);
            else if (current.ActiveRules > 0 && !current.Matches(locations.FirstOrDefault(x => x.Id == current.LocationId), game))
                SetMessage("Check the path to cod.exe and click Enable to refresh the rules.", true);
            else if (current.Overlap.Contains(selectedServer.Id))
                SetMessage("Other firewall rules may block " + selectedServer.Name + " for cod.exe.", true);
            else if (current.ActiveRules > 0 && current.LocationId != selectedServer.Id)
                SetMessage("Click Enable to switch to " + selectedServer.Name + ".", false);
            else if (current.ActiveRules > 0)
                SetMessage("The filter stays active when you close the app.", false);
            else SetMessage(String.Empty, false);
        }

        private void SetMessage(string message, bool attention)
        {
            actionMessage.Text = message;
            actionMessage.ForeColor = attention ? Accent : QuietText;
            tooltips.SetToolTip(actionMessage, message);
        }

        private static string MessageFor(FilterResult result)
        {
            switch (result)
            {
                case FilterResult.Cancelled: return "Operation cancelled.";
                case FilterResult.InvalidSelection: return "Check the selected server and the path to cod.exe.";
                case FilterResult.RequiresAdministrator: return "Windows requires administrator approval.";
                case FilterResult.DefenderOff: return "Enable Windows Defender Firewall for the active network profile.";
                case FilterResult.ManagedPolicy: return "Windows policy prevents local firewall changes.";
                case FilterResult.InProgress: return "A filter update is already in progress.";
                case FilterResult.VerificationFailed: return "The installed rules do not match the selected server.";
                case FilterResult.FirewallError: return "Windows could not update the firewall rules.";
                default: return "Windows Firewall error (0x" + ((int)result).ToString("X8") + ").";
            }
        }

        private static void DrawServerArrow(object sender, PaintEventArgs e)
        {
            var button = (Button)sender;
            float scale = button.Height / 32f;
            var center = new PointF(button.Width - 15f * scale, button.Height / 2f);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(QuietText, 1.15f * scale))
                e.Graphics.DrawLines(pen, new[] {
                    new PointF(center.X - 3.5f * scale, center.Y - 1.5f * scale),
                    new PointF(center.X, center.Y + 2f * scale),
                    new PointF(center.X + 3.5f * scale, center.Y - 1.5f * scale)
                });
        }

        private static Button HeaderButton(string text, string name, int left)
        {
            var button = new Button
            {
                Text = text, AccessibleName = name, TabStop = false, Bounds = new Rectangle(left, 9, 40, 36),
                Font = Mono(13f), BackColor = Color.FromArgb(19, 30, 45),
                ForeColor = QuietText, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(30, 59, 83);
            return button;
        }

        private static Button ActionButton(string text, int x, int y, int width, bool primary)
        {
            var button = new Button
            {
                Bounds = new Rectangle(x, y, width, 35), Text = text,
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                Font = Mono(10f, true),
                BackColor = primary ? Accent : Color.FromArgb(25, 45, 64),
                ForeColor = primary ? Color.FromArgb(7, 24, 34) : PrimaryText
            };
            button.FlatAppearance.BorderColor = primary ? Accent : BorderColor;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(160, 233, 255) : Color.FromArgb(32, 63, 89);
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(77, 175, 220) : PanelColor;
            button.Paint += delegate(object sender, PaintEventArgs e)
            {
                if (button.Enabled) return;
                e.Graphics.Clear(Color.FromArgb(18, 34, 50));
                using (var border = new Pen(Color.FromArgb(44, 71, 94)))
                    e.Graphics.DrawRectangle(border, 0, 0, button.Width - 1, button.Height - 1);
                TextRenderer.DrawText(e.Graphics, button.Text, button.Font, button.ClientRectangle,
                    Color.FromArgb(131, 167, 193), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            return button;
        }

        private static Label TextLabel(string text, int x, int y, int width, int height, Color color, Font font)
        {
            return new Label
            {
                Text = text, Bounds = new Rectangle(x, y, width, height), BackColor = Color.Transparent,
                ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, Font = font
            };
        }

        private static Font Mono(float size, bool bold = false)
        {
            return ScreenLayout.Typeface("Consolas", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        private static Label Section(string text, int top)
        {
            return TextLabel("/// " + text, 15, top, 190, 22, QuietText, Mono(10f, true));
        }

        private static Control Rule(int x, int y, int width)
        {
            return new Panel { Bounds = new Rectangle(x, y, width, 1), BackColor = BorderColor };
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
        }

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        private sealed class MenuColors : ProfessionalColorTable
        {
            public override Color MenuBorder { get { return BorderColor; } }
            public override Color MenuItemBorder { get { return Color.FromArgb(70, 135, 174); } }
            public override Color MenuItemSelected { get { return Color.FromArgb(29, 68, 96); } }
            public override Color ToolStripDropDownBackground { get { return PanelColor; } }
            public override Color ImageMarginGradientBegin { get { return PanelColor; } }
            public override Color ImageMarginGradientMiddle { get { return PanelColor; } }
            public override Color ImageMarginGradientEnd { get { return PanelColor; } }
        }

        private sealed class FilterIndicator : Control
        {
            private bool active;
            private bool attention;

            internal FilterIndicator()
            {
                Font = Mono(10f, true);
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer, true);
            }

            internal void SetState(string label, bool enabled, bool warning)
            {
                Text = label;
                AccessibleDescription = label;
                active = enabled;
                attention = warning;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var frame = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var background = new SolidBrush(Color.FromArgb(18, 38, 57)))
                using (var border = new Pen(active ? Color.FromArgb(70, 139, 179) : BorderColor))
                using (var dot = new SolidBrush(active || attention ? Accent : Color.FromArgb(135, 176, 204)))
                {
                    g.FillRectangle(background, frame);
                    g.DrawRectangle(border, frame);
                    float diameter = Math.Max(6, Height * 0.16f);
                    g.FillEllipse(dot, Height * 0.29f, (Height - diameter) / 2, diameter, diameter);
                }
                int inset = (int)Math.Round(Height * 0.62f);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(inset, 0, Width - inset - 5, Height),
                    active ? Accent : PrimaryText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }
    }
}
