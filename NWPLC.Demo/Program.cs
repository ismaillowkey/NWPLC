using System;
using System.Windows.Forms;

namespace NWPLC.Demo
{
    internal static class Program
    {
        /// <summary>
        /// The main entry point for the NWPLC Test Tool WinForms application.
        /// </summary>
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new FormMain());
        }
    }
}
