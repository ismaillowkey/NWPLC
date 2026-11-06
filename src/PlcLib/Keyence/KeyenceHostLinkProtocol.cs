using System;
using System.Text;

namespace NWPLC.PlcLib.Keyence
{
    /// <summary>
    /// Pembangun dan pengurai perintah ASCII Keyence KV-Series Host Link melalui Ethernet (Default Port: 8501).
    /// </summary>
    public static class KeyenceHostLinkProtocol
    {
        /// <summary>
        /// Delimiter perintah Keyence Host Link (Carriage Return '\r').
        /// </summary>
        public const string Delimiter = "\r";

        /// <summary>
        /// Membangun perintah ASCII untuk membaca 1 atau beberapa memori perangkat secara berurutan (RD / RDS).
        /// </summary>
        public static string BuildReadCommand(KeyenceAddress address, ushort count, KeyenceDataFormat format = KeyenceDataFormat.None)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            string formatSuffix = GetFormatSuffix(format);
            if (string.IsNullOrEmpty(formatSuffix) && address.DataFormat != KeyenceDataFormat.None)
            {
                formatSuffix = GetFormatSuffix(address.DataFormat);
            }

            if (count <= 1)
            {
                return "RD " + address.DeviceCode + formatSuffix + Delimiter;
            }
            else
            {
                if (string.IsNullOrEmpty(formatSuffix) && !address.IsBit)
                {
                    formatSuffix = ".U";
                }
                return "RDS " + address.DeviceCode + formatSuffix + " " + count.ToString() + Delimiter;
            }
        }

        /// <summary>
        /// Membangun perintah ASCII untuk menulis 1 atau beberapa memori perangkat secara berurutan (WR / WRS).
        /// </summary>
        public static string BuildWriteCommand(KeyenceAddress address, string[] values, KeyenceDataFormat format = KeyenceDataFormat.None)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("Values array cannot be null or empty.", nameof(values));
            }

            string formatSuffix = GetFormatSuffix(format);
            if (string.IsNullOrEmpty(formatSuffix) && address.DataFormat != KeyenceDataFormat.None)
            {
                formatSuffix = GetFormatSuffix(address.DataFormat);
            }

            if (values.Length == 1)
            {
                return "WR " + address.DeviceCode + formatSuffix + " " + values[0] + Delimiter;
            }
            else
            {
                if (string.IsNullOrEmpty(formatSuffix) && !address.IsBit)
                {
                    formatSuffix = ".U";
                }

                StringBuilder sb = new StringBuilder();
                sb.Append("WRS ").Append(address.DeviceCode).Append(formatSuffix).Append(" ").Append(values.Length);
                for (int i = 0; i < values.Length; i++)
                {
                    sb.Append(" ").Append(values[i]);
                }
                sb.Append(Delimiter);
                return sb.ToString();
            }
        }

        /// <summary>
        /// Membangun perintah ASCII untuk mengubah 1 bit menjadi ON (ST).
        /// </summary>
        public static string BuildSetBitCommand(KeyenceAddress address)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }
            return "ST " + address.DeviceCode + Delimiter;
        }

        /// <summary>
        /// Membangun perintah ASCII untuk mengubah 1 bit menjadi OFF (RS).
        /// </summary>
        public static string BuildResetBitCommand(KeyenceAddress address)
        {
            if (address == null)
            {
                throw new ArgumentNullException(nameof(address));
            }
            return "RS " + address.DeviceCode + Delimiter;
        }

        /// <summary>
        /// Membangun perintah ASCII untuk mengubah mode CPU PLC (M0 = RUN, M1 = PROGRAM).
        /// </summary>
        public static string BuildModeCommand(KeyencePlcMode mode)
        {
            if (mode == KeyencePlcMode.Run)
            {
                return "M0" + Delimiter;
            }
            else
            {
                return "M1" + Delimiter;
            }
        }

        /// <summary>
        /// Membangun perintah ASCII untuk menanyakan model CPU PLC (?K).
        /// </summary>
        public static string BuildQueryModelCommand()
        {
            return "?K" + Delimiter;
        }

        /// <summary>
        /// Membangun perintah ASCII untuk menanyakan mode operasi PLC saat ini (?M).
        /// </summary>
        public static string BuildQueryModeCommand()
        {
            return "?M" + Delimiter;
        }

        /// <summary>
        /// Mengurai string respons mentah dari Keyence PLC menjadi array token atau diagnostik error.
        /// </summary>
        public static PlcResult<string[]> ParseResponse(string rawResponse)
        {
            if (string.IsNullOrEmpty(rawResponse))
            {
                return PlcResult.Fail<string[]>("Empty response received from Keyence PLC.");
            }

            string trimmed = rawResponse.Trim('\r', '\n', ' ');

            if (trimmed.StartsWith("E") && trimmed.Length >= 2 && char.IsDigit(trimmed[1]))
            {
                string errorCodeStr = trimmed.Substring(0, 2);
                int errNum = -1;
                int n;
                if (int.TryParse(trimmed.Substring(1, 1), out n))
                {
                    errNum = n;
                }
                string desc = GetErrorDescription(errorCodeStr);
                return PlcResult.Fail<string[]>("Keyence PLC returned error " + errorCodeStr + ": " + desc, errNum);
            }

            string[] tokens = trimmed.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return PlcResult.Ok(tokens);
        }

        /// <summary>
        /// Mengembalikan deskripsi penjelasan untuk kode error Keyence Host Link.
        /// </summary>
        public static string GetErrorDescription(string errorCode)
        {
            if (errorCode == "E0")
            {
                return "Device number error (Invalid device name or address out of range).";
            }
            else if (errorCode == "E1")
            {
                return "Command error (Syntax error or unsupported command).";
            }
            else if (errorCode == "E2")
            {
                return "Operating mode error (Command is prohibited in current PLC mode).";
            }
            else if (errorCode == "E4")
            {
                return "Write protect error (Target address is write-protected or read-only).";
            }
            else if (errorCode == "E5")
            {
                return "Communication unit error or internal CPU fault.";
            }
            else
            {
                return "Unknown Keyence error response: " + errorCode;
            }
        }

        /// <summary>
        /// Mengonversi enum KeyenceDataFormat ke string akhiran.
        /// </summary>
        public static string GetFormatSuffix(KeyenceDataFormat format)
        {
            if (format == KeyenceDataFormat.WordUnsigned)
            {
                return ".U";
            }
            else if (format == KeyenceDataFormat.WordSigned)
            {
                return ".S";
            }
            else if (format == KeyenceDataFormat.DWordSigned)
            {
                return ".D";
            }
            else if (format == KeyenceDataFormat.DWordUnsigned)
            {
                return ".L";
            }
            else if (format == KeyenceDataFormat.Float)
            {
                return ".F";
            }
            else if (format == KeyenceDataFormat.Double)
            {
                return ".DF";
            }
            else if (format == KeyenceDataFormat.Hex)
            {
                return ".H";
            }
            else
            {
                return string.Empty;
            }
        }
    }
}
