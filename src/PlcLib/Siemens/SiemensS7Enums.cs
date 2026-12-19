using System;

namespace NWPLC.PlcLib.Siemens
{
    /// <summary>
    /// Siemens S7 memory area codes used by S7comm Read Var / Write Var requests.
    /// </summary>
    public enum SiemensS7Area
    {
        /// <summary>Process image inputs (I). Code 0x81.</summary>
        Inputs = 0x81,

        /// <summary>Process image outputs (Q). Code 0x82.</summary>
        Outputs = 0x82,

        /// <summary>Bit memory / flags (M). Code 0x83.</summary>
        Memory = 0x83,

        /// <summary>Data Block (DB). Code 0x84.</summary>
        DataBlock = 0x84
    }

    /// <summary>
    /// Element size declared by a Siemens absolute address (MW, MD, DBW, DBD, etc.).
    /// </summary>
    public enum SiemensS7ElementSize
    {
        /// <summary>Single bit inside a byte (M0.0, I0.0, Q0.0, DB1.DBX0.0).</summary>
        Bit,

        /// <summary>8-bit byte element (MB, IB, QB, DBB).</summary>
        Byte,

        /// <summary>16-bit word element (MW, IW, QW, DBW).</summary>
        Word,

        /// <summary>32-bit element (MD, ID, QD, DBD).</summary>
        DWord,

        /// <summary>64-bit element (ML, IL, QL, DBL).</summary>
        LReal
    }
}