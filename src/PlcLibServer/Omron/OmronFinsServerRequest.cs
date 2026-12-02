using System;

namespace NWPLC.PlcLibServer.Omron
{
    /// <summary>
    /// Describes one FINS/TCP request processed by <see cref="NWPLC.NWOmronFinsTcpServer"/>.
    /// </summary>
    public sealed class OmronFinsServerRequest
    {
        public DateTime Timestamp { get; }
        public string RemoteEndPoint { get; }
        public ushort CommandCode { get; }
        public byte AreaCode { get; }
        public ushort WordAddress { get; }
        public byte BitIndex { get; }
        public ushort Count { get; }
        public ushort EndCode { get; }

        public bool IsAccepted
        {
            get { return EndCode == 0x0000; }
        }

        public OmronFinsServerRequest(
            DateTime timestamp,
            string remoteEndPoint,
            ushort commandCode,
            byte areaCode,
            ushort wordAddress,
            byte bitIndex,
            ushort count,
            ushort endCode)
        {
            Timestamp = timestamp;
            RemoteEndPoint = remoteEndPoint;
            CommandCode = commandCode;
            AreaCode = areaCode;
            WordAddress = wordAddress;
            BitIndex = bitIndex;
            Count = count;
            EndCode = endCode;
        }

        public override string ToString()
        {
            string cmdName = "0x" + CommandCode.ToString("X4");
            if (CommandCode == 0x0101) cmdName = "READ(0101)";
            else if (CommandCode == 0x0102) cmdName = "WRITE(0102)";
            else if (CommandCode == 0x0501) cmdName = "CPU_INFO(0501)";

            string status = "OK";
            if (!IsAccepted)
            {
                status = "END=0x" + EndCode.ToString("X4");
            }

            return "FINS [" + RemoteEndPoint + "] " + cmdName +
                   " Area=0x" + AreaCode.ToString("X2") +
                   " Addr=" + WordAddress + "." + BitIndex.ToString("D2") +
                   " Cnt=" + Count + " -> " + status;
        }
    }
}
