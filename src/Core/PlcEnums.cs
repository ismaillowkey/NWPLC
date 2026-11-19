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
    /// Storage format of characters (string) inside 16-bit PLC registers.
    /// Applies across all protocols (Modbus, Omron, Keyence, Haiwell, IDEC, Schneider).
    /// </summary>
    public enum StringDataFormat
    {
        /// <summary>
        /// 1 register = 1 character. Character code stored in high byte (bits 8-15),
        /// low byte (bits 0-7) ignored. Example: character 'A' (0x41) stored as 0x4100.
        /// </summary>
        OneRegisterIs1Character = 0,

        /// <summary>
        /// 1 register = 2 characters without swap. High byte (bits 8-15) contains first character,
        /// low byte (bits 0-7) contains second character. Example: "AB" stored as 0x4142.
        /// </summary>
        OneRegisterIs2CharacterNonSwap = 1,

        /// <summary>
        /// 1 register = 2 characters with swap. Low byte (bits 0-7) contains first character,
        /// high byte (bits 8-15) contains second character. Example: "AB" stored as 0x4241.
        /// </summary>
        OneRegisterIs2CharacterSwap = 2
    }

    /// <summary>
    /// Communication transport media type for PLC connections.
    /// </summary>
    public enum PlcTransportType
    {
        /// <summary>
        /// Ethernet TCP/IP connection.
        /// </summary>
        Tcp = 0,

        /// <summary>
        /// Ethernet UDP/IP connection.
        /// </summary>
        Udp = 1,

        /// <summary>
        /// Serial RS-232 / RS-422 / RS-485 connection (COM Port).
        /// </summary>
        Serial = 2,

        /// <summary>
        /// Direct USB connection (WinUSB / DeviceIoControl).
        /// </summary>
        Usb = 3
    }
}
