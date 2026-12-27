using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace RogBatteryTray
{
    internal sealed class TrayApplication : ApplicationContext
    {
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem threshold20Item;
        private readonly ToolStripMenuItem threshold15Item;
        private readonly ToolStripMenuItem threshold25Item;
        private readonly ToolStripMenuItem threshold30Item;
        private readonly ToolStripMenuItem threshold10Item;
        private readonly ToolStripMenuItem startupItem;
        private readonly System.Windows.Forms.Timer timer;
        private readonly SynchronizationContext context;
        private readonly StatusForm statusForm;
        private AppSettings settings;
        private int queryInProgress;
        private int lastPercent = -1;
        private bool lastCharging;
        private BatteryResult lastResult;
        private bool lowWarningActive;
        private Icon currentIcon;
        private bool exiting;

        public TrayApplication()
        {
            settings = SettingsStore.Load();
            context = SynchronizationContext.Current;
            if (context == null)
            {
                WindowsFormsSynchronizationContext.AutoInstall = true;
                context = new WindowsFormsSynchronizationContext();
            }

            ContextMenuStrip menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("Checking battery...");
            statusItem.Enabled = false;
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem refreshItem = new ToolStripMenuItem("Refresh now");
            refreshItem.Click += delegate { RefreshBattery(); };
            menu.Items.Add(refreshItem);

            ToolStripMenuItem openItem = new ToolStripMenuItem("Open status window");
            openItem.Click += delegate { ShowStatusWindow(); };
            menu.Items.Add(openItem);

            ToolStripMenuItem thresholdMenu = new ToolStripMenuItem("Low battery alert");
            threshold10Item = AddThreshold(thresholdMenu, 10);
            threshold15Item = AddThreshold(thresholdMenu, 15);
            threshold20Item = AddThreshold(thresholdMenu, 20);
            threshold25Item = AddThreshold(thresholdMenu, 25);
            threshold30Item = AddThreshold(thresholdMenu, 30);
            menu.Items.Add(thresholdMenu);
            UpdateThresholdChecks();

            startupItem = new ToolStripMenuItem("Start with Windows");
            startupItem.CheckOnClick = true;
            startupItem.Checked = StartupManager.IsEnabled();
            startupItem.CheckedChanged += delegate
            {
                try
                {
                    StartupManager.SetEnabled(startupItem.Checked);
                }
                catch (Exception exception)
                {
                    SettingsStore.Log("Startup setting failed: " + exception.Message);
                }
            };
            menu.Items.Add(startupItem);

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate { ExitApplication(); };
            menu.Items.Add(exitItem);

            tray = new NotifyIcon();
            tray.Visible = true;
            tray.ContextMenuStrip = menu;
            tray.Text = "Peripheral Battery - checking...";
            SetIcon(-1, false, false);
            tray.DoubleClick += delegate { ShowStatusWindow(); };
            tray.MouseClick += delegate(object sender, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Left)
                {
                    RefreshBattery();
                }
            };

            statusForm = new StatusForm(
                RefreshBattery,
                SetThreshold,
                SetStartup,
                settings.LowThreshold);

            timer = new System.Windows.Forms.Timer();
            timer.Interval = Math.Max(10, settings.PollSeconds) * 1000;
            timer.Tick += delegate { RefreshBattery(); };
            timer.Start();
            RefreshBattery();
        }

        private ToolStripMenuItem AddThreshold(
            ToolStripMenuItem parent,
            int value)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(value + "%");
            item.Tag = value;
            item.Click += delegate
            {
                SetThreshold(value);
                UpdateThresholdChecks();
            };
            parent.DropDownItems.Add(item);
            return item;
        }

        private void SetThreshold(int value)
        {
            settings.LowThreshold = Math.Max(5, Math.Min(50, value));
            SettingsStore.Save(settings);
            UpdateThresholdChecks();
            lowWarningActive = false;
        }

        private void SetStartup(bool enabled)
        {
            try
            {
                StartupManager.SetEnabled(enabled);
                startupItem.Checked = enabled;
            }
            catch (Exception exception)
            {
                SettingsStore.Log("Startup setting failed: " + exception.Message);
            }
        }

        private void UpdateThresholdChecks()
        {
            if (threshold10Item == null)
            {
                return;
            }

            threshold10Item.Checked = settings.LowThreshold == 10;
            threshold15Item.Checked = settings.LowThreshold == 15;
            threshold20Item.Checked = settings.LowThreshold == 20;
            threshold25Item.Checked = settings.LowThreshold == 25;
            threshold30Item.Checked = settings.LowThreshold == 30;
        }

        private void RefreshBattery()
        {
            if (exiting ||
                Interlocked.CompareExchange(ref queryInProgress, 1, 0) != 0)
            {
                return;
            }

            statusItem.Text = "Checking battery...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                BatteryResult result;
                try
                {
                    result = BatteryService.Read();
                }
                catch (Exception exception)
                {
                    result = BatteryResult.Failure(
                        BatteryStatus.Error,
                        exception.GetType().Name + ": " + exception.Message);
                }

                context.Post(delegate
                {
                    Interlocked.Exchange(ref queryInProgress, 0);
                    ApplyResult(result);
                }, null);
            });
        }

        private void ApplyResult(BatteryResult result)
        {
            if (exiting)
            {
                return;
            }

            if (result.Status == BatteryStatus.Success)
            {
                lastPercent = result.Percent;
                lastCharging = result.Charging;
                statusItem.Text = string.Format(
                    "{0}: {1}%{2}",
                    result.DeviceName,
                    result.Percent,
                    result.Charging ? " (charging)" : string.Empty);
                tray.Text = Shorten(
                    result.DeviceName + ": " + result.Percent + "%" +
                    (result.Charging ? " charging" : string.Empty),
                    63);
                SetIcon(result.Percent, result.Charging, false);
                MaybeNotifyLowBattery(result);
            }
            else
            {
                statusItem.Text = result.Status == BatteryStatus.MouseAsleep
                    ? "Mouse asleep or unavailable"
                    : "Battery unavailable";
                if (lastPercent >= 0)
                {
                    tray.Text = Shorten(
                        "ROG mouse: last " + lastPercent + "%, unavailable",
                        63);
                }
                else
                {
                    tray.Text = "Peripheral Battery - unavailable";
                }

                SetIcon(lastPercent, lastCharging, true);
            }

            SettingsStore.Log(string.Format(
                "status={0} product={1:X4} percent={2} charging={3} detail={4}",
                result.Status,
                result.ProductId,
                result.Percent,
                result.Charging,
                result.Detail));

            lastResult = result;
            if (statusForm.Visible)
            {
                statusForm.UpdateResult(
                    result,
                    lastPercent,
                    settings.LowThreshold);
            }
        }

        private void MaybeNotifyLowBattery(BatteryResult result)
        {
            if (result.Charging)
            {
                lowWarningActive = false;
                return;
            }

            if (result.Percent <= settings.LowThreshold && !lowWarningActive)
            {
                lowWarningActive = true;
                tray.BalloonTipTitle = "Low peripheral battery";
                tray.BalloonTipText = result.DeviceName + " has " +
                    result.Percent + "% battery remaining.";
                tray.BalloonTipIcon = ToolTipIcon.Warning;
                tray.ShowBalloonTip(10000);
            }
            else if (result.Percent > settings.LowThreshold + 5)
            {
                lowWarningActive = false;
            }
        }

        private void ShowStatusWindow()
        {
            if (lastResult != null)
            {
                statusForm.UpdateResult(
                    lastResult,
                    lastPercent,
                    settings.LowThreshold);
            }

            statusForm.Show();
            statusForm.WindowState = FormWindowState.Normal;
            statusForm.Activate();
        }

        private void SetIcon(int percent, bool charging, bool sleeping)
        {
            Icon newIcon = DrawBatteryIcon(
                percent,
                charging,
                sleeping,
                settings.LowThreshold);
            Icon oldIcon = currentIcon;
            currentIcon = newIcon;
            tray.Icon = currentIcon;
            if (oldIcon != null)
            {
                oldIcon.Dispose();
            }
        }

        private static Icon DrawBatteryIcon(
            int percent,
            bool charging,
            bool sleeping,
            int threshold)
        {
            Bitmap bitmap = new Bitmap(32, 32);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);

                Color foreground = sleeping
                    ? Color.FromArgb(145, 150, 158)
                    : percent >= 0 && percent <= threshold
                        ? Color.FromArgb(210, 48, 48)
                        : Color.FromArgb(35, 39, 46);
                using (Pen pen = new Pen(foreground, 2f))
                using (Brush fill = new SolidBrush(
                    charging
                        ? Color.FromArgb(119, 196, 238)
                        : foreground))
                {
                    graphics.DrawRectangle(pen, 4, 8, 23, 17);
                    graphics.FillRectangle(fill, 27, 13, 2, 7);
                    if (percent >= 0 && !sleeping)
                    {
                        int width = (int)Math.Round(19 * (percent / 100.0));
                        graphics.FillRectangle(fill, 6, 10, Math.Max(1, width), 13);
                    }

                    if (charging)
                    {
                        Point[] bolt = new Point[]
                        {
                            new Point(17, 4),
                            new Point(12, 15),
                            new Point(17, 15),
                            new Point(14, 24),
                            new Point(22, 12),
                            new Point(17, 12)
                        };
                        graphics.FillPolygon(Brushes.White, bolt);
                    }
                }

                if (percent < 0 || sleeping)
                {
                    using (Pen dash = new Pen(foreground, 2f))
                    {
                        graphics.DrawLine(dash, 9, 12, 21, 20);
                    }
                }
            }

            IntPtr iconHandle = bitmap.GetHicon();
            try
            {
                return (Icon)Icon.FromHandle(iconHandle).Clone();
            }
            finally
            {
                DestroyIcon(iconHandle);
                bitmap.Dispose();
            }
        }

        private void ExitApplication()
        {
            exiting = true;
            timer.Stop();
            tray.Visible = false;
            tray.Dispose();
            statusForm.Dispose();
            if (currentIcon != null)
            {
                currentIcon.Dispose();
            }

            ExitThread();
        }

        private static string Shorten(string value, int maximum)
        {
            return value.Length <= maximum
                ? value
                : value.Substring(0, maximum);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr icon);
    }
}
