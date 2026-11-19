using System;

namespace NWPLC.PlcLib.Idec
{
    /// <summary>
    /// Supported IDEC PLC models / series.
    /// </summary>
    public enum IdecPlcModel
    {
        /// <summary>
        /// IDEC MicroSmart FC6A series (FC6A All-in-One and FC6A Plus).
        /// Modern default model with D registers up to 55999.
        /// </summary>
        FC6A = 0,

        /// <summary>
        /// IDEC MicroSmart series (FC4A and FC5A Pentra).
        /// D registers up to 8199.
        /// </summary>
        MicroSmart = 1,

        /// <summary>
        /// IDEC Micro legacy series (Micro 1, Micro 3, FA series).
        /// D registers up to 999.
        /// </summary>
        Micro = 2
    }

    /// <summary>
    /// Memory area / device types on IDEC PLC.
    /// </summary>
    public enum IdecDeviceType
    {
        /// <summary>
        /// Physical input relay (I / X) - Octal addressing.
        /// </summary>
        Input = 0,

        /// <summary>
        /// Physical output relay (Q / Y) - Octal addressing.
        /// </summary>
        Output = 1,

        /// <summary>
        /// Internal relay (M) - Internal bit memory.
        /// </summary>
        InternalRelay = 2,

        /// <summary>
        /// Shift register relay (R).
        /// </summary>
        ShiftRegister = 3,

        /// <summary>
        /// Timer contact (T) - Bit value (0 or 1).
        /// </summary>
        TimerContact = 4,

        /// <summary>
        /// Timer preset value (TP) - Word value (16-bit unsigned).
        /// </summary>
        TimerPreset = 5,

        /// <summary>
        /// Timer current value (TC) - Word value (16-bit unsigned).
        /// </summary>
        TimerCurrent = 6,

        /// <summary>
        /// Counter contact (C) - Bit value (0 or 1).
        /// </summary>
        CounterContact = 7,

        /// <summary>
        /// Counter preset value (CP) - Word value (16-bit unsigned).
        /// </summary>
        CounterPreset = 8,

        /// <summary>
        /// Counter current value (CC) - Word value (16-bit unsigned).
        /// </summary>
        CounterCurrent = 9,

        /// <summary>
        /// Data Register (D) - Word value (16-bit).
        /// </summary>
        DataRegister = 10,

        /// <summary>
        /// Individual bit within Data Register (D_Bit), e.g. D100.5.
        /// </summary>
        DataRegisterBit = 11
    }
}
