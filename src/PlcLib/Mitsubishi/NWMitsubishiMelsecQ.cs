using System;

namespace NWPLC
{
    /// <summary>
    /// Ethernet client for Mitsubishi MELSEC-Q series Built-in Ethernet CPU (QnUDE / QnUDEH)
    /// using MC Protocol 3E frame (binary) over TCP or UDP.
    /// Set <see cref="NWMitsubishiQJ71E71Ethernet.UseUDP"/> to <c>true</c> for UDP transport (default: <c>false</c> = TCP).
    /// Supports Q-series hex devices (X, Y, DX, DY, B, W, SB, SW), decimal devices (M, L, F, V, S, SM, SD, D, R, ZR,
    /// TS/TC/TN, SS/SC/SN, CS/CC/CN, Z), and bit-in-word access (D100.5, SD0.0, W0.0, SW0.0, R0.0, ZR0.0).
    /// </summary>
    public class NWMitsubishiMelsecQ : NWMitsubishiQJ71E71Ethernet
    {
        /// <summary>
        /// Initializes a new instance of <see cref="NWMitsubishiMelsecQ"/>
        /// (Default Port: 5000, Default UseUDP: false, Default AutoReconnect: false, Default ByteOrder: ABCD).
        /// </summary>
        public NWMitsubishiMelsecQ(
            string ipAddress = "192.168.0.10",
            int port = 5000,
            bool autoReconnect = false,
            bool useUdp = false,
            byte networkNumber = 0)
            : base(ipAddress, port, autoReconnect, useUdp)
        {
            NetworkNumber = networkNumber;
        }
    }
}
