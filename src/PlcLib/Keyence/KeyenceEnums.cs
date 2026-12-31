using System;

namespace NWPLC.PlcLib.Keyence
{
    /// <summary>
    /// Device / memory types for Keyence KV-Series PLC (KV-5000, KV-3000, KV-7000, KV-8000, KV-Nano).
    /// </summary>
    public enum KeyenceDeviceType
    {
        /// <summary>Internal / External Relay (Bit). Range: R0 - R99915.</summary>
        R,

        /// <summary>Link Relay (Bit, Hex addressing). Range: B0 - B3FFF.</summary>
        B,

        /// <summary>Internal Auxiliary Relay (Bit). Range: MR0 - MR99915.</summary>
        MR,

        /// <summary>Latch Relay (Bit). Range: LR0 - LR99915.</summary>
        LR,

        /// <summary>Control Relay (Bit). Range: CR0 - CR7915.</summary>
        CR,

        /// <summary>Virtual Relay (Bit, Hex addressing). Range: VB0 - VB3FFF.</summary>
        VB,

        /// <summary>Data Memory (Word/DWord). Range: DM0 - DM65535.</summary>
        DM,

        /// <summary>Extended Data Memory (Word/DWord). Range: EM0 - EM65535.</summary>
        EM,

        /// <summary>File Register (Word/DWord). Range: FM0 - FM32767.</summary>
        FM,

        /// <summary>File Register Bank (Word/DWord). Range: ZF0 - ZF131071.</summary>
        ZF,

        /// <summary>Link Register (Word/DWord, Hex addressing). Range: W0 - W3FFF.</summary>
        W,

        /// <summary>Temporary Memory (Word/DWord). Range: TM0 - TM511.</summary>
        TM,

        /// <summary>Control Memory (Word/DWord). Range: CM0 - CM11999.</summary>
        CM,

        /// <summary>Virtual Memory (Word/DWord). Range: VM0 - VM59999.</summary>
        VM,

        /// <summary>Timer Contact (Bit). Range: T0 - T3999.</summary>
        T,

        /// <summary>Counter Contact (Bit). Range: C0 - C3999.</summary>
        C,

        /// <summary>Timer Preset / Set Value (32-bit Word). Range: TS0 - TS3999.</summary>
        TS,

        /// <summary>Timer Current Value (32-bit Word). Range: TC0 - TC3999.</summary>
        TC,

        /// <summary>Counter Preset / Set Value (32-bit Word). Range: CS0 - CS3999.</summary>
        CS,

        /// <summary>Counter Current Value (32-bit Word). Range: CC0 - CC3999.</summary>
        CC,

        /// <summary>High-speed Counter Contact (Bit). Range: CTH0 - CTH1.</summary>
        CTH,

        /// <summary>High-speed Counter Comparator (Bit). Range: CTC0 - CTC3.</summary>
        CTC
    }

    /// <summary>
    /// Data format suffixes for Keyence Host Link protocol (.U, .S, .D, .L, .F, .DF, .H).
    /// </summary>
    public enum KeyenceDataFormat
    {
        /// <summary>No format suffix or Bit device.</summary>
        None,

        /// <summary>.U - 16-bit Unsigned Integer (0 to 65535).</summary>
        WordUnsigned,

        /// <summary>.S - 16-bit Signed Integer (-32768 to 32767).</summary>
        WordSigned,

        /// <summary>.D - 32-bit Signed Integer.</summary>
        DWordSigned,

        /// <summary>.L - 32-bit Unsigned Integer.</summary>
        DWordUnsigned,

        /// <summary>.F - 32-bit Single-Precision Float.</summary>
        Float,

        /// <summary>.DF - 64-bit Double-Precision Float.</summary>
        Double,

        /// <summary>.H - 16-bit Hexadecimal notation.</summary>
        Hex
    }

    /// <summary>
    /// Operating modes for Keyence KV PLC CPU.
    /// </summary>
    public enum KeyencePlcMode
    {
        /// <summary>PLC is in RUN mode.</summary>
        Run = 0,

        /// <summary>PLC is in PROGRAM mode (stopped).</summary>
        Program = 1
    }
}
