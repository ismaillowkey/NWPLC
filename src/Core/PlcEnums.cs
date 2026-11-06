using System;

namespace NWPLC
{
    /// <summary>
    /// Endianness byte ordering format for 32-bit and 64-bit numerical data conversion.
    /// </summary>
    public enum EndianFormat
    {
        /// <summary>
        /// Big-Endian: byte order [A, B, C, D] (High Word first, High Byte first).
        /// Standard network order (Default in Omron FINS, Haiwell, Keyence).
        /// </summary>
        ABCD = 0,

        /// <summary>
        /// Little-Endian word swap: byte order [C, D, A, B] (Low Word first, High Byte first within word).
        /// Default for many industrial Modbus controllers, Schneider Modicon, and IDEC PLCs.
        /// </summary>
        CDAB = 1,

        /// <summary>
        /// Byte swap: byte order [B, A, D, C] (High Word first, Low Byte first within word).
        /// </summary>
        BADC = 2,

        /// <summary>
        /// Pure Little-Endian: byte order [D, C, B, A] (Low Word first, Low Byte first).
        /// </summary>
        DCBA = 3
    }

    /// <summary>
    /// Jenis media koneksi komunikasi PLC.
    /// </summary>
    public enum PlcTransportType
    {
        /// <summary>
        /// Koneksi Ethernet TCP/IP.
        /// </summary>
        Tcp = 0,

        /// <summary>
        /// Koneksi Ethernet UDP/IP.
        /// </summary>
        Udp = 1,

        /// <summary>
        /// Koneksi Serial RS-232 / RS-422 / RS-485 (COM Port).
        /// </summary>
        Serial = 2,

        /// <summary>
        /// Koneksi USB Direct (WinUSB / DeviceIoControl).
        /// </summary>
        Usb = 3
    }
}
