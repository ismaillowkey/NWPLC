using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Schneider;

namespace NWPLC
{

    /// <summary>
    /// Communication client for Schneider Electric Modicon M241 Series PLCs over Modbus TCP.
    /// </summary>
    public class NWSchneiderM241Tcp : NWSchneiderBase
    {
        /// <inheritdoc/>
        public override SchneiderPlcModel Model
        {
            get { return SchneiderPlcModel.M241; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWSchneiderM241Tcp"/> class.
        /// </summary>
        public NWSchneiderM241Tcp(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWSchneiderM241Tcp"/>.
    /// </summary>
    [Obsolete("Use NWSchneiderM241Tcp instead.", false)]
    public class SchneiderM241 : NWSchneiderM241Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SchneiderM241"/> class.
        /// </summary>
        public SchneiderM241(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

}
