using System;
using System.Reflection;

namespace NetToGXSim2.Core
{
    /// <summary>
    /// Reads the application version dynamically from Assembly metadata
    /// defined in Directory.Build.props (Single Source of Truth).
    /// </summary>
    public static class AppVersionInfo
    {
        private static readonly Version _assemblyVersion = ResolveAssemblyVersion();

        private static Version ResolveAssemblyVersion()
        {
            Version? ver = typeof(AppVersionInfo).Assembly.GetName().Version;
            if (ver != null)
            {
                return ver;
            }
            return new Version(0, 0, 0, 0);
        }

        public static int Major
        {
            get
            {
                if (_assemblyVersion.Major >= 0)
                {
                    return _assemblyVersion.Major;
                }
                return 0;
            }
        }

        public static int Minor
        {
            get
            {
                if (_assemblyVersion.Minor >= 0)
                {
                    return _assemblyVersion.Minor;
                }
                return 0;
            }
        }

        public static int Build
        {
            get
            {
                if (_assemblyVersion.Build >= 0)
                {
                    return _assemblyVersion.Build;
                }
                return 0;
            }
        }

        /// <summary>Semantic version string without leading 'v', e.g. "0.8.1".</summary>
        public static string Version => $"{Major}.{Minor}.{Build}";

        /// <summary>Display version string with leading 'v', e.g. "v0.8.1".</summary>
        public static string DisplayVersion => $"v{Version}";

        /// <summary>Main window title text.</summary>
        public static string WindowTitle => $"NetToGXSim2 v{Version} - Mitsubishi GX Works 2 Simulator Network Bridge by Ismail Lowkey";

        /// <summary>Bottom status bar application label.</summary>
        public static string StatusBarTitle => $"NetToGXSim2 v{Version}";

        /// <summary>Release notes header badge label.</summary>
        public static string LatestLabel => $"Latest: v{Version}";
    }
}
