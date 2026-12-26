using System;
using System.Threading;
using System.Windows.Forms;

namespace DshMover
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "DSH-Mover-SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("DSH 数据搬家已经在运行。", "DSH 数据搬家", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
