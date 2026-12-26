using System;
using System.Management;
using System.Runtime.InteropServices;

namespace DshMover
{
    /// <summary>
    /// Small helpers for detecting whether Windows has restarted since the
    /// migration finished.
    /// </summary>
    public static class SystemState
    {
        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        private static readonly object Sync = new object();
        private static bool _bootTimeLoaded;
        private static DateTime _cachedBootTimeUtc = DateTime.MinValue;

        public static long GetTickCountMilliseconds()
        {
            return (long)GetTickCount64();
        }

        public static DateTime GetBootTimeUtc()
        {
            lock (Sync)
            {
                if (_bootTimeLoaded)
                {
                    return _cachedBootTimeUtc;
                }
                _bootTimeLoaded = true;

                try
                {
                    using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                        "SELECT LastBootUpTime FROM Win32_OperatingSystem"))
                    {
                        ManagementObjectCollection results = searcher.Get();
                        foreach (ManagementBaseObject item in results)
                        {
                            object value = item["LastBootUpTime"];
                            if (value != null)
                            {
                                DateTime local = ManagementDateTimeConverter.ToDateTime(Convert.ToString(value));
                                _cachedBootTimeUtc = local.ToUniversalTime();
                                return _cachedBootTimeUtc;
                            }
                        }
                    }
                }
                catch
                {
                }

                _cachedBootTimeUtc = DateTime.UtcNow.AddMilliseconds(-(double)GetTickCount64());
                return _cachedBootTimeUtc;
            }
        }

        public static bool HasRestartedSince(DateTime bootTimeUtc, long tickCountMilliseconds)
        {
            if (bootTimeUtc != DateTime.MinValue)
            {
                DateTime currentBoot = GetBootTimeUtc();
                if (currentBoot > bootTimeUtc.AddMinutes(1))
                {
                    return true;
                }
            }
            if (tickCountMilliseconds > 0)
            {
                long currentTick = GetTickCountMilliseconds();
                if (currentTick + 60000L < tickCountMilliseconds)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
