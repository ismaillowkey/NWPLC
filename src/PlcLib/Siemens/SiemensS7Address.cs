using System;
using System.Globalization;

namespace NWPLC.PlcLib.Siemens
{
    /// <summary>
    /// Address parser for Siemens S7 absolute addressing (I, Q, M and DB areas).
    /// Supports M0.0, I0.1, Q0.7, MB0, MW100, MD200, MF200, ML300, DB1.DBX0.0, DB1.DBB0,
    /// DB1.DBW0, DB1.DBD0 and DB1.DBL0. Data Blocks must be non-optimized in TIA Portal.
    /// </summary>
    public class SiemensS7Address
    {
        /// <summary>Original raw address string entered by the user.</summary>
        public string OriginalAddress { get; }

        /// <summary>Siemens memory area (Inputs, Outputs, Memory, DataBlock).</summary>
        public SiemensS7Area Area { get; }

        /// <summary>Data Block number (0 when the address is not in a DB).</summary>
        public int DbNumber { get; }

        /// <summary>Byte offset inside the memory area.</summary>
        public int ByteOffset { get; }

        /// <summary>Bit index 0-7 inside the byte, or -1 when the address is not a bit.</summary>
        public int BitIndex { get; }

        /// <summary>Element size declared by the address suffix.</summary>
        public SiemensS7ElementSize ElementSize { get; }

        /// <summary>Indicates whether the address targets a single bit.</summary>
        public bool IsBit
        {
            get
            {
                return BitIndex >= 0;
            }
        }

        /// <summary>Number of bytes represented by the declared element size (Bit and Byte = 1).</summary>
        public int ByteLength
        {
            get
            {
                if (ElementSize == SiemensS7ElementSize.Bit)
                {
                    return 1;
                }
                if (ElementSize == SiemensS7ElementSize.Byte)
                {
                    return 1;
                }
                if (ElementSize == SiemensS7ElementSize.Word)
                {
                    return 2;
                }
                if (ElementSize == SiemensS7ElementSize.DWord)
                {
                    return 4;
                }
                return 8;
            }
        }

        /// <summary>S7comm bit address (byte offset * 8 + bit index).</summary>
        public int BitAddress
        {
            get
            {
                if (BitIndex >= 0)
                {
                    return (ByteOffset * 8) + BitIndex;
                }
                return ByteOffset * 8;
            }
        }

        /// <summary>
        /// Initializes a new instance of <see cref="SiemensS7Address"/>.
        /// </summary>
        public SiemensS7Address(
            string originalAddress,
            SiemensS7Area area,
            int dbNumber,
            int byteOffset,
            int bitIndex,
            SiemensS7ElementSize elementSize)
        {
            OriginalAddress = originalAddress;
            Area = area;
            DbNumber = dbNumber;
            ByteOffset = byteOffset;
            BitIndex = bitIndex;
            ElementSize = elementSize;
        }

        /// <summary>
        /// Parses a Siemens absolute address string into a <see cref="SiemensS7Address"/> object.
        /// </summary>
        public static SiemensS7Address Parse(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("Address cannot be null or empty.", nameof(address));
            }

            string work = address.Trim().ToUpperInvariant();

            if (work.StartsWith("S=", StringComparison.Ordinal))
            {
                int semiIdx = work.IndexOf(';');
                if (semiIdx > 0)
                {
                    work = work.Substring(semiIdx + 1).Trim();
                }
            }

            if (work.Length == 0)
            {
                throw new FormatException("Address cannot be empty.");
            }

            if (work.StartsWith("DB", StringComparison.Ordinal))
            {
                return ParseDataBlock(address, work);
            }

            char areaChar = work[0];
            SiemensS7Area area;
            if (areaChar == 'I')
            {
                area = SiemensS7Area.Inputs;
            }
            else if (areaChar == 'Q')
            {
                area = SiemensS7Area.Outputs;
            }
            else if (areaChar == 'M')
            {
                area = SiemensS7Area.Memory;
            }
            else
            {
                throw new FormatException(
                    "Unrecognized Siemens address area '" + areaChar + "' in '" + address +
                    "'. Use I, Q, M or DB (examples: M0.0, MW100, Q0.1, DB1.DBW0).");
            }

            string rest = work.Substring(1);
            if (rest.Length == 0)
            {
                throw new FormatException("Missing offset after area '" + areaChar + "' in address: " + address);
            }

            char sizeChar = rest[0];
            // MF is a Float alias for the same four memory bytes as MD.
            if (area == SiemensS7Area.Memory && sizeChar == 'F')
            {
                sizeChar = 'D';
            }

            if (sizeChar == 'B' || sizeChar == 'W' || sizeChar == 'D' || sizeChar == 'L')
            {
                SiemensS7ElementSize size = ParseSizeChar(sizeChar, address);
                string offsetPart = rest.Substring(1);
                int byteOffset = ParseOffset(offsetPart, address);
                return new SiemensS7Address(address, area, 0, byteOffset, -1, size);
            }

            int parsedByte;
            int parsedBit;
            ParseBitOffset(rest, address, out parsedByte, out parsedBit);
            return new SiemensS7Address(address, area, 0, parsedByte, parsedBit, SiemensS7ElementSize.Bit);
        }

