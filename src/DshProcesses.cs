using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;

namespace DshMover
{
    public static class DshProcesses
    {
        private static readonly Regex NodeDshRegex = new Regex(
            @"(@deepseek-ai[\\/]dsh|resources[\\/]app\.asar[\\/]dsh|app\.asar[\\/]dsh|deepseek-harness[\\/].*?[\\/]dsh[\\/])",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static List<string> ListRunning()
        {
            List<string> found = new List<string>();
            HashSet<int> seen = new HashSet<int>();
            int self = Process.GetCurrentProcess().Id;

            Process[] processes = Process.GetProcesses();
            foreach (Process process in processes)
            {
                try
                {
                    if (process.Id == self)
                    {
                        continue;
                    }
                    string name = process.ProcessName;
                    if (IsDshProcessName(name))
                    {
                        Add(found, seen, process.Id, name);
                    }
                }
                catch
                {
                    // Some short-lived processes exit while we enumerate them.
                }
                finally
                {
                    process.Dispose();
                }
            }

            // DSH can also run as a Node/Bun process (for example its web/CLI
            // mode). Those processes do not have an obvious image name, so
            // inspect their command lines. Failure to query WMI is ignored.
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId, Name, CommandLine FROM Win32_Process WHERE Name = 'node.exe' OR Name = 'bun.exe' OR Name = 'electron.exe'"))
                {
                    ManagementObjectCollection results = searcher.Get();
                    foreach (ManagementBaseObject item in results)
                    {
                        try
                        {
                            object pidValue = item["ProcessId"];
                            object nameValue = item["Name"];
                            object commandValue = item["CommandLine"];
                            if (pidValue == null)
                            {
                                continue;
                            }
                            int pid = Convert.ToInt32(pidValue);
                            if (pid == self || seen.Contains(pid))
                            {
                                continue;
                            }
                            string name = nameValue == null ? "process" : Convert.ToString(nameValue);
                            string commandLine = commandValue == null ? "" : Convert.ToString(commandValue);
                            if (commandLine.Length > 0 && NodeDshRegex.IsMatch(commandLine))
                            {
                                Add(found, seen, pid, name);
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
                // WMI is an additional safety check, not a hard requirement.
            }

            return found;
        }

        private static bool IsDshProcessName(string name)
        {
            return name.Equals("DeepSeek Harness", StringComparison.OrdinalIgnoreCase)
                || name.Equals("dsh", StringComparison.OrdinalIgnoreCase)
                || name.Equals("dsh-tailcat-host", StringComparison.OrdinalIgnoreCase)
                || name.Equals("dsh-updater", StringComparison.OrdinalIgnoreCase);
        }

        private static void Add(List<string> found, HashSet<int> seen, int pid, string name)
        {
            if (seen.Add(pid))
            {
                found.Add(name + " (" + pid.ToString() + ")");
            }
        }
    }
}
