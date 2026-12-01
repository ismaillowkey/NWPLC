using System;
using NWPLC.PlcLib.Idec;

namespace NWPLC.PlcLibServer.Idec
{
    /// <summary>
    /// Wire protocol a running IDEC server speaks.
    /// The IDEC client picks its transport from the TCP port
    /// (<c>Port == 502</c> = Modbus TCP, any other port = IDEC Maintenance ASCII),
    /// so the server defaults to the same rule.
    /// </summary>
    public enum IdecServerTransport
    {
        /// <summary>Modbus TCP (port 502).</summary>
        ModbusTcp = 0,

        /// <summary>IDEC Maintenance / Computer Link ASCII (port 2101).</summary>
        MaintenanceAscii = 1
    }

    /// <summary>
    /// One request decoded by the IDEC server, already resolved to a memory area and index.
    /// Instances are handed to <c>NWIdecTcpServer.RequestReceived</c> subscribers.
    /// </summary>
    public sealed class IdecServerRequest
    {
        /// <summary>Transport the request arrived on.</summary>
        public IdecServerTransport Transport { get; internal set; }

        /// <summary>Station / slave number carried by the request (1-255).</summary>
        public byte Station { get; internal set; }

        /// <summary>True for a read request, false for a write request.</summary>
        public bool IsRead { get; internal set; }

        /// <summary>True when the request addresses single bits, false when it addresses 16-bit words.</summary>
        public bool IsBitAccess { get; internal set; }

        /// <summary>Resolved memory area.</summary>
        public IdecServerArea Area { get; internal set; }

        /// <summary>Device letter as it appeared on the wire ("D", "M", "X", "Y", "T", "C").</summary>
        public string DeviceCode { get; internal set; } = string.Empty;

        /// <summary>First device index addressed by the request.</summary>
        public int StartIndex { get; internal set; }

        /// <summary>Number of bits or words addressed by the request.</summary>
        public int Count { get; internal set; }

        /// <summary>Word values carried by a word write, otherwise an empty array.</summary>
        public ushort[] WordValues { get; internal set; } = new ushort[0];

        /// <summary>Bit values carried by a bit write, otherwise an empty array.</summary>
        public bool[] BitValues { get; internal set; } = new bool[0];

        /// <summary>Modbus function code, or 0 for Maintenance ASCII requests.</summary>
        public byte ModbusFunctionCode { get; internal set; }

        /// <summary>Raw Modbus start address, or the decoded device number for Maintenance ASCII.</summary>
        public int RawAddress { get; internal set; }

        /// <summary>Decoded Maintenance ASCII request text (without ENQ / BCC / CR), or empty for Modbus.</summary>
        public string RawText { get; internal set; } = string.Empty;

        /// <inheritdoc/>
        public override string ToString()
        {
            string access;
            if (IsBitAccess)
            {
                access = "bit";
            }
            else
            {
                access = "word";
            }

            string verb;
            if (IsRead)
            {
                verb = "Read";
            }
            else
            {
                verb = "Write";
            }

            return verb + " " + Area + "[" + StartIndex + ".." + (StartIndex + Count - 1) + "] "
                + Count + " " + access + " station=" + Station;
        }
    }
}