using System;
using NWPLC.PlcLib.Idec;

namespace NWPLC
{
    /// <summary>
    /// TCP communication client for IDEC MicroSmart FC6A PLC (FC6A All-in-One and FC6A Plus)
    /// using the IDEC Maintenance / Computer Link ASCII protocol (default port 2101).
    /// </summary>
    /// <remarks>
    /// Exposes the exact same <see cref="IPlcClient"/> read/write API and <see cref="PlcErrorCode"/>
    /// error model as <see cref="NWIdecMicroSmartTcp"/> and <see cref="NWIdecMicroTcp"/>; only the
    /// internal wire protocol differs (IDEC Maintenance ASCII instead of Modbus TCP).
    /// </remarks>
    public class NWIdecFC6ATcp : NWIdecBase
    {
        /// <inheritdoc/>
        public override IdecPlcModel Model
        {
            get
            {
                return IdecPlcModel.FC6A;
            }
        }

        /// <inheritdoc/>
        protected override bool UseMaintenanceAscii
        {
            get
            {
                return true;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWIdecFC6ATcp"/>.
        /// </summary>
        public NWIdecFC6ATcp(string ipAddress = "192.168.0.1", int port = 2101, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWIdecFC6ATcp"/>.
    /// </summary>
    [Obsolete("Use NWIdecFC6ATcp instead.", false)]
    public class IdecMicroSmartFC6A : NWIdecFC6ATcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="IdecMicroSmartFC6A"/>.
        /// </summary>
        public IdecMicroSmartFC6A(string ipAddress = "192.168.0.1", int port = 2101, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }
}
