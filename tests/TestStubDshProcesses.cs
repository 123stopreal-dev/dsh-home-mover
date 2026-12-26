using System;
using System.Collections.Generic;

namespace DshMover
{
    /// <summary>
    /// Test-only replacement for DshProcesses. It lets the integration harness
    /// exercise successful migrations without stopping the real DSH session.
    /// </summary>
    public static class DshProcesses
    {
        public static List<string> ListRunning()
        {
            List<string> found = new List<string>();
            if (Environment.GetEnvironmentVariable("DSH_TEST_SIMULATE_DSH_RUNNING") == "1")
            {
                found.Add("DeepSeek Harness (simulated)");
            }
            return found;
        }
    }
}
