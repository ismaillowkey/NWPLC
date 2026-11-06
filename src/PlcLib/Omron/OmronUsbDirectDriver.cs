using System;
using System.Runtime.InteropServices;

namespace NWPLC.PlcLib.Omron
{
    /// <summary>
    /// Direct USB driver interface for Omron CP Series PLCs (CP1E, CP1L, CP1H).
    /// Interacts directly with the Omron USB device driver (Vendor ID: 0x0590, Product ID: 0x005B)
    /// using standard Windows WinUSB / DeviceIoControl kernel calls without requiring third-party CX-Compolet.
    /// </summary>
    public class OmronUsbDirectDriver : IDisposable
    {
        #region Native Windows P/Invoke Definitions

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(
            IntPtr hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            IntPtr hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            IntPtr lpOverlapped);

        #endregion

        private readonly object _usbLock = new object();
        private IntPtr _handle = INVALID_HANDLE_VALUE;
        private string _devicePath = string.Empty;

        /// <summary>
        /// Omron USB Vendor ID (0x0590).
        /// </summary>
        public const ushort OMRON_VID = 0x0590;

        /// <summary>
        /// Omron CP1E/CP1L/CP1H USB Product ID (0x005B).
        /// </summary>
        public const ushort OMRON_PID_CP1 = 0x005B;

        /// <summary>
        /// Gets a value indicating whether the USB device handle is open and valid.
        /// </summary>
        public bool IsOpen
        {
            get { return _handle != INVALID_HANDLE_VALUE && _handle != IntPtr.Zero; }
        }

        /// <summary>
        /// Gets or sets the target device path.
        /// </summary>
        public string DevicePath
        {
            get { return _devicePath; }
            set { _devicePath = value; }
        }

        /// <summary>
        /// Opens a direct handle to the Omron USB device.
        /// </summary>
        public PlcResult Open(string devicePath = "")
        {
            lock (_usbLock)
            {
                Close();

                string path;
                if (!string.IsNullOrEmpty(devicePath))
                {
                    path = devicePath;
                }
                else
                {
                    path = @"\\.\OmronUsb0";
                }
                _devicePath = path;

                _handle = CreateFile(
                    path,
                    GENERIC_READ | GENERIC_WRITE,
                    FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    FILE_ATTRIBUTE_NORMAL,
                    IntPtr.Zero);

                if (_handle == INVALID_HANDLE_VALUE || _handle == IntPtr.Zero)
                {
                    int err = Marshal.GetLastWin32Error();
                    return PlcResult.Fail("Failed to open Omron USB device '" + path + "'. Win32 Error: " + err + ". Ensure the Omron USB Driver (from CX-One or Sysmac Studio) is installed and the PLC USB cable is connected.", err);
                }

                return PlcResult.Ok("Omron USB device handle opened successfully.");
            }
        }

        /// <summary>
        /// Writes raw FINS frame to the Omron USB device.
        /// </summary>
        public PlcResult Write(byte[] buffer)
        {
            lock (_usbLock)
            {
                if (!IsOpen)
                {
                    return PlcResult.Fail("Omron USB device is not open.", -101);
                }

                uint bytesWritten;
                bool success = WriteFile(_handle, buffer, (uint)buffer.Length, out bytesWritten, IntPtr.Zero);
                if (!success || bytesWritten != buffer.Length)
                {
                    int err = Marshal.GetLastWin32Error();
                    return PlcResult.Fail("USB WriteFile failed. Win32 Error: " + err, err);
                }

                return PlcResult.Ok();
            }
        }

        /// <summary>
        /// Reads raw FINS response frame from the Omron USB device.
        /// </summary>
        public PlcResult<byte[]> Read(int maxBytes = 2048)
        {
            lock (_usbLock)
            {
                if (!IsOpen)
                {
                    return PlcResult<byte[]>.Fail("Omron USB device is not open.", -101);
                }

                byte[] buffer = new byte[maxBytes];
                uint bytesRead;
                bool success = ReadFile(_handle, buffer, (uint)maxBytes, out bytesRead, IntPtr.Zero);

                if (!success)
                {
                    int err = Marshal.GetLastWin32Error();
                    return PlcResult<byte[]>.Fail("USB ReadFile failed. Win32 Error: " + err, err);
                }

                if (bytesRead == 0)
                {
                    return PlcResult<byte[]>.Fail("No data read from Omron USB device.", -102);
                }

                byte[] result = new byte[bytesRead];
                Array.Copy(buffer, 0, result, 0, (int)bytesRead);
                return PlcResult<byte[]>.Ok(result);
            }
        }

        /// <summary>
        /// Closes the Omron USB device handle.
        /// </summary>
        public void Close()
        {
            lock (_usbLock)
            {
                if (_handle != INVALID_HANDLE_VALUE && _handle != IntPtr.Zero)
                {
                    try
                    {
                        CloseHandle(_handle);
                    }
                    catch { }
                    _handle = INVALID_HANDLE_VALUE;
                }
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Close();
        }
    }
}
