using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DshMover
{
    public sealed class MoverState
    {
        public bool HasLastMigration;
        public string LastSource;
        public string LastDestination;
        public bool PreviousUserPresent;
        public string PreviousUserValue;
        public DateTime MigratedAtUtc;
        public bool RequiresRestart;
        public DateTime PendingBootTimeUtc;
        public long PendingTickCount;
    }

    public static class StateStore
    {
        private static string DirectoryPath
        {
            get
            {
                return MoverStorage.DataDirectory;
            }
        }

        private static string FilePath
        {
            get { return Path.Combine(DirectoryPath, "state.ini"); }
        }

        public static MoverState Load()
        {
            MoverState state = new MoverState();
            try
            {
                if (!File.Exists(FilePath))
                {
                    return state;
                }
                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, separator).Trim();
                    string value = line.Substring(separator + 1);
                    values[key] = value;
                }

                string valueText;
                state.HasLastMigration = values.TryGetValue("HasLastMigration", out valueText) &&
                    string.Equals(valueText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                state.LastSource = Get(values, "LastSource");
                state.LastDestination = Get(values, "LastDestination");
                state.PreviousUserPresent = values.TryGetValue("PreviousUserPresent", out valueText) &&
                    string.Equals(valueText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                state.PreviousUserValue = Get(values, "PreviousUserValue");
                state.RequiresRestart = values.TryGetValue("RequiresRestart", out valueText) &&
                    string.Equals(valueText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                string bootText = Get(values, "PendingBootTimeUtc");
                DateTime pendingBoot;
                if (bootText != null &&
                    DateTime.TryParseExact(
                        bootText.Trim(),
                        "o",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out pendingBoot))
                {
                    state.PendingBootTimeUtc = pendingBoot;
                }
                string tickText = Get(values, "PendingTickCount");
                long pendingTick;
                if (tickText != null &&
                    long.TryParse(tickText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out pendingTick))
                {
                    state.PendingTickCount = pendingTick;
                }
                DateTime migrated;
                string timeText = Get(values, "MigratedAtUtc");
                if (timeText != null &&
                    DateTime.TryParseExact(
                        timeText.Trim(),
                        "o",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out migrated))
                {
                    state.MigratedAtUtc = migrated;
                }
            }
            catch
            {
                return new MoverState();
            }
            return state;
        }

        private static string Get(Dictionary<string, string> values, string key)
        {
            string value;
            if (values.TryGetValue(key, out value))
            {
                return value;
            }
            return null;
        }

        public static void Save(MoverState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException("state");
            }
            Directory.CreateDirectory(DirectoryPath);
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("HasLastMigration=" + (state.HasLastMigration ? "True" : "False"));
            builder.AppendLine("LastSource=" + (state.LastSource ?? ""));
            builder.AppendLine("LastDestination=" + (state.LastDestination ?? ""));
            builder.AppendLine("PreviousUserPresent=" + (state.PreviousUserPresent ? "True" : "False"));
            builder.AppendLine("PreviousUserValue=" + (state.PreviousUserValue ?? ""));
            builder.AppendLine("MigratedAtUtc=" + state.MigratedAtUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
            builder.AppendLine("RequiresRestart=" + (state.RequiresRestart ? "True" : "False"));
            builder.AppendLine("PendingBootTimeUtc=" + (state.PendingBootTimeUtc == DateTime.MinValue
                ? ""
                : state.PendingBootTimeUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)));
            builder.AppendLine("PendingTickCount=" + state.PendingTickCount.ToString(CultureInfo.InvariantCulture));

            string path = FilePath;
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, builder.ToString(), new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Copy(temporary, path, true);
                File.Delete(temporary);
            }
            else
            {
                File.Move(temporary, path);
            }
        }

        public static void Clear()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    File.Delete(FilePath);
                }
            }
            catch
            {
            }
        }
    }

    public sealed class MoverSettings
    {
        public bool RequireRestart = true;
        public string ExtrasBase = "";
        public string SelectedExtras = "";
    }

    public static class SettingsStore
    {
        private static string DirectoryPath
        {
            get
            {
                return MoverStorage.DataDirectory;
            }
        }

        private static string FilePath
        {
            get { return Path.Combine(DirectoryPath, "settings.ini"); }
        }

        public static MoverSettings Load()
        {
            MoverSettings settings = new MoverSettings();
            try
            {
                if (!File.Exists(FilePath))
                {
                    return settings;
                }
                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }
                    values[line.Substring(0, separator).Trim()] = line.Substring(separator + 1);
                }
                string value;
                if (values.TryGetValue("RequireRestart", out value))
                {
                    settings.RequireRestart = string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                }
                if (values.TryGetValue("ExtrasBase", out value))
                {
                    settings.ExtrasBase = value;
                }
                if (values.TryGetValue("SelectedExtras", out value))
                {
                    settings.SelectedExtras = value;
                }
            }
            catch
            {
                return new MoverSettings();
            }
            return settings;
        }

        public static void Save(MoverSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }
            Directory.CreateDirectory(DirectoryPath);
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("RequireRestart=" + (settings.RequireRestart ? "True" : "False"));
            builder.AppendLine("ExtrasBase=" + (settings.ExtrasBase ?? ""));
            builder.AppendLine("SelectedExtras=" + (settings.SelectedExtras ?? ""));
            string path = FilePath;
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, builder.ToString(), new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Copy(temporary, path, true);
                File.Delete(temporary);
            }
            else
            {
                File.Move(temporary, path);
            }
        }
    }
}
