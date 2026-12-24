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
    /// Specialized client for Omron PLCs (CJ, CS, CP Series) communicating over Serial Port (RS-232 / RS-422 / RS-485)
    /// using Omron Host Link FINS protocol ("@00FA...[FCS]*\r").
    /// </summary>
    public class NWOmronSerial : NWOmronBase
    {
        private readonly OmronPlcModel _plcModel;

        /// <inheritdoc/>
        public override OmronTransportType TransportType
        {
            get { return OmronTransportType.SerialHostLink; }
        }

        /// <inheritdoc/>
        public override OmronPlcModel Model
        {
            get { return _plcModel; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronSerial"/> client.
        /// </summary>
        public NWOmronSerial(
            string portName = "COM1",
            int baudRate = 9600,
            Parity parity = Parity.Even,
            int dataBits = 7,
            StopBits stopBits = StopBits.Two,
            byte unitNumber = 0,
            bool autoReconnect = true,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(autoReconnect)
        {
            if (string.IsNullOrEmpty(portName))
            {
                PortName = "COM1";
            }
            else
            {
                PortName = portName;
            }

            BaudRate = baudRate;
            Parity = parity;
            DataBits = dataBits;
            StopBits = stopBits;
            UnitNumber = unitNumber;
            DestinationNode = unitNumber;
            SourceNode = 0;
            _plcModel = model;
        }
    }

    /// <summary>
    /// Backward-compatible alias for <see cref="NWOmronSerial"/>.
    /// </summary>
    [Obsolete("Use NWOmronSerial instead.", false)]
    public class OmronSerialCJCSCP : NWOmronSerial
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OmronSerialCJCSCP"/> class.
        /// </summary>
        public OmronSerialCJCSCP(
            string portName = "COM1",
            int baudRate = 9600,
            Parity parity = Parity.Even,
            int dataBits = 7,
            StopBits stopBits = StopBits.Two,
            byte unitNumber = 0,
            bool autoReconnect = true,
            OmronPlcModel model = OmronPlcModel.CPSeries)
            : base(portName, baudRate, parity, dataBits, stopBits, unitNumber, autoReconnect, model)
        {
        }
    }

}
