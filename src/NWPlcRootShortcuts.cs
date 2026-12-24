using System;
using NWPLC.PlcLib.Delta;
using NWPLC.PlcLib.Haiwell;
using NWPLC.PlcLib.Idec;
using NWPLC.PlcLib.Keyence;
using NWPLC.PlcLib.Mitsubishi;
using NWPLC.PlcLib.Modbus;
using NWPLC.PlcLib.Omron;
using NWPLC.PlcLib.Schneider;
using NWPLC.PlcLib.Siemens;

namespace NWPLC
{
    /// <summary>
    /// Root-level shortcut client for Modbus TCP (<see cref="NWModbusTcp"/>).
    /// </summary>
    public class NWModbus : NWModbusTcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWModbus"/> (Modbus TCP) client.
        /// </summary>
        public NWModbus(string ip = "127.0.0.1", int port = 502, byte slaveId = 1, bool autoReconnect = true)
            : base(ip, port, slaveId, zeroBasedAddressing: false, autoReconnect: autoReconnect)
        {
        }
    }

    /// <summary>
    /// Root-level shortcut client for Omron FINS/TCP (<see cref="NWOmronFinsTcp"/>).
    /// For UDP, Serial, or USB, see <see cref="NWOmronFinsUdp"/>, <see cref="NWOmronSerial"/>, and <see cref="NWOmronUsb"/> in <c>NWPLC.PlcLib.Omron</c>.
    /// </summary>
    public class NWOmron : NWOmronFinsTcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWOmron"/> (FINS/TCP) client.
        /// </summary>
        public NWOmron(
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

    /// <summary>
    /// Root-level shortcut client for Haiwell TCP (<see cref="NWHaiwellTcp"/>).
    /// For UDP or Serial, see <see cref="NWHaiwellUdp"/> and <see cref="NWHaiwellSerial"/> in <c>NWPLC.PlcLib.Haiwell</c>.
    /// </summary>
    public class NWHaiwell : NWHaiwellTcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWHaiwell"/> (TCP) client.
        /// </summary>
        public NWHaiwell(string ip = "192.168.1.111", int port = 502, byte slaveId = 1, bool autoReconnect = true)
            : base(ip, port, slaveId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Root-level shortcut client for IDEC MicroSmart FC6A TCP (<see cref="NWIdecFC6ATcp"/>).
    /// For MicroSmart 5A or Micro3, see <see cref="NWIdecMicroSmartTcp"/> and <see cref="NWIdecMicroTcp"/>.
    /// </summary>
    public class NWIdec : NWIdecFC6ATcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWIdec"/> (FC6A TCP) client.
        /// </summary>
        public NWIdec(string ipAddress = "192.168.0.1", int port = 2101, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Root-level shortcut client for Keyence KV Upper Link TCP (<see cref="NWKeyenceTcp"/>).
    /// For UDP, see <see cref="NWKeyenceUdp"/>.
    /// </summary>
    public class NWKeyence : NWKeyenceTcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWKeyence"/> (KV TCP) client.
        /// Supports KV-5000 / KV-3000 / KV-7000 / KV-8000 / KV-Nano.
        /// </summary>
        public NWKeyence(string ipAddress = "192.168.0.10", int port = 8501, bool autoReconnect = true)
            : base(ipAddress, port, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Root-level shortcut client for Schneider Modicon M221 TCP (<see cref="NWSchneiderM221Tcp"/>).
    /// For M241 or M251, see <see cref="NWSchneiderM241Tcp"/> and <see cref="NWSchneiderM251Tcp"/> in <c>NWPLC.PlcLib.Schneider</c>.
    /// </summary>
    public class NWSchneider : NWSchneiderM221Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWSchneider"/> (M221 TCP) client.
        /// </summary>
        public NWSchneider(string ipAddress = "192.168.0.1", int port = 502, byte unitId = 1, bool autoReconnect = true)
            : base(ipAddress, port, unitId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Root-level shortcut client for Mitsubishi MELSEC FX5U Ethernet (<see cref="NWMitsubishiFX5UEthernet"/>).
    /// Implements MC Protocol 3E frame (binary) over TCP.
    /// </summary>
    public class NWMitsubishi : NWMitsubishiFX5UEthernet
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWMitsubishi"/> (FX5U MC Protocol 3E) client.
        /// </summary>
        public NWMitsubishi(string ipAddress = "192.168.0.10", int port = 5007, bool autoReconnect = true)
            : base(ipAddress, port, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Root-level shortcut client for Siemens S7-1200 / S7-1500 absolute addressing
    /// (<see cref="NWSiemensS7Tcp"/>). Implements S7comm over ISO-on-TCP (port 102).
    /// Supports M0.0, MW100, I0.0, Q0.0 and DB1.DBW0 style addresses.
    /// </summary>
    public class NWSiemens : NWSiemensS7Tcp
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWSiemens"/> (S7comm TCP) client.
        /// </summary>
        public NWSiemens(
            string ipAddress = "192.168.0.1",
            int port = 102,
            int rack = 0,
            int slot = 1,
            bool autoReconnect = true)
            : base(ipAddress, port, rack, slot, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Root-level shortcut client for Delta DVP-Series Ethernet (<see cref="NWDeltaDVPEthernet"/>).
    /// Implements Modbus TCP over Ethernet (Default Port: 502).
    /// </summary>
    public class NWDelta : NWDeltaDVPEthernet
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="NWDelta"/> (Delta DVP Ethernet) client.
        /// </summary>
        public NWDelta(
            string ipAddress = "192.168.1.5",
            int port = 502,
            byte stationId = 1,
            bool autoReconnect = false)
            : base(ipAddress: ipAddress, port: port, stationId: stationId, autoReconnect: autoReconnect)
        {
        }
    }
}
