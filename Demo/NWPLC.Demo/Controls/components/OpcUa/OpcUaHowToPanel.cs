using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using NWPLC.DemoShared;

namespace NWPLC.Demo.Controls.Components.OpcUa
{
    internal sealed class OpcUaHowToPanel : UserControl
    {
        private readonly TextBox[] examples = new TextBox[4];

        public OpcUaHowToPanel()
        {
            Dock = DockStyle.Fill;
            Padding = new Padding(4, 2, 4, 4);
            BackColor = Color.FromArgb(245, 246, 250);
            var group = new GroupBox
            {
                Text = "How To & Protocol Reference (OPC UA Client)",
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 4, 6, 6)
            };
            var tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9F) };
            string[] titles = { "1. Connect", "2. Read", "3. Write", "4. Address List" };
            for (int i = 0; i < titles.Length; i++)
            {
                var tab = new TabPage(titles[i]);
                var code = new TextBox
                {
                    Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                    ScrollBars = ScrollBars.Both, WordWrap = false,
                    BackColor = Color.FromArgb(252, 253, 255), ForeColor = Color.FromArgb(30, 41, 59),
                    Font = new Font("Consolas", 9F)
                };
                var actions = new Panel { Dock = DockStyle.Right, Width = 100, Padding = new Padding(4) };
                var copy = new Button { Text = "Copy Code", Dock = DockStyle.Top, Height = 28 };
                copy.Click += (_, __) =>
                {
                    if (string.IsNullOrEmpty(code.Text))
                        return;
                    try { Clipboard.SetText(code.Text); }
                    catch (ExternalException ex)
                    {
                        MessageBox.Show(this, ex.Message, "Copy Code", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
                actions.Controls.Add(copy);
                tab.Controls.Add(code);
                tab.Controls.Add(actions);
                tabs.TabPages.Add(tab);
                examples[i] = code;
            }
            group.Controls.Add(tabs);
            Controls.Add(group);
        }

        private string? previousEndpoint;
        private string? previousAddress;
        private OpcUaConnection? previousConnection;

        public void UpdateExamples(string endpointUrl, string nodeId, OpcUaConnection? connection)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
                nodeId = "ns=2;s=MyVariable";
            if (endpointUrl == previousEndpoint && nodeId == previousAddress &&
                ReferenceEquals(connection, previousConnection))
                return;

            previousEndpoint = endpointUrl;
            previousAddress = nodeId;
            previousConnection = connection;
            examples[0].Text = ConnectCode(endpointUrl, connection);
            examples[1].Text = ReadCode(nodeId, connection);
            examples[2].Text = WriteCode(nodeId);
            examples[3].Text = AddressCode(nodeId);
        }

        // Escape user-entered strings before placing them in C# examples.
        private static string Literal(string value)
        {
            var text = new StringBuilder("\"");
            foreach (char character in value)
            {
                switch (character)
                {
                    case '\\': text.Append("\\\\"); break;
                    case '"': text.Append("\\\""); break;
                    case '\r': text.Append("\\r"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (char.IsControl(character) || character == '\u2028' || character == '\u2029')
                            text.Append("\\u").Append(((int)character).ToString("x4"));
                        else
                            text.Append(character);
                        break;
                }
            }
            return text.Append('"').ToString();
        }

        private static string Boolean(bool value)
        {
            if (value)
                return "true";
            return "false";
        }

        private static string ConnectCode(string endpointUrl, OpcUaConnection? connection)
        {
            var code = new StringBuilder();
            code.AppendLine("using System;");
            code.AppendLine("using NWPLC;");
            code.AppendLine();
            code.AppendLine("using var discovery = new NWOpcUaClient(" + Literal(endpointUrl.Trim()) + ");");
            code.AppendLine("var endpoints = await discovery.DiscoverAsync();");
            code.AppendLine("if (!endpoints.IsSuccess)");
            code.AppendLine("{");
            code.AppendLine("    Console.WriteLine(endpoints.ErrorMessage);");
            code.AppendLine("    return;");
            code.AppendLine("}");
            code.AppendLine();
            if (connection == null)
            {
                code.AppendLine("// Use Discover Server to select the security policy and authentication.");
                code.AppendLine("var selected = Array.Find(endpoints.Data, item => item.IsSecure && item.SupportsAnonymous);");
            }
            else
            {
                code.AppendLine("// Match the endpoint selected in Discover Server.");
                code.AppendLine("var selected = Array.Find(endpoints.Data, item =>");
                code.AppendLine("    item.Url == " + Literal(connection.Endpoint.Url) + " &&");
                code.AppendLine("    item.SecurityMode == " + Literal(connection.Endpoint.SecurityMode) + " &&");
                code.AppendLine("    item.SecurityPolicy == " + Literal(connection.Endpoint.SecurityPolicy) + ");");
            }
            code.AppendLine("if (selected == null)");
            code.AppendLine("{");
            code.AppendLine("    Console.WriteLine(\"Select an available endpoint in Discover Server.\");");
            code.AppendLine("    return;");
            code.AppendLine("}");
            code.AppendLine();
            code.AppendLine("using var plc = selected.CreateClient();");
            code.AppendLine("// Library default: false. This example enables automatic reconnect.");
            code.AppendLine("// If a request fails because the connection is lost, reconnect once and retry that request once.");
            code.AppendLine("// Applies to read, write, and browse requests. No periodic reconnect runs while the application is idle.");
            code.AppendLine("plc.AutoReconnect = true;");
            code.AppendLine();
            code.AppendLine("// Register events BEFORE ConnectAsync to receive the initial connection notification.");
            code.AppendLine("// Events run in order on a worker thread; use BeginInvoke or Dispatcher to update the UI.");
            code.AppendLine("plc.ConnectionOpened += (_, __) => Console.WriteLine(\"Connected / reconnected\");");
            code.AppendLine("plc.ConnectionClosed += (_, __) => Console.WriteLine(\"Disconnected\");");
            code.AppendLine("// ConnectionClosed reports loss detected by keep-alive or a request, or an explicit disconnect.");
            code.AppendLine("// An initial connection failure does not raise ConnectionClosed because no connection was established.");
            code.AppendLine("plc.SessionName = " + Literal(connection?.SessionName ?? "NWPLC") + ";");
            code.AppendLine("plc.UseClientCertificateUri = " + Boolean(connection?.UseCertificateUri == true) + ";");
            if (!string.IsNullOrEmpty(connection?.UserName))
            {
                code.AppendLine("plc.UserName = " + Literal(connection!.UserName!) + ";");
                code.AppendLine("plc.Password = Environment.GetEnvironmentVariable(\"OPC_UA_PASSWORD\");");
            }
            else if (!string.IsNullOrEmpty(connection?.CertificatePath))
            {
                code.AppendLine("plc.UserCertificateFile = " + Literal(connection!.CertificatePath!) + ";");
                code.AppendLine("plc.PrivateKeyFile = " + Literal(connection.KeyPath ?? "") + ";");
                code.AppendLine("plc.PrivateKeyPassword = Environment.GetEnvironmentVariable(\"OPC_UA_KEY_PASSWORD\");");
            }
            if (!string.IsNullOrEmpty(connection?.TrustedThumbprint))
            {
                code.AppendLine("// The server certificate was verified and trusted in Discover Server.");
                code.AppendLine("plc.TrustedServerThumbprint = " + Literal(connection!.TrustedThumbprint!) + ";");
            }
            else
                code.AppendLine("// Verify and trust the server certificate before connecting to a secure endpoint.");
            code.AppendLine();
            code.AppendLine("var result = await plc.ConnectAsync();");
            code.AppendLine("if (!result.IsSuccess)");
            code.AppendLine("{");
            code.AppendLine("    Console.WriteLine(result.ErrorMessage);");
            code.AppendLine("    return;");
            code.AppendLine("}");
            code.AppendLine("try");
            code.AppendLine("{");
            code.AppendLine("    // Place the Read, Write, or Browse example here while plc is connected.");
            code.AppendLine("}");
            code.AppendLine("finally");
            code.AppendLine("{");
            code.AppendLine("    // An explicit disconnect stops automatic reconnect and clears registered monitors.");
            code.AppendLine("    await plc.DisconnectAsync();");
            code.AppendLine("}");
            return code.ToString();
        }

        private static string ReadCode(string nodeId, OpcUaConnection? connection)
        {
            var code = new StringBuilder();
            code.AppendLine("// Use the connected plc from the Connect tab.");
            code.AppendLine("// NodeId identifies a server variable; use Browse to obtain its exact address.");
            code.AppendLine("var nodeId = " + Literal(nodeId) + ";");
            code.AppendLine();
            code.AppendLine("// 1. Generic read: Value contains the native node value (bool, int, float, string, etc.).");
            code.AppendLine("// var uses compiler type inference; result.Data.Value is declared as object.");
            code.AppendLine("// IsSuccess indicates a successful request; check IsGood before using the value.");
            code.AppendLine("{");
            code.AppendLine("    var result = await plc.ReadTagAsync(nodeId);");
            code.AppendLine("    if (!result.IsSuccess)");
            code.AppendLine("    {");
            code.AppendLine("        Console.WriteLine(result.ErrorMessage);");
            code.AppendLine("    }");
            code.AppendLine("    else if (!result.Data.IsGood)");
            code.AppendLine("    {");
            code.AppendLine("        Console.WriteLine(result.Data.Quality);");
            code.AppendLine("    }");
            code.AppendLine("    else");
            code.AppendLine("    {");
            code.AppendLine("        Console.WriteLine(result.Data.Value);");
            code.AppendLine("        Console.WriteLine(result.Data.SourceTimestamp);");
            code.AppendLine("        Console.WriteLine(result.Data.ServerTimestamp);");
            code.AppendLine("    }");
            code.AppendLine("}");
            code.AppendLine();
            code.AppendLine("// 2. Typed alternatives: choose ONE block that matches the node DataType.");
            code.AppendLine("// The following examples share a placeholder NodeId. Run only the block that matches your node.");
            code.AppendLine("// result.Data contains the typed value. Bad quality or a type mismatch returns IsSuccess=false.");
            code.AppendLine("// Types are not converted automatically; ReadInt32Async rejects an Int16 node.");
            AppendTypedRead(code, "ReadBoolAsync(nodeId)", "Boolean -> bool (true/false)");
            AppendTypedRead(code, "ReadInt16Async(nodeId)", "Int16 -> short");
            AppendTypedRead(code, "ReadUInt16Async(nodeId)", "UInt16 -> ushort");
            AppendTypedRead(code, "ReadInt32Async(nodeId)", "Int32 -> int");
            AppendTypedRead(code, "ReadUInt32Async(nodeId)", "UInt32 -> uint");
            AppendTypedRead(code, "ReadInt64Async(nodeId)", "Int64 -> long");
            AppendTypedRead(code, "ReadUInt64Async(nodeId)", "UInt64 -> ulong");
            AppendTypedRead(code, "ReadFloatAsync(nodeId)", "Float -> float");
            AppendTypedRead(code, "ReadDoubleAsync(nodeId)", "Double -> double");
            AppendTypedRead(code, "ReadStringAsync(nodeId, length: 100)", "String -> string; OPC uses native strings, and length is a compatibility parameter");
            code.AppendLine();
            code.AppendLine("// Synchronous methods are also available, such as plc.ReadBool(nodeId) and plc.ReadInt32(nodeId).");
            code.AppendLine("// Array: ReadInt32Async(nodeId, quantity: 4) reads 4 elements from ONE Int32 array node.");
            code.AppendLine("// quantity counts array elements; use ReadTagsAsync(id1, id2) to read different nodes.");
            if (connection?.Subscribe == true)
            {
                code.AppendLine();
                code.AppendLine("// 3. Subscription: the callback receives value changes at the interval selected in Discover Server.");
                code.AppendLine("var updates = new Progress<OpcTagValue>(tag => Console.WriteLine(tag.Value));");
                code.AppendLine("var monitor = await plc.SubscribeAsync(nodeId, interval: " + connection.Interval + ", updates: updates);");
                code.AppendLine("if (!monitor.IsSuccess)");
                code.AppendLine("{");
                code.AppendLine("    Console.WriteLine(monitor.ErrorMessage);");
                code.AppendLine("}");
                code.AppendLine("// Keep plc connected; registered monitors are restored after the session reconnects.");
                code.AppendLine("// A new request triggers reconnect; AutoReconnect does not start a background retry timer.");
                code.AppendLine("// When finished: var removed = await plc.UnsubscribeAsync(nodeId); check removed.IsSuccess.");
            }
            return code.ToString();
        }

        private static void AppendTypedRead(StringBuilder code, string call, string description)
        {
            code.AppendLine();
            code.AppendLine("// " + description);
            code.AppendLine("{");
            code.AppendLine("    var result = await plc." + call + ";");
            code.AppendLine("    if (result.IsSuccess)");
            code.AppendLine("    {");
            code.AppendLine("        var value = result.Data; // The value already has the type returned by this read method.");
            code.AppendLine("        Console.WriteLine(value);");
            code.AppendLine("    }");
            code.AppendLine("    else");
            code.AppendLine("    {");
            code.AppendLine("        Console.WriteLine(result.ErrorMessage);");
            code.AppendLine("    }");
            code.AppendLine("}");
        }

        private static string WriteCode(string nodeId)
        {
            return string.Join(Environment.NewLine, new[]
            {
                "// Use the connected plc from the Connect tab.",
                "// NodeId must identify a writable variable on the selected server.",
                "var nodeId = " + Literal(nodeId) + ";",
                "// WriteValueAsync uses the C# type of value; match it to the node DataType.",
                "// This example uses Int16 (short). Boolean: true/false; Int32: int; Float: float; Double: double.",
                "// Alternatives: WriteBoolAsync(nodeId, true), WriteInt32Async(nodeId, 123), etc.",
                "// AutoReconnect=true may retry a write once after connection loss; account for repeated write effects.",
                "var value = (short)123;",
                "var result = await plc.WriteValueAsync(nodeId, value);",
                "if (result.IsSuccess)",
                "{",
                "    Console.WriteLine(\"Write completed.\");",
                "}",
                "else",
                "{",
                "    Console.WriteLine(result.ErrorMessage);",
                "}"
            });
        }

        private static string AddressCode(string nodeId)
        {
            return string.Join(Environment.NewLine, new[]
            {
                "// OPC UA NodeId formats (namespace indexes and identifiers belong to the server):",
                "// ns=0;i=85                 Objects folder (browse root).",
                "// ns=0;i=2258               Server CurrentTime (read only).",
                "// ns=2;s=MyVariable         String identifier; replace with a browsed variable.",
                "// ns=2;g=<guid>             GUID identifier supplied by the server.",
                "// ns=2;b=<base64>           Byte-string identifier supplied by the server.",
                "// Current NodeId: " + Literal(nodeId),
                "",
                "// Use the connected plc from the Connect tab to list the Objects folder.",
                "var result = await plc.BrowseAsync(\"ns=0;i=85\");",
                "if (result.IsSuccess)",
                "{",
                "    foreach (var item in result.Data)",
                "    {",
                "        Console.WriteLine(item.Name + \" : \" + item.Address);",
                "        // Browse item.Address to expand children; read variables where item.IsVariable is true.",
                "    }",
                "}",
                "else",
                "{",
                "    Console.WriteLine(result.ErrorMessage);",
                "}"
            });
        }

    }
}
