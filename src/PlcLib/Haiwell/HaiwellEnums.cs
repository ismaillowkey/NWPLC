using System;

namespace NWPLC.PlcLib.Haiwell
{
    /// <summary>
    /// Jenis memori / perangkat pada Haiwell PLC (Cloud, AT, BT, HT, FT Series).
    /// Dipetakan secara otomatis ke alamat Coil, Discrete Input, Input Register, dan Holding Register Modbus.
    /// </summary>
    public enum HaiwellDeviceType
    {
        /// <summary>
        /// External Digital Inputs (Read Only). Modbus Function Code 02. Range: X0 - X1023 (Offset 0x0000).
        /// </summary>
        X,

        /// <summary>
        /// External Digital Outputs (Read/Write). Modbus Function Code 01/05/0F. Range: Y0 - Y1023 (Offset 0x0600 = 1536).
        /// </summary>
        Y,

        /// <summary>
        /// Auxiliary Internal Relays (Read/Write). Modbus Function Code 01/05/0F. Range: M0 - M12287 (Offset 0x0C00 = 3072).
        /// </summary>
        M,

        /// <summary>
        /// Timer Status Contact (Read/Write Bit). Modbus Function Code 01/05/0F. Range: T0 - T1023 (Offset 0x3C00 = 15360).
        /// </summary>
        T,

        /// <summary>
        /// Counter Status Contact (Read/Write Bit). Modbus Function Code 01/05/0F. Range: C0 - C1023 (Offset 0x4000 = 16384).
        /// </summary>
        C,

        /// <summary>
        /// Step / Stage Relays (Read/Write Bit). Modbus Function Code 01/05/0F. Range: S0 - S1023 (Offset 0x4800 = 18432).
        /// </summary>
        S,

        /// <summary>
        /// Special Internal Relays (Read/Write Bit). Modbus Function Code 01/05/0F. Range: SM0 - SM1023 (Offset 0x5000 = 20480).
        /// </summary>
        SM,

        /// <summary>
        /// Internal Data Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: V0 - V12287 (Offset 0x0000 = 0).
        /// </summary>
        V,

        /// <summary>
        /// Special Data Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: SV0 - SV1023 (Offset 0x3000 = 12288).
        /// </summary>
        SV,

        /// <summary>
        /// Analog Input Registers (Read/Write Word). Modbus Function Code 03/04. Range: AI0 - AI255 (Offset 0x3400 = 13312).
        /// </summary>
        AI,

        /// <summary>
        /// Analog Output Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: AQ0 - AQ255 (Offset 0x3500 = 13568).
        /// </summary>
        AQ,

        /// <summary>
        /// Timer Current Value Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: TCV0 - TCV1023 (Offset 0x3800 = 14336).
        /// </summary>
        TCV,

        /// <summary>
        /// Counter Current Value Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: CCV0 - CCV1023 (Offset 0x3C00 = 15360).
        /// </summary>
        CCV,

        /// <summary>
        /// Direct Modbus Coil (0x range, Read/Write Bit). Function Code 01/05/0F.
        /// </summary>
        DirectModbusCoil,

        /// <summary>
        /// Direct Modbus Discrete Input (1x range, Read Only Bit). Function Code 02.
        /// </summary>
        DirectModbusDiscreteInput,

        /// <summary>
        /// Direct Modbus Input Register (3x range, Read Only Word). Function Code 04.
        /// </summary>
        DirectModbusInputRegister,

        /// <summary>
        /// Direct Modbus Holding Register (4x range, Read/Write Word). Function Code 03/06/10.
        /// </summary>
        DirectModbusHoldingRegister
    }

    /// <summary>
    /// Media transport komunikasi untuk Haiwell PLC.
    /// </summary>
    public enum HaiwellTransportType
    {
        /// <summary>
        /// Modbus TCP melalui Ethernet (Default Port: 502).
        /// </summary>
        Tcp,

        /// <summary>
        /// Modbus UDP melalui Ethernet (Default Port: 502).
        /// </summary>
        Udp,

        /// <summary>
        /// Modbus RTU melalui Serial RS-232 / RS-485.
        /// </summary>
        SerialRtu
    }
}
