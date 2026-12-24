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
    /// Specialized client for Omron CP Series PLCs (CP1E, CP1L, CP1H) connected directly via USB cable (Type-B port).
    /// </summary>
    public class NWOmronUsb : NWOmronBase
    {
        /// <inheritdoc/>
        public override OmronTransportType TransportType
        {
            get { return OmronTransportType.UsbDirect; }
        }

        /// <inheritdoc/>
        public override OmronPlcModel Model
        {
            get { return OmronPlcModel.CPSeries; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronUsb"/> client.
        /// </summary>
        public NWOmronUsb(
            string usbDevicePath = @"\\.\OmronUsb0",
            byte destinationNode = 0,
            byte sourceNode = 1,
            bool autoReconnect = true)
            : base(autoReconnect)
        {
            if (string.IsNullOrEmpty(usbDevicePath))
            {
                UsbDevicePath = @"\\.\OmronUsb0";
            }
            else
            {
                UsbDevicePath = usbDevicePath;
            }

            DestinationNode = destinationNode;
            SourceNode = sourceNode;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmronUsb"/> client specifying auto reconnect preference.
        /// </summary>
        public NWOmronUsb(bool autoReconnect)
            : this(@"\\.\OmronUsb0", 0, 1, autoReconnect)
        {
        }
    }


    /// <summary>
    /// Backward-compatible alias for <see cref="NWOmronUsb"/>.
    /// </summary>
    [Obsolete("Use NWOmronUsb instead.", false)]
    public class OmronCPUsb : NWOmronUsb
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OmronCPUsb"/> class.
        /// </summary>
        public OmronCPUsb(
            string usbDevicePath = @"\\.\OmronUsb0",
            byte destinationNode = 0,
            byte sourceNode = 1,
            bool autoReconnect = true)
            : base(usbDevicePath, destinationNode, sourceNode, autoReconnect)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="OmronCPUsb"/> class specifying auto reconnect preference.
        /// </summary>
        public OmronCPUsb(bool autoReconnect)
            : base(autoReconnect)
        {
        }
    }
}
