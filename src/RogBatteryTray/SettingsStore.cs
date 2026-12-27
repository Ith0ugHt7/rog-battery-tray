using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace RogBatteryTray
{
    internal sealed class AppSettings
    {
        public int LowThreshold = 20;
        public int PollSeconds = 30;
    }

    internal static class SettingsStore
    {
        public static string DataDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RogBatteryTray");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(DataDirectory, "settings.ini"); }
        }

        public static string LogPath
        {
            get { return Path.Combine(DataDirectory, "app.log"); }
        }

        public static AppSettings Load()
        {
            AppSettings settings = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return settings;
                }

                string[] lines = File.ReadAllLines(SettingsPath);
                for (int index = 0; index < lines.Length; index++)
                {
                    string[] parts = lines[index].Split('=');
                    if (parts.Length != 2)
                    {
                        continue;
                    }

                    int value;
                    if (!int.TryParse(
                        parts[1].Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out value))
                    {
                        continue;
                    }

                    if (parts[0].Trim() == "LowThreshold")
                    {
                        settings.LowThreshold = Clamp(value, 5, 50);
                    }
                    else if (parts[0].Trim() == "PollSeconds")
                    {
                        settings.PollSeconds = Clamp(value, 10, 300);
                    }
                }
            }
            catch
            {
            }

            return settings;
        }

        public static void Save(AppSettings settings)
        {
            Directory.CreateDirectory(DataDirectory);
            string[] lines = new string[]
            {
                "LowThreshold=" + settings.LowThreshold.ToString(CultureInfo.InvariantCulture),
                "PollSeconds=" + settings.PollSeconds.ToString(CultureInfo.InvariantCulture)
            };
            File.WriteAllLines(SettingsPath, lines, Encoding.UTF8);
        }

        public static void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(DataDirectory);
                FileInfo log = new FileInfo(LogPath);
                if (log.Exists && log.Length > 512 * 1024)
                {
                    string oldPath = LogPath + ".old";
                    File.Delete(oldPath);
                    File.Move(LogPath, oldPath);
                }

                File.AppendAllText(
                    LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") +
                    " " +
                    message +
                    Environment.NewLine,
                    Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static int Clamp(int value, int minimum, int maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }

    internal static class StartupManager
    {
        private const string RunKey =
            @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "RogBatteryTray";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    return key != null && key.GetValue(ValueName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled)
                {
                    key.SetValue(
                        ValueName,
                        "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
