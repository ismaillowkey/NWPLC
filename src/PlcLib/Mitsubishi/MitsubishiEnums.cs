using System;

namespace NWPLC.PlcLib.Mitsubishi
{
    /// <summary>
    /// Device / memory types for Mitsubishi FX5U PLC accessed through MC Protocol (3E frame, binary).
    /// Device names, MC device codes, radix, and address limits are aligned with the C++ driver
    /// specification MITSUBISHI_FX5U_ETHERNET.dll (33 device records).
    /// </summary>
    public enum MitsubishiDeviceType
    {
        /// <summary>Link Special Relay Local Station (Bit). Code 0x55, decimal, 0 - 1023.</summary>
        LCS,

        /// <summary>Link Special Relay Other Station (Bit). Code 0x54, decimal, 0 - 1023.</summary>
        LCC,

        /// <summary>Link Special Register Local Station (Word). Code 0x56, decimal, 0 - 1023.</summary>
        LCN,

        /// <summary>Link Register Z (Word). Code 0x62, decimal, 0 - 1.</summary>
        LZ,

        /// <summary>Special Relay (Bit). Code 0x91, decimal, 0 - 9999.</summary>
        SM,

        /// <summary>Special Register (Word). Code 0xA9, decimal, 0 - 11999.</summary>
        SD,

        /// <summary>Input Relay (Bit). Code 0x9C, octal, 0 - 1023.</summary>
        X,

        /// <summary>Output Relay (Bit). Code 0x9D, octal, 0 - 1023.</summary>
        Y,

        /// <summary>Internal Relay (Bit). Code 0x90, decimal, 0 - 32767.</summary>
        M,

        /// <summary>Latch Relay (Bit). Code 0x92, decimal, 0 - 32767.</summary>
        L,

        /// <summary>Annunciator (Bit). Code 0x93, decimal, 0 - 32767.</summary>
        F,

        /// <summary>Link Relay (Bit). Code 0xA0, hexadecimal, 0 - 32767.</summary>
        B,

        /// <summary>Data Register (Word). Code 0xA8, decimal, 0 - 7999.</summary>
        D,

        /// <summary>File Register (Word). Code 0xAF, decimal, 0 - 32767.</summary>
        R,

        /// <summary>Link Register (Word). Code 0xB4, hexadecimal, 0 - 32767.</summary>
        W,

        /// <summary>Timer Contact (Bit). Code 0xC1, decimal, 0 - 1023.</summary>
        TS,

        /// <summary>Timer Coil (Bit). Code 0xC0, decimal, 0 - 1023.</summary>
        TC,

        /// <summary>Timer Current Value (Word). Code 0xC2, decimal, 0 - 1023.</summary>
        TN,

        /// <summary>Retentive Timer Contact (Bit). Code 0xC7, decimal, 0 - 1023.</summary>
        SS,

        /// <summary>Retentive Timer Coil (Bit). Code 0xC6, decimal, 0 - 1023.</summary>
        SC,

        /// <summary>Retentive Timer Current Value (Word). Code 0xC8, decimal, 0 - 1023.</summary>
        SN,

        /// <summary>Counter Contact (Bit). Code 0xC4, decimal, 0 - 1023.</summary>
        CS,

        /// <summary>Counter Coil (Bit). Code 0xC3, decimal, 0 - 1023.</summary>
        CC,

        /// <summary>Counter Current Value (Word). Code 0xC5, decimal, 0 - 1023.</summary>
        CN,

        /// <summary>Link Special Relay (Bit). Code 0xA1, hexadecimal, 0 - 32767.</summary>
        SB,

        /// <summary>Link Special Register (Word). Code 0xB5, hexadecimal, 0 - 32767.</summary>
        SW,

        /// <summary>Step Relay (Bit). Code 0x98, decimal, 0 - 4095.</summary>
        S,

        /// <summary>Index Register (Word). Code 0xCC, decimal, 0 - 19.</summary>
        Z,

        /// <summary>Data Register accessed bit-wise (Bit access on D). Uses D code 0xA8, address = D number * 16 + bit.</summary>
        DBit,

        /// <summary>Special Register accessed bit-wise (Bit access on SD). Uses SD code 0xA9, address = SD number * 16 + bit.</summary>
        SDBit,

        /// <summary>File Register accessed bit-wise (Bit access on R). Uses R code 0xAF, address = R number * 16 + bit.</summary>
        RBit,

        /// <summary>Link Special Register accessed bit-wise (Bit access on SW). Uses SW code 0xB5, address = SW number * 16 + bit.</summary>
        SWBit,

        /// <summary>Link Register accessed bit-wise (Bit access on W). Uses W code 0xB4, address = W number * 16 + bit.</summary>
        WBit
    }
    }