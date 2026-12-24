using System;

namespace NWPLC.PlcLib.Haiwell
{
    /// <summary>
    /// Device / memory types for Haiwell PLC (Cloud, AT, BT, HT, FT Series).
    /// Automatically mapped to Modbus Coil, Discrete Input, Input Register, and Holding Register addresses.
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
        /// Step / Stage Relays (Read/Write Bit). Modbus Function Code 01/05/0F. Range: S0 - S2047 (Offset 0x7000 = 28672).
        /// </summary>
        S,

        /// <summary>
        /// Special Internal Relays (Read/Write Bit). Modbus Function Code 01/05/0F. Range: SM0 - SM215 (Offset 0x4200 = 16896).
        /// </summary>
        SM,

        /// <summary>
        /// Control Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: CR0 - CR255 (Offset 0x0000 = 0).
        /// </summary>
        CR,

        /// <summary>
        /// Internal Data Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: V0 - V14847 (Offset 0x0200 = 512).
        /// </summary>
        V,

        /// <summary>
        /// Special Data Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: SV0 - SV900 (Offset 0x4400 = 17408).
        /// </summary>
        SV,

        /// <summary>
        /// Analog Input Registers (Read Only Word). Modbus Function Code 04. Range: AI0 - AI255 (Offset 0x0000 = 0).
        /// </summary>
        AI,

        /// <summary>
        /// Analog Output Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: AQ0 - AQ255 (Offset 0x0100 = 256).
        /// </summary>
        AQ,

        /// <summary>
        /// Timer Current Value Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: TCV0 - TCV1023 (Offset 0x3C00 = 15360).
        /// </summary>
        TCV,

        /// <summary>
        /// Counter Current Value Registers (Read/Write Word). Modbus Function Code 03/06/10. Range: CCV0 - CCV255 (Offset 0x4000 = 16384).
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
    /// Communication transport media for Haiwell PLC.
    /// </summary>
    public enum HaiwellTransportType
    {
        /// <summary>
        /// Modbus TCP over Ethernet (Default Port: 502).
        /// </summary>
        Tcp,

        /// <summary>
        /// Modbus UDP over Ethernet (Default Port: 502).
        /// </summary>
        Udp,

        /// <summary>
        /// Modbus RTU over Serial RS-232 / RS-485.
        /// </summary>
        SerialRtu
    }
}
