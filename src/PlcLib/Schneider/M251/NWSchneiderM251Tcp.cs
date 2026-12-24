using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Schneider;

namespace NWPLC
{

    /// <summary>
    /// Communication client for Schneider Electric Modicon M251 Series PLCs over Modbus TCP.
    /// </summary>
    public class NWSchneiderM251Tcp : NWSchneiderBase
    {
        /// <inheritdoc/>
        public override SchneiderPlcModel Model
        {
            get { return SchneiderPlcModel.M251; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWSchneiderM251Tcp"/> class.
        /// </summary>
        public NWSchneiderM251Tcp(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWSchneiderM251Tcp"/>.
    /// </summary>
    [Obsolete("Use NWSchneiderM251Tcp instead.", false)]
    public class SchneiderM251 : NWSchneiderM251Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SchneiderM251"/> class.
        /// </summary>
        public SchneiderM251(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }
}
