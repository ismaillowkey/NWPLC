using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Schneider;

namespace NWPLC
{

    /// <summary>
    /// Communication client for Schneider Electric Modicon M221 Series PLCs (TM221) over Modbus TCP.
    /// </summary>
    public class NWSchneiderM221Tcp : NWSchneiderBase
    {
        /// <inheritdoc/>
        public override SchneiderPlcModel Model
        {
            get { return SchneiderPlcModel.M221; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWSchneiderM221Tcp"/> class.
        /// </summary>
        public NWSchneiderM221Tcp(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias for <see cref="NWSchneiderM221Tcp"/>.
    /// </summary>
    [Obsolete("Use NWSchneiderM221Tcp instead.", false)]
    public class SchneiderM221 : NWSchneiderM221Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SchneiderM221"/> class.
        /// </summary>
        public SchneiderM221(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

}
