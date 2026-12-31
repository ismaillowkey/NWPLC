using System;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace NWPLC.DemoAvalonia.Controls.Components.OpcDa
{
    internal sealed class OpcDaHowToPanel : UserControl
    {
        private readonly TextBox[] examples = new TextBox[4];

        public OpcDaHowToPanel()
        {
            var outer = new Border
            {
                Margin = new Thickness(4, 2, 4, 4), Padding = new Thickness(6, 4, 6, 6),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromRgb(248, 249, 252))
            };
            var layout = new DockPanel();
            var title = new TextBlock
            {
                Text = "How To & Protocol Reference (OPC DA Client)",
                FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(2, 0, 0, 4),
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123))
            };
            DockPanel.SetDock(title, Dock.Top);
            layout.Children.Add(title);
            var tabs = new TabControl { FontSize = 12 };
            string[] titles = { "1. Connect", "2. Read", "3. Write", "4. Address List" };
            for (int i = 0; i < titles.Length; i++)
            {
                var code = new TextBox
                {
                    AcceptsReturn = true, IsReadOnly = true, TextWrapping = TextWrapping.NoWrap,
                    Background = new SolidColorBrush(Color.FromRgb(252, 253, 255)),
                    Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    FontFamily = new FontFamily("Consolas, Courier New, monospace"), FontSize = 12,
                    VerticalContentAlignment = VerticalAlignment.Top
                };
                ScrollViewer.SetHorizontalScrollBarVisibility(code, ScrollBarVisibility.Auto);
                ScrollViewer.SetVerticalScrollBarVisibility(code, ScrollBarVisibility.Auto);
                var content = new DockPanel();
                var copy = new Button
                {
                    Content = "Copy Code", Width = 90, Height = 28,
                    Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top,
                    HorizontalContentAlignment = HorizontalAlignment.Center
                };
                copy.Click += async (_, _) =>
                {
                    var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                    if (clipboard == null || string.IsNullOrEmpty(code.Text))
                        return;
                    try { await clipboard.SetTextAsync(code.Text); }
                    catch (Exception ex)
                    {
                        await DialogHelper.ShowMessageAsync(this, "Copy Code", ex.Message);
                    }
                };
                DockPanel.SetDock(copy, Dock.Right);
                content.Children.Add(copy);
                content.Children.Add(code);
                tabs.Items.Add(new TabItem { Header = titles[i], FontSize = 12, Content = content });
                examples[i] = code;
            }
            layout.Children.Add(tabs);
            outer.Child = layout;
            Content = outer;
        }


        private string? previousProgId;
        private string? previousItemId;

        public void UpdateExamples(string progId, string itemId)
        {
            if (string.IsNullOrWhiteSpace(progId))
                progId = "Your.Server.ProgID";
            if (string.IsNullOrWhiteSpace(itemId))
                itemId = "Your.Item.ID";
            if (progId == previousProgId && itemId == previousItemId)
                return;
            previousProgId = progId;
            previousItemId = itemId;
            examples[0].Text = ConnectCode(progId);
            examples[1].Text = ReadCode(itemId);
            examples[2].Text = WriteCode(itemId);
            examples[3].Text = AddressCode(itemId);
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


        private static string ConnectCode(string progId)
        {
            return string.Join(Environment.NewLine, new[]
            {
                "using System;",
                "using NWPLC;",
                "",
                "// OPC DA uses COM on Windows. The server must be installed and registered on this computer.",
                "// Use a ProgID returned by Scan; the client and server architectures must be compatible.",
                "// To list local servers: var servers = NWOpcDaClient.DiscoverLocalServers();",
                "using var plc = new NWOpcDaClient(" + Literal(progId.Trim()) + ");",
                "",
                "// Library default: false. This example enables automatic reconnect.",
                "// If a request fails because the connection is lost, reconnect once and retry that request once.",
                "// Applies to read, write, and browse requests. No periodic reconnect runs while the application is idle.",
                "plc.AutoReconnect = true;",
                "",
                "var result = await plc.ConnectAsync(); // Synchronous version: plc.Connect().",
                "if (!result.IsSuccess)",
                "{",
                "    Console.WriteLine(result.ErrorMessage);",
                "    return;",
                "}",
                "try",
                "{",
                "    // Place the Read, Write, or Browse example here while plc is connected.",
                "}",
                "finally",
                "{",
                "    // An explicit disconnect stops automatic reconnect.",
                "    await plc.DisconnectAsync();",
                "}"
            });
        }

        private static string ReadCode(string itemId)
        {
            var code = new StringBuilder();
            code.AppendLine("// Use the connected plc from the Connect tab.");
            code.AppendLine("// Item ID identifies a server variable; use Browse to obtain its exact address.");
            code.AppendLine("var itemId = " + Literal(itemId) + ";");
            code.AppendLine();
            code.AppendLine("// 1. Generic read: Value contains the native item value (bool, int, float, string, etc.).");
            code.AppendLine("// var uses compiler type inference; result.Data.Value is declared as object.");
            code.AppendLine("// IsSuccess indicates a successful request; check IsGood before using the value.");
            code.AppendLine("{");
            code.AppendLine("    var result = await plc.ReadTagAsync(itemId);");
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
            code.AppendLine("        Console.WriteLine(result.Data.Timestamp);");
            code.AppendLine("    }");
            code.AppendLine("}");
            code.AppendLine();
            code.AppendLine("// 2. Typed alternatives: choose ONE block that matches the item type.");
            code.AppendLine("// The following examples share a placeholder Item ID. Run only the block that matches your item.");
            code.AppendLine("// result.Data contains the typed value. Bad quality or a type mismatch returns IsSuccess=false.");
            code.AppendLine("// Types are not converted automatically; ReadInt32Async rejects an Int16 item.");
            AppendTypedRead(code, "ReadBoolAsync(itemId)", "Boolean -> bool (true/false)");
            AppendTypedRead(code, "ReadInt16Async(itemId)", "Int16 -> short");
            AppendTypedRead(code, "ReadUInt16Async(itemId)", "UInt16 -> ushort");
            AppendTypedRead(code, "ReadInt32Async(itemId)", "Int32 -> int");
            AppendTypedRead(code, "ReadUInt32Async(itemId)", "UInt32 -> uint");
            AppendTypedRead(code, "ReadInt64Async(itemId)", "Int64 -> long");
            AppendTypedRead(code, "ReadUInt64Async(itemId)", "UInt64 -> ulong");
            AppendTypedRead(code, "ReadFloatAsync(itemId)", "Float -> float");
            AppendTypedRead(code, "ReadDoubleAsync(itemId)", "Double -> double");
            AppendTypedRead(code, "ReadStringAsync(itemId, length: 100)", "String -> string; OPC uses native strings, and length is a compatibility parameter");
            code.AppendLine();
            code.AppendLine("// Synchronous methods are also available, such as plc.ReadBool(itemId) and plc.ReadInt32(itemId).");
            code.AppendLine("// Array: ReadInt32Async(itemId, quantity: 4) reads 4 elements from ONE Int32 array item.");
            code.AppendLine("// quantity counts array elements; use ReadTagsAsync(id1, id2) to read different items.");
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


        private static string WriteCode(string itemId)
        {
            return string.Join(Environment.NewLine, new[]
            {
                "// Use the connected plc from the Connect tab.",
                "// Item ID must identify a writable variable on the selected server.",
                "var itemId = " + Literal(itemId) + ";",
                "// WriteValueAsync uses the C# type of value; match it to the item type.",
                "// This example uses Int16 (short). Boolean: true/false; Int32: int; Float: float; Double: double.",
                "// Alternatives: WriteBoolAsync(itemId, true), WriteInt32Async(itemId, 123), etc.",
                "// AutoReconnect=true may retry a write once after connection loss; account for repeated write effects.",
                "var value = (short)123;",
                "var result = await plc.WriteValueAsync(itemId, value);",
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


        private static string AddressCode(string itemId)
        {
            return string.Join(Environment.NewLine, new[]
            {
                "// OPC DA uses server-defined Item IDs.",
                "// Obtain the exact Item ID from Browse or the copy button on a monitor row.",
                "// Selected Item ID: " + Literal(itemId),
                "// Item IDs have no universal prefix format; obtain the address from the server.",
                "",
                "// Use the connected plc from the Connect tab.",
                "var result = await plc.BrowseAsync(); // Start at the server root.",
                "if (result.IsSuccess)",
                "{",
                "    foreach (var item in result.Data)",
                "    {",
                "        if (item.IsVariable)",
                "            Console.WriteLine(item.Name + \" : \" + item.Address);",
                "        // To expand a branch: await plc.BrowseAsync(item.Address).",
                "        // Pass item.Address unchanged; branch addresses may contain internal separators.",
                "    }",
                "}",
                "else",
                "{",
                "    Console.WriteLine(result.ErrorMessage);",
                "    // If the server does not support Browse, enter an Item ID supplied by the server.",
                "}"
            });
        }
    }
}
