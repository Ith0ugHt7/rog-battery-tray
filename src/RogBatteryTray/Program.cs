using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;

namespace RogBatteryTray
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--preview")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (StatusForm form = new StatusForm(
                    delegate { },
                    delegate { },
                    delegate { },
                    20))
                {
                    BatteryResult sample = new BatteryResult();
                    sample.Status = BatteryStatus.Success;
                    sample.DeviceName = "ROG KERIS WIRELESS AIMPOINT";
                    sample.Percent = 19;
                    sample.Charging = false;
                    sample.Millivolts = 3724;
                    sample.UpdatedAt = DateTime.Now;
                    form.UpdateResult(sample, sample.Percent, 20);
                    form.CreateControl();
                    form.Show();
                    Application.DoEvents();
                    form.Refresh();
                    Application.DoEvents();

                    using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(
                            bitmap,
                            new Rectangle(0, 0, form.Width, form.Height));
                        string outputPath = args.Length > 1
                            ? args[1]
                            : "preview.png";
                        bitmap.Save(outputPath, ImageFormat.Png);
                    }

                    form.Hide();
                }

                return;
            }

            bool created;
            using (Mutex mutex = new Mutex(
                true,
                "RogBatteryTray.SingleInstance",
                out created))
            {
                if (!created)
                {
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                SettingsStore.Log("Application started.");
                Application.Run(new TrayApplication());
                SettingsStore.Log("Application stopped.");
            }
        }
    }
}
