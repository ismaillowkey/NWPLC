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
    /// Specialized client for Omron PLCs communicating over Ethernet using FINS/UDP (Port 9600).
    /// </summary>
    public class NWOmronFinsUdp : NWOmronBase
    {
        private readonly OmronPlcModel _plcModel;

        /// <inheritdoc/>
        public override OmronTransportType TransportType
        {
            get { return OmronTransportType.FinsUdp; }
        }

        /// <inheritdoc/>
        public override OmronPlcModel Model
        {
            get { return _plcModel; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronFinsUdp"/> client.
        /// </summary>
        public NWOmronFinsUdp(
            string ipAddress = "192.168.2.32",
            int port = 9600,
            byte destinationNode = 1,
            byte sourceNode = 0,
            bool autoReconnect = true,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(autoReconnect)
        {
            if (string.IsNullOrEmpty(ipAddress))
            {
                IpAddress = "192.168.2.32";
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
    /// Backward-compatible alias for <see cref="NWOmronFinsUdp"/>.
    /// </summary>
    [Obsolete("Use NWOmronFinsUdp instead.", false)]
    public class OmronFinsUdp : NWOmronFinsUdp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OmronFinsUdp"/> class.
        /// </summary>
        public OmronFinsUdp(
            string ipAddress = "192.168.2.32",
            int port = 9600,
            byte destinationNode = 1,
            byte sourceNode = 0,
            bool autoReconnect = true,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(ipAddress, port, destinationNode, sourceNode, autoReconnect, model)
        {
        }
    }

}
