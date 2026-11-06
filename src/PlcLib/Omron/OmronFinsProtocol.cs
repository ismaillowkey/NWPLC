using System;

namespace NWPLC.PlcLib.Omron
{
    /// <summary>
    /// Omron FINS (Factory Interface Network Service) protocol frame builder and response parser.
    /// Used natively across Omron USB Direct (via WinUSB bulk endpoints), FINS/TCP, FINS/UDP, and Serial Host Link.
    /// </summary>
    public static class OmronFinsProtocol
    {
        private static int _sidCounter = 0;

        /// <summary>
        /// Gets the next thread-safe Service ID (SID) between 0 and 255.
        /// </summary>
        public static byte NextSid()
        {
            int next = System.Threading.Interlocked.Increment(ref _sidCounter);
            return (byte)(next & 0xFF);
        }

        /// <summary>
        /// Gets the FINS memory area code for word and bit operations.
        /// </summary>
        public static byte GetFinsAreaCode(OmronDeviceType deviceType, bool isBit)
        {
            if (isBit)
            {
                switch (deviceType)
                {
                    case OmronDeviceType.DM:
                    case OmronDeviceType.DMBit:
                        return 0x02; // DM Area bit

                    case OmronDeviceType.WR:
                    case OmronDeviceType.WRBit:
                        return 0x31; // Work Area bit

                    case OmronDeviceType.HR:
                    case OmronDeviceType.HRBit:
                        return 0x32; // Holding Area bit

                    case OmronDeviceType.AR:
                    case OmronDeviceType.ARBit:
                        return 0x33; // Auxiliary Area bit

                    case OmronDeviceType.TIM:
                        return 0x09; // Timer completion flag (bit)

                    case OmronDeviceType.CNT:
                        return 0x09; // Counter completion flag (bit)

                    case OmronDeviceType.CIO:
                    case OmronDeviceType.CIOBit:
                    default:
                        return 0x30; // CIO Area bit
                }
            }
            else
            {
                switch (deviceType)
                {
                    case OmronDeviceType.DM:
                    case OmronDeviceType.DMBit:
                        return 0x82; // DM Area word

                    case OmronDeviceType.WR:
                    case OmronDeviceType.WRBit:
                        return 0xB1; // Work Area word

                    case OmronDeviceType.HR:
                    case OmronDeviceType.HRBit:
                        return 0xB2; // Holding Area word

                    case OmronDeviceType.AR:
                    case OmronDeviceType.ARBit:
                        return 0xB3; // Auxiliary Area word

                    case OmronDeviceType.TIM:
                        return 0x89; // Timer PV word

                    case OmronDeviceType.CNT:
                        return 0x89; // Counter PV word

                    case OmronDeviceType.CIO:
                    case OmronDeviceType.CIOBit:
                    default:
                        return 0xB0; // CIO Area word
                }
            }
        }

        /// <summary>
        /// Builds a standard 10-byte FINS Header.
        /// </summary>
        public static byte[] BuildFinsHeader(byte icf, byte dna, byte da1, byte da2, byte sna, byte sa1, byte sa2, byte sid)
        {
            return new byte[]
            {
                icf,        // [0] ICF (0x80)
                0x00,       // [1] RSV (Reserved)
                0x02,       // [2] GCT (Gateway Count = 2)
                dna,        // [3] DNA
                da1,        // [4] DA1
                da2,        // [5] DA2
                sna,        // [6] SNA
                sa1,        // [7] SA1
                sa2,        // [8] SA2
                sid         // [9] SID
            };
        }

        /// <summary>
        /// Builds a FINS Memory Area Read Command frame (Command 01 01).
        /// </summary>
        public static byte[] BuildReadCommand(byte sid, byte areaCode, ushort wordAddress, byte bitIndex, ushort count, byte da1 = 0, byte sa1 = 1)
        {
            byte[] frame = new byte[18];
            frame[0] = 0x80; // ICF: Response required
            frame[1] = 0x00; // RSV
            frame[2] = 0x02; // GCT
            frame[3] = 0x00; // DNA
            frame[4] = da1;  // DA1 (Target node)
            frame[5] = 0x00; // DA2
            frame[6] = 0x00; // SNA
            frame[7] = sa1;  // SA1 (Source node)
            frame[8] = 0x00; // SA2
            frame[9] = sid;  // SID

            // Command (2 bytes): 01 01 (Memory Area Read)
            frame[10] = 0x01;
            frame[11] = 0x01;

            // Parameters (6 bytes)
            frame[12] = areaCode;
            frame[13] = (byte)(wordAddress >> 8);
            frame[14] = (byte)(wordAddress & 0xFF);
            frame[15] = bitIndex;
            frame[16] = (byte)(count >> 8);
            frame[17] = (byte)(count & 0xFF);

            return frame;
        }

        /// <summary>
        /// Builds a FINS Memory Area Write Command frame for words (Command 01 02).
        /// </summary>
        public static byte[] BuildWriteWordsCommand(byte sid, byte areaCode, ushort wordAddress, ushort[] values, byte da1 = 0, byte sa1 = 1)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Values array to write cannot be empty.", nameof(values));
            }

