using System;

namespace NWPLC.PlcLib.Schneider
{
    /// <summary>
    /// Supported Schneider Electric Modicon PLC controller models.
    /// </summary>
    public enum SchneiderPlcModel
    {
        /// <summary>
        /// Schneider Modicon M221 (TM221 Series Controller).
        /// </summary>
        M221 = 0,

        /// <summary>
        /// Schneider Modicon M241 Series Controller.
        /// </summary>
        M241 = 1,

        /// <summary>
        /// Schneider Modicon M251 Series Controller.
        /// </summary>
        M251 = 2
    }

    /// <summary>
    /// Schneider Modicon memory device types according to EBPro SCHNEIDER_MODBUS_TCPIP driver specifications.
    /// </summary>
    public enum SchneiderDeviceType
    {
        /// <summary>
        /// Memory Word (%MW) - 16-bit read/write register (Modbus Holding Register FC 03 / 06 / 16).
        /// </summary>
        MemoryWord = 0,

        /// <summary>
        /// Double Word (%MD) - 32-bit register (%MD0 = %MW0 + %MW1).
        /// </summary>
        MemoryDouble = 1,

        /// <summary>
        /// Memory Bit / Internal Relay (%M or %MX) - 1-bit boolean coil (Modbus Coil FC 01 / 05 / 15).
        /// </summary>
        MemoryBit = 2,

        /// <summary>
        /// Bit within Memory Word (%MW_Bit, e.g. %MW100.5 or %MW100:X5).
        /// </summary>
        MemoryWordBit = 3,

        /// <summary>
        /// Discrete Input Relay (%I or %IX) - 1-bit physical input (Modbus FC 02).
        /// </summary>
        DiscreteInput = 4,

        /// <summary>
        /// Discrete Output Relay (%Q or %QX) - 1-bit physical output (Modbus Coil FC 01 / 05).
        /// </summary>
        DiscreteOutput = 5,

        /// <summary>
        /// Input Word (%IW or %IWS) - 16-bit Input Register (Modbus FC 04).
        /// </summary>
        InputWord = 6,

        /// <summary>
        /// Output Word (%QW or %QWS) - 16-bit Holding Register (Modbus FC 03 / 16).
        /// </summary>
        OutputWord = 7,

        /// <summary>
        /// System Bit (%S) - 1-bit system relay (e.g. %S6 1-second clock pulse).
        /// </summary>
        SystemBit = 8,

        /// <summary>
        /// System Word (%SW) - 16-bit system status register.
        /// </summary>
        SystemWord = 9,

        /// <summary>
        /// Constant Word (%KW) - 16-bit constant register (Read-Only).
        /// </summary>
        ConstantWord = 10,

        /// <summary>
        /// Grafcet Step Activity Bit (%X).
        /// </summary>
        GrafcetStep = 11,

        /// <summary>
        /// Timer Current Value (%TM_V or %TMx.V).
        /// </summary>
        TimerCurrent = 12,

        /// <summary>
        /// Timer Preset Value (%TM_P or %TMx.P).
        /// </summary>
        TimerPreset = 13,

        /// <summary>
        /// Timer Done Output Bit (%TM_Q or %TMx.Q).
        /// </summary>
        TimerOutput = 14,

        /// <summary>
        /// Standard Modbus 0x Coil.
        /// </summary>
        ModbusCoil = 15,

        /// <summary>
        /// Standard Modbus 1x Discrete Input.
        /// </summary>
        ModbusDiscreteInput = 16,

        /// <summary>
        /// Standard Modbus 3x Input Register.
        /// </summary>
        ModbusInputRegister = 17,

        /// <summary>
        /// Standard Modbus 4x Holding Register.
        /// </summary>
        ModbusHoldingRegister = 18
    }
}