        private static SiemensS7Address ParseDataBlock(string originalAddress, string work)
        {
            string afterDb = work.Substring(2);
            int dotIdx = afterDb.IndexOf('.');
            if (dotIdx < 0)
            {
                throw new FormatException(
                    "DB address requires an element after the DB number (examples: DB1.DBX0.0, DB1.DBW0, DB1.DBD0): " +
                    originalAddress);
            }

            string dbPart = afterDb.Substring(0, dotIdx);
            int dbNumber = ParseOffset(dbPart, originalAddress);
            if (dbNumber <= 0 || dbNumber > 65535)
            {
                throw new FormatException("Data Block number must be between 1 and 65535 in address: " + originalAddress);
            }

            string rest = afterDb.Substring(dotIdx + 1).Trim();
            if (rest.StartsWith("DB", StringComparison.Ordinal))
            {
                rest = rest.Substring(2);
            }

            if (rest.Length == 0)
            {
                throw new FormatException(
                    "Missing DB element type (DBX/DBB/DBW/DBD/DBL) in address: " + originalAddress);
            }

            char sizeChar = rest[0];
            if (sizeChar == 'X')
            {
                int parsedByte;
                int parsedBit;
                ParseBitOffset(rest.Substring(1), originalAddress, out parsedByte, out parsedBit);
                return new SiemensS7Address(
                    originalAddress,
                    SiemensS7Area.DataBlock,
                    dbNumber,
                    parsedByte,
                    parsedBit,
                    SiemensS7ElementSize.Bit);
            }

            if (sizeChar == 'B' || sizeChar == 'W' || sizeChar == 'D' || sizeChar == 'L')
            {
                SiemensS7ElementSize size = ParseSizeChar(sizeChar, originalAddress);
                string offsetPart = rest.Substring(1);
                int byteOffset = ParseOffset(offsetPart, originalAddress);
                return new SiemensS7Address(
                    originalAddress,
                    SiemensS7Area.DataBlock,
                    dbNumber,
                    byteOffset,
                    -1,
                    size);
            }

            throw new FormatException(
                "Unrecognized DB element '" + sizeChar + "' in address: " + originalAddress +
                ". Use DBX (bit), DBB (byte), DBW (word), DBD (dword) or DBL (lreal).");
        }

        private static SiemensS7ElementSize ParseSizeChar(char sizeChar, string fullAddress)
        {
            if (sizeChar == 'B')
            {
                return SiemensS7ElementSize.Byte;
            }
            if (sizeChar == 'W')
            {
                return SiemensS7ElementSize.Word;
            }
            if (sizeChar == 'D')
            {
                return SiemensS7ElementSize.DWord;
            }
            if (sizeChar == 'L')
            {
                return SiemensS7ElementSize.LReal;
            }

            throw new FormatException("Unrecognized element size '" + sizeChar + "' in address: " + fullAddress);
        }

        private static void ParseBitOffset(string part, string fullAddress, out int byteOffset, out int bitIndex)
        {
            string bytePart = part;
            string? bitPart = null;

            int dotIdx = part.IndexOf('.');
            if (dotIdx >= 0)
            {
                bytePart = part.Substring(0, dotIdx);
                bitPart = part.Substring(dotIdx + 1);
                if (bitPart.IndexOf('.') >= 0)
                {
                    throw new FormatException("Too many separators in bit address: " + fullAddress);
                }
            }

            byteOffset = ParseOffset(bytePart, fullAddress);

            if (bitPart == null)
            {
                bitIndex = 0;
                return;
            }

            bitIndex = ParseOffset(bitPart, fullAddress);
            if (bitIndex > 7)
            {
                throw new FormatException("Bit index must be between 0 and 7 in address: " + fullAddress);
            }
        }

        private static int ParseOffset(string value, string fullAddress)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new FormatException("Missing numeric offset in address: " + fullAddress);
            }

            int parsed;
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed))
            {
                throw new FormatException(
                    "Invalid numeric offset '" + value + "' in address: " + fullAddress +
                    ". Absolute addresses must be plain decimal numbers.");
            }

            if (parsed < 0 || parsed > 0x1FFFFF)
            {
                throw new FormatException("Offset out of range (0-2097151) in address: " + fullAddress);
            }

            return parsed;
        }

        /// <summary>
        /// Returns the canonical representation of the Siemens address.
        /// </summary>
        public override string ToString()
        {
            if (Area == SiemensS7Area.DataBlock)
            {
                string dbPrefix = "DB" + DbNumber.ToString(CultureInfo.InvariantCulture) + ".";
                if (IsBit)
                {
                    return dbPrefix + "DBX" + ByteOffset.ToString(CultureInfo.InvariantCulture) +
                        "." + BitIndex.ToString(CultureInfo.InvariantCulture);
                }
                return dbPrefix + "DB" + SizeChar() + ByteOffset.ToString(CultureInfo.InvariantCulture);
            }

            string areaPrefix = AreaChar();
            if (IsBit)
            {
                return areaPrefix + ByteOffset.ToString(CultureInfo.InvariantCulture) +
                    "." + BitIndex.ToString(CultureInfo.InvariantCulture);
            }
            return areaPrefix + SizeChar() + ByteOffset.ToString(CultureInfo.InvariantCulture);
        }

        private string AreaChar()
        {
            if (Area == SiemensS7Area.Inputs)
            {
                return "I";
            }
            if (Area == SiemensS7Area.Outputs)
            {
                return "Q";
            }
            return "M";
        }

        private string SizeChar()
        {
            if (ElementSize == SiemensS7ElementSize.Byte)
            {
                return "B";
            }
            if (ElementSize == SiemensS7ElementSize.Word)
            {
                return "W";
            }
            if (ElementSize == SiemensS7ElementSize.DWord)
            {
                return "D";
            }
            if (ElementSize == SiemensS7ElementSize.LReal)
            {
                return "L";
            }
            return "X";
        }
    }
}
