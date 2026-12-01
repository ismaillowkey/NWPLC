using System;
using NWPLC.PlcLib.Mitsubishi;

namespace NWPLC.PlcLibServer.Mitsubishi
{
    /// <summary>
    /// A decoded MC Protocol 3E binary request received by <see cref="NWMitsubishiFX5UEthernetServer"/>.
    /// </summary>
    public sealed class MitsubishiMcServerRequest
    {
        /// <summary>Network number from the request header (byte 2).</summary>
        public byte NetworkNumber { get; internal set; }

        /// <summary>PC number from the request header (byte 3).</summary>
        public byte PcNumber { get; internal set; }

        /// <summary>Destination module I/O number from the request header (bytes 4-5, little-endian).</summary>
        public ushort DestinationModuleIo { get; internal set; }

        /// <summary>Destination module station number from the request header (byte 6).</summary>
        public byte DestinationModuleStation { get; internal set; }

        /// <summary>Monitoring timer in units of 250 ms.</summary>
        public ushort MonitoringTimer { get; internal set; }

        /// <summary>MC command word (0x0401 batch read, 0x1401 batch write).</summary>
        public ushort Command { get; internal set; }

        /// <summary>MC sub-command word (0x0000 word units, 0x0001 bit units).</summary>
        public ushort SubCommand { get; internal set; }

        /// <summary>24-bit device number exactly as it arrived on the wire.</summary>
        public int DeviceNumber { get; internal set; }

        /// <summary>Device code byte (0xA8 = D, 0x90 = M, 0x9C = X, ...).</summary>
        public byte DeviceCode { get; internal set; }

        /// <summary>Number of device points requested.</summary>
        public int Points { get; internal set; }

        /// <summary>Write payload exactly as it arrived after the point count (empty for reads).</summary>
        public byte[] Payload { get; internal set; }

        internal MitsubishiMcServerRequest()
        {
            Payload = new byte[0];
        }

        /// <summary>True when the request is a batch read (0x0401).</summary>
        public bool IsRead
        {
            get { return Command == MitsubishiMcProtocol.CommandBatchRead; }
        }

        /// <summary>True when the request is a batch write (0x1401).</summary>
        public bool IsWrite
        {
            get { return Command == MitsubishiMcProtocol.CommandBatchWrite; }
        }

        /// <summary>True when the request addresses word units (sub-command 0x0000).</summary>
        public bool IsWordUnits
        {
            get { return SubCommand == MitsubishiMcProtocol.SubCommandWord; }
        }

        /// <summary>True when the request addresses bit units (sub-command 0x0001).</summary>
        public bool IsBitUnits
        {
            get { return SubCommand == MitsubishiMcProtocol.SubCommandBit; }
        }

        /// <inheritdoc/>
        public override string ToString()
        {
            string commandText;
            if (IsRead)
            {
                commandText = "READ";
            }
            else if (IsWrite)
            {
                commandText = "WRITE";
            }
            else
            {
                commandText = "CMD 0x" + Command.ToString("X4");
            }

            string unitsText;
            if (IsWordUnits)
            {
                unitsText = "words";
            }
            else if (IsBitUnits)
            {
                unitsText = "bits";
            }
            else
            {
                unitsText = "sub 0x" + SubCommand.ToString("X4");
            }

            return commandText + " " + Points + " " + unitsText +
                   " @ device 0x" + DeviceCode.ToString("X2") +
                   " number " + DeviceNumber;
        }
    }
}