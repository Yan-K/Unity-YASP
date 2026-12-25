using System;
using System.Runtime.InteropServices;

namespace YanK.Yasp.Tests.Speed
{
    // How much of the processor other programs have used since this was made.
    public sealed class CpuLoad
    {
        private readonly bool _isKnown = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        private readonly long _all;
        private readonly long _others;

        public CpuLoad()
        {
            if (_isKnown) Read(out _all, out _others);
        }

        // From 0 to 1, for all cores together. NaN where nothing tells.
        public double Others
        {
            get
            {
                if (!_isKnown) return double.NaN;
                Read(out long all, out long others);
                return all > _all ? Math.Max(0.0, (double)(others - _others) / (all - _all)) : double.NaN;
            }
        }

        private static void Read(out long all, out long others)
        {
            // Kernel includes idle for the system, but not for a process.
            GetSystemTimes(out long idle, out long kernel, out long user);
            GetProcessTimes(GetCurrentProcess(), out _, out _, out long ownKernel, out long ownUser);
            all = kernel + user;
            others = all - idle - ownKernel - ownUser;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool GetProcessTimes(IntPtr process, out long started, out long ended, out long kernel, out long user);
    }
}
