using System;

namespace NWPLC.DemoShared
{
    internal sealed class ServerReferenceContent
    {
        public string Connect { get; }
        public string Read { get; }
        public string Write { get; }
        public string[] Addresses { get; }

        private ServerReferenceContent(string connect, string read, string write, string[] addresses)
        {
            Connect = connect;
            Read = read;
            Write = write;
            Addresses = addresses;
        }

        public static ServerReferenceContent For(string protocolKey)
        {
            string className;
            string namespaceLine = "using NWPLC;";
            string constructor;
            string read;
            string write;
            string[] addresses;
            string transportNote = string.Empty;

            if (protocolKey == "Modbus TCP Server")
            {
                className = "NWModbusTCPServer";
                constructor = "new NWModbusTCPServer(\"0.0.0.0\", port: 502, slaveCount: 5)";
                read = "var value = server.ReadHoldingRegister(slaveId: 1, address: 0);\nConsole.WriteLine(value);";
                write = "bool saved = server.WriteHoldingRegister(slaveId: 1, address: 0, value: 1234);\nConsole.WriteLine(saved);";
                addresses = ModbusAddresses();
            }
            else if (protocolKey == "Modbus RTU over TCP Server")
            {
                className = "NWModbusRTUOverTCPServer";
                namespaceLine = "using NWPLC.PlcLibServer.Modbus;";
                transportNote = "// RTU frame over TCP: slave ID + function + data + CRC16; no MBAP header.\n";
                constructor = "new NWModbusRTUOverTCPServer(\"0.0.0.0\", port: 502, slaveCount: 5)";
                read = "var value = server.ReadHoldingRegister(slaveId: 1, address: 0);\nConsole.WriteLine(value);";
                write = "bool saved = server.WriteHoldingRegister(slaveId: 1, address: 0, value: 1234);\nConsole.WriteLine(saved);";
                addresses = ModbusAddresses();
            }
            else if (protocolKey == "Haiwell TCP Server")
            {
                className = "NWHaiwellTCPServer";
                constructor = "new NWHaiwellTCPServer(\"0.0.0.0\", port: 502, slaveCount: 5)";
                read = "var result = server.InnerServer.ReadWords(\"V0\", quantity: 1, slaveId: 1);\nif (result.IsSuccess)\n{\n    Console.WriteLine(result.Data[0]);\n}\nelse\n{\n    Console.WriteLine(result.ErrorMessage);\n}";
                write = "var result = server.InnerServer.WriteWords(\"V0\", new ushort[] { 1234 }, slaveId: 1);\nif (!result.IsSuccess)\n{\n    Console.WriteLine(result.ErrorMessage);\n}";
                addresses = new[]
                {
                    "X|X0|Bit|Read", "Y|Y0|Bit|Read / Write", "M|M0|Bit|Read / Write",
                    "AI|AI0|Word|Read", "AQ|AQ0|Word|Read / Write", "V|V0|Word|Read / Write"
                };
            }
            else if (protocolKey == "Omron FINS Tcp Server")
            {
                className = "NWOmronFinsTcpServer";
                namespaceLine += "\nusing NWPLC.PlcLibServer.Omron;";
                constructor = "new NWOmronFinsTcpServer(\"0.0.0.0\", port: 9600)";
                read = "if (server.Devices.TryReadWords(OmronFinsServerArea.DM, startIndex: 0, count: 1, out ushort[] values))\n{\n    Console.WriteLine(values[0]);\n}";
                write = "bool saved = server.Devices.TryWriteWords(OmronFinsServerArea.DM, startIndex: 0, values: new ushort[] { 1234 });\nConsole.WriteLine(saved);";
                addresses = new[]
                {
                    "DM|D0|Word / Bit|Read / Write", "CIO|CIO0|Word / Bit|Read / Write",
                    "WR|W0|Word / Bit|Read / Write", "HR|H0|Word / Bit|Read / Write",
                    "AR|A0|Word / Bit|Read / Write", "TIM|T0|Word / Flag|Read / Write", "CNT|C0|Word / Flag|Read / Write"
                };
            }
            else if (protocolKey == "Mitsubishi FX5U Ethernet Server")
            {
                className = "NWMitsubishiFX5UEthernetServer";
                namespaceLine += "\nusing NWPLC.PlcLibServer.Mitsubishi;";
                constructor = "new NWMitsubishiFX5UEthernetServer(\"0.0.0.0\", port: 5007)";
                read = "if (MitsubishiMcDeviceCatalog.TryGetByName(\"D\", out var device) && device != null &&\n    server.Devices.TryReadWords(device.Code, startIndex: 0, count: 1, out ushort[] values))\n{\n    Console.WriteLine(values[0]);\n}";
                write = "if (MitsubishiMcDeviceCatalog.TryGetByName(\"D\", out var device) && device != null)\n{\n    bool saved = server.Devices.TryWriteWords(device.Code, startIndex: 0, values: new ushort[] { 1234 });\n    Console.WriteLine(saved);\n}";
                addresses = new[]
                {
                    "D|D0|Word|Read / Write", "W|W0|Word|Read / Write", "R|R0|Word|Read / Write",
                    "M|M0|Bit|Read / Write", "X|X0|Bit|Read", "Y|Y0|Bit|Read / Write"
                };
            }
            else if (protocolKey == "IDEC Tcp Server")
            {
                className = "NWIdecTcpServer";
                namespaceLine += "\nusing NWPLC.PlcLibServer.Idec;";
                constructor = "new NWIdecTcpServer(\"0.0.0.0\", port: 2101)";
                read = "if (server.Devices.TryReadWords(IdecServerArea.DataRegisterD, startIndex: 0, count: 1, out ushort[] values))\n{\n    Console.WriteLine(values[0]);\n}";
                write = "bool saved = server.Devices.TryWriteWords(IdecServerArea.DataRegisterD, startIndex: 0, values: new ushort[] { 1234 });\nConsole.WriteLine(saved);";
                addresses = new[]
                {
                    "D|D0|Word|Read / Write", "M|M0|Bit|Read / Write", "X|X0|Bit|Read",
                    "Y|Y0|Bit|Read / Write", "R|R0|Bit|Read / Write", "T|T0|Contact / Value|Read / Write", "C|C0|Contact / Value|Read / Write"
                };
            }
            else if (protocolKey == M221DeviceImage.ProtocolKey)
            {
                className = "NWSchneiderM221ServerTcp";
                constructor = "new NWSchneiderM221ServerTcp(\"0.0.0.0\", port: 502)";
                read = "// Read the first virtual input. The % prefix is optional.\nvar result = server.ReadBool(\"%I0.0\");\nif (result.IsSuccess)\n{\n    Console.WriteLine(result.Data);\n}\nelse\n{\n    Console.WriteLine(result.ErrorMessage);\n}";
                write = "// Set the first virtual output locally.\nvar result = server.WriteBool(\"Q0.0\", true);\nif (!result.IsSuccess)\n{\n    Console.WriteLine(result.ErrorMessage);\n}";
                addresses = new[]
                {
                    "I|%I0.0|Bit|Read / Write", "Q|Q0.0|Bit|Read / Write",
                    "M|M0|Bit|Read / Write", "MW|%MW0|Word|Read / Write"
                };
            }
            else if (protocolKey == "Keyence KV TCP Server")
            {
                className = "NWKeyenceKVTCPServer";
                namespaceLine += "\nusing NWPLC.PlcLib.Keyence;";
                constructor = "new NWKeyenceKVTCPServer(\"0.0.0.0\", port: 8501)";
                read = "if (server.Devices.TryReadWords(KeyenceDeviceType.DM, startIndex: 0, count: 1, out ushort[] values))\n{\n    Console.WriteLine(values[0]);\n}";
                write = "bool saved = server.Devices.TryWriteWords(KeyenceDeviceType.DM, startIndex: 0, values: new ushort[] { 1234 });\nConsole.WriteLine(saved);";
                addresses = new[]
                {
                    "DM|DM0|Word|Read / Write", "EM|EM0|Word|Read / Write", "W|W0|Word|Read / Write",
                    "R|R0|Bit|Read / Write", "MR|MR0|Bit|Read / Write", "LR|LR0|Bit|Read / Write"
                };
            }
            else
            {
                throw new ArgumentException("Unknown server protocol", nameof(protocolKey));
            }

            string declaration = namespaceLine + "\n\nusing var server = " + constructor + ";";
            string connect = transportNote + "// Start the " + className + " listener.\n" + declaration +
                "\nvar result = server.Start();\nif (!result.IsSuccess)\n{\n    Console.WriteLine(result.ErrorMessage);\n    return;\n}\n\nConsole.WriteLine(\"Press Enter to stop.\");\nConsole.ReadLine();\nserver.Stop();";
            return new ServerReferenceContent(connect, declaration + "\n\n" + read,
                declaration + "\n\n" + write, addresses);
        }

        private static string[] ModbusAddresses()
        {
            return new[]
            {
                "0x Coil|0x1|Bit|Read / Write", "1x Discrete Input|1x1|Bit|Read",
                "3x Input Register|3x1|Word|Read", "4x Holding Register|4x1|Word|Read / Write"
            };
        }
    }
}
