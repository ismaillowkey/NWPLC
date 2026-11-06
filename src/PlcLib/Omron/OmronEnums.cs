using System;

namespace NWPLC.PlcLib.Omron
{
    /// <summary>
    /// Supported Omron PLC controller models.
    /// </summary>
    public enum OmronPlcModel
    {
        /// <summary>
        /// Omron CP Series with built-in USB peripheral port (CP1E, CP1L, CP1H).
        /// </summary>
        CPSeries = 0,

        /// <summary>
        /// Omron CJ Series (CJ1M, CJ2M, CJ1G, CJ1H).
        /// </summary>
        CJSeries = 1,

        /// <summary>
        /// Omron CS Series (CS1G, CS1H).
        /// </summary>
        CSSeries = 2
    }

    /// <summary>
    /// Omron memory area device types matching EBPro OMRON_CP_USB and OMRON_ETHERNET driver specifications.
    /// </summary>
    public enum OmronDeviceType
    {
        /// <summary>
        /// Data Memory Area (D) - 16-bit register (FINS Word Code: 0x82).
        /// </summary>
        DM = 0,

        /// <summary>
        /// CIO / Core I/O Area (CIO) - 16-bit word (FINS Word Code: 0xB0).
        /// </summary>
        CIO = 1,

        /// <summary>
        /// Work Area (W) - 16-bit internal relay word (FINS Word Code: 0xB1).
        /// </summary>
        WR = 2,

        /// <summary>
        /// Holding Area (H) - 16-bit retentive word (FINS Word Code: 0xB2).
        /// </summary>
        HR = 3,

        /// <summary>
        /// Auxiliary Area (A) - 16-bit system status word (FINS Word Code: 0xB3).
        /// </summary>
        AR = 4,

        /// <summary>
        /// Timer Completion Flag (T) - 1-bit contact (FINS Bit Code: 0x09) or PV Value (FINS Word Code: 0x89).
        /// </summary>
        TIM = 5,

        /// <summary>
        /// Counter Completion Flag (C) - 1-bit contact (FINS Bit Code: 0x09) or PV Value (FINS Word Code: 0x89).
        /// </summary>
        CNT = 6,

        /// <summary>
        /// Bit within CIO Area (CIO_Bit, e.g. CIO0.05).
        /// </summary>
        CIOBit = 7,

        /// <summary>
        /// Bit within Work Area (W_Bit, e.g. W0.01).
        /// </summary>
        WRBit = 8,

        /// <summary>
        /// Bit within Holding Area (H_Bit, e.g. H0.00).
        /// </summary>
        HRBit = 9,

        /// <summary>
        /// Bit within Auxiliary Area (A_Bit, e.g. A0.00).
        /// </summary>
        ARBit = 10,

        /// <summary>
        /// Bit within Data Memory Area (D_Bit, e.g. D100.15).
        /// </summary>
        DMBit = 11
    }

    /// <summary>
    /// Connection transport medium used for communicating with Omron PLC.
    /// </summary>
    public enum OmronTransportType
    {
        /// <summary>
        /// Direct USB connection via Omron USB driver / WinUSB pipe (Omron VID: 0x0590, PID: 0x005B).
        /// </summary>
        UsbDirect = 0,

        /// <summary>
        /// Virtual COM / Serial Host Link port (USB-to-Serial converter or CP1W-CIF01 serial option board).
        /// </summary>
        SerialHostLink = 1,

        /// <summary>
        /// Ethernet TCP connection via FINS/TCP (Port 9600).
        /// </summary>
        FinsTcp = 2,

        /// <summary>
        /// Ethernet UDP connection via FINS/UDP (Port 9600, connectionless datagram mode).
        /// Standard protocol used by Weintek HMI OMRON_ETHERNET driver.
        /// </summary>
        FinsUdp = 3
    }
}
