using System;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWPLC.PlcLib.Omron;

namespace NWPLC
{

    /// <summary>
    /// Specialized client for Omron PLCs communicating over Ethernet using FINS/TCP (Port 9600).
    /// Supports CP Series (with CP1W-MODTCP61 or CP1W-CIF41/ETN), CJ Series (CJ1, CJ2), and CS Series controllers.
    /// </summary>
    public class NWOmronFinsTcp : NWOmronBase
    {
        private readonly OmronPlcModel _plcModel;

        /// <inheritdoc/>
        public override OmronTransportType TransportType
        {
            get { return OmronTransportType.FinsTcp; }
        }

        /// <inheritdoc/>
        public override OmronPlcModel Model
        {
            get { return _plcModel; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronFinsTcp"/> client.
        /// </summary>
        public NWOmronFinsTcp(
            string ipAddress = "192.168.250.1",
            int port = 9600,
            byte destinationNode = 0,
            byte sourceNode = 1,
            bool autoReconnect = true,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(autoReconnect)
        {
            if (string.IsNullOrEmpty(ipAddress))
            {
                IpAddress = "192.168.250.1";
            }
            else
            {
                IpAddress = ipAddress;
            }

            Port = port;
            DestinationNode = destinationNode;
            SourceNode = sourceNode;
            _plcModel = model;
        }
    }


    /// <summary>
    /// Backward-compatible alias for <see cref="NWOmronFinsTcp"/>.
    /// </summary>
    [Obsolete("Use NWOmronFinsTcp instead.", false)]
    public class OmronFinsTcp : NWOmronFinsTcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OmronFinsTcp"/> class.
        /// </summary>
        public OmronFinsTcp(
            string ipAddress = "192.168.250.1",
            int port = 9600,
            byte destinationNode = 0,
            byte sourceNode = 1,
            bool autoReconnect = true,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(ipAddress, port, destinationNode, sourceNode, autoReconnect, model)
        {
        }
    }

}
