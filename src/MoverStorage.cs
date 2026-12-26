using System;
using System.IO;

namespace DshMover
{
    /// <summary>
    /// Resolves the folder that holds the tool's own state. Tests can point it
    /// at a temporary folder so they never touch a real user's records.
    /// </summary>
    public static class MoverStorage
    {
        private static string _override;

        public static string DataDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(_override))
                {
                    return _override;
                }
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(root))
                {
                    root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                }
                return Path.Combine(root, "DSH-Mover");
            }
            set
            {
                _override = value;
            }
        }

        public static void Reset()
        {
            _override = null;
        }
    }
}