            ushort count = (ushort)values.Length;
            byte[] frame = new byte[18 + (count * 2)];

            frame[0] = 0x80;
            frame[1] = 0x00;
            frame[2] = 0x02;
            frame[3] = 0x00;
            frame[4] = da1;
            frame[5] = 0x00;
            frame[6] = 0x00;
            frame[7] = sa1;
            frame[8] = 0x00;
            frame[9] = sid;

            frame[10] = 0x01;
            frame[11] = 0x02;

            frame[12] = areaCode;
            frame[13] = (byte)(wordAddress >> 8);
            frame[14] = (byte)(wordAddress & 0xFF);
            frame[15] = 0x00;
            frame[16] = (byte)(count >> 8);
            frame[17] = (byte)(count & 0xFF);

            for (int i = 0; i < count; i++)
            {
                int offset = 18 + (i * 2);
                frame[offset] = (byte)(values[i] >> 8);
                frame[offset + 1] = (byte)(values[i] & 0xFF);
            }

            return frame;
        }

        /// <summary>
        /// Builds a FINS Memory Area Write Command frame for a single bit (Command 01 02).
        /// </summary>
        public static byte[] BuildWriteBitCommand(byte sid, byte areaCode, ushort wordAddress, byte bitIndex, bool value, byte da1 = 0, byte sa1 = 1)
        {
            return BuildWriteBitsCommand(sid, areaCode, wordAddress, bitIndex, new bool[] { value }, da1, sa1);
        }

        /// <summary>
        /// Builds a FINS Memory Area Write Command frame for multiple consecutive bits (Command 01 02).
        /// </summary>
        public static byte[] BuildWriteBitsCommand(byte sid, byte areaCode, ushort wordAddress, byte bitIndex, bool[] values, byte da1 = 0, byte sa1 = 1)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Boolean values array cannot be empty.", nameof(values));
            }

            ushort count = (ushort)values.Length;
            byte[] frame = new byte[18 + count];

            frame[0] = 0x80;
            frame[1] = 0x00;
            frame[2] = 0x02;
            frame[3] = 0x00;
            frame[4] = da1;
            frame[5] = 0x00;
            frame[6] = 0x00;
            frame[7] = sa1;
            frame[8] = 0x00;
            frame[9] = sid;

            frame[10] = 0x01;
            frame[11] = 0x02;

            frame[12] = areaCode;
            frame[13] = (byte)(wordAddress >> 8);
            frame[14] = (byte)(wordAddress & 0xFF);
            frame[15] = bitIndex;
            frame[16] = (byte)(count >> 8);
            frame[17] = (byte)(count & 0xFF);

            for (int i = 0; i < count; i++)
            {
                if (values[i])
                {
                    frame[18 + i] = 0x01;
                }
                else
                {
                    frame[18 + i] = 0x00;
                }
            }

            return frame;
        }

        /// <summary>
        /// Parses a raw FINS response packet and validates completion codes (MRES &amp; SRES).
        /// </summary>
        public static PlcResult<byte[]> ParseFinsResponse(byte[] response)
        {
            if (response == null || response.Length < 14)
            {
                return PlcResult<byte[]>.Fail("FINS response frame is too short or empty.", -103);
            }

            byte mres = response[12];
            byte sres = response[13];

            if (mres != 0x00 || sres != 0x00)
            {
                string desc = GetFinsErrorDescription(mres, sres);
                return PlcResult<byte[]>.Fail("Omron PLC returned FINS error (" + mres.ToString("X2") + " " + sres.ToString("X2") + "): " + desc, (mres << 8) | sres);
            }

            int dataLength = response.Length - 14;
            byte[] data = new byte[dataLength];
            if (dataLength > 0)
            {
                Array.Copy(response, 14, data, 0, dataLength);
            }

            return PlcResult<byte[]>.Ok(data);
        }

        private static string GetFinsErrorDescription(byte mres, byte sres)
        {
            if (mres == 0x01)
            {
                return "Local node error (not in network or busy).";
            }
            if (mres == 0x02)
            {
                return "Destination node error (unit missing or no response).";
            }
            if (mres == 0x03)
            {
                return "Controller error or communications controller error.";
            }
            if (mres == 0x04)
            {
                return "Service unsupported (unsupported command code).";
            }
            if (mres == 0x05)
            {
                return "Routing table error.";
            }
            if (mres == 0x10)
            {
                return "Command format error (length too long or too short).";
            }
            if (mres == 0x11)
            {
                return "Parameter error (address out of range or illegal memory area).";
            }
            if (mres == 0x20)
            {
                return "Read limit exceeded.";
            }
            if (mres == 0x21)
            {
                return "Write limit exceeded.";
            }
            if (mres == 0x22)
            {
                return "Status error (PLC is in write-protected mode or RUN mode).";
            }
            if (mres == 0x23)
            {
                return "Unit error (hardware memory unit missing).";
            }
            if (mres == 0x24)
            {
                return "Access right error.";
            }
            if (mres == 0x25)
            {
                return "Abort error.";
            }
            return "General FINS response error.";
        }
    }
}
