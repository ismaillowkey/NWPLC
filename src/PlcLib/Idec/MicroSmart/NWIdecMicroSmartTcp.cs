using System;
using NWPLC.PlcLib.Idec;

namespace NWPLC
{
    /// <summary>
    /// TCP communication client for IDEC MicroSmart PLC (FC4A / FC5A Pentra) over Modbus TCP (default port 502).
    /// </summary>
    /// <remarks>
    /// Exposes the same <see cref="IPlcClient"/> read/write API as <see cref="NWIdecFC6ATcp"/>;
    /// only the internal wire protocol differs (Modbus TCP instead of IDEC Maintenance ASCII).
    /// </remarks>
    public class NWIdecMicroSmartTcp : NWIdecBase
    {
        /// <inheritdoc/>
        public override IdecPlcModel Model
        {
            get
            {
                return IdecPlcModel.MicroSmart;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="NWIdecMicroSmartTcp"/>.
        /// </summary>
        public NWIdecMicroSmartTcp(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }

    /// <summary>
    /// Backward-compatibility alias class for <see cref="NWIdecMicroSmartTcp"/>.
    /// </summary>
    [Obsolete("Use NWIdecMicroSmartTcp instead.", false)]
    public class IdecMicroSmart : NWIdecMicroSmartTcp
    {
        /// <summary>
        /// Initializes a new instance of <see cref="IdecMicroSmart"/>.
        /// </summary>
        public IdecMicroSmart(string ipAddress = "192.168.0.1", int port = 502, byte stationId = 1, bool autoReconnect = true)
            : base(ipAddress, port, stationId, autoReconnect)
        {
        }
    }
}
