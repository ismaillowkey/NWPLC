using System;
using NWPLC.DemoShared;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NWPLC.DemoAvalonia.Controls;

namespace NWPLC.DemoAvalonia
{
    /// <summary>
    /// Cross-platform Avalonia main window mirroring NWPLC.Demo's FormMain 1:1.
    /// </summary>
    public class MainWindow : Window
    {
        private TreeView _treeDevices = null!;
        private TabControl _tabWorkspace = null!;
        private TextBlock _lblRamStatus = null!;
        private TextBlock _lblTabStatus = null!;
        private DispatcherTimer _statusTimer = null!;

        public MainWindow()
        {
            InitializeWindowLayout();
            PopulateDeviceTree();
            BuildStartPageTab();

            _statusTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1500)
            };
            _statusTimer.Tick += StatusTimer_Tick;
            _statusTimer.Start();

            Closing += MainWindow_Closing;
        }

        private void InitializeWindowLayout()
        {
            Title = "NWPLC Test Tool - Unified Industrial PLC & Modbus Tester by Ismail Lowkey";
            Width = 1280;
            Height = 880;
            MinWidth = 1060;
            MinHeight = 740;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowState = WindowState.Maximized;
            Background = new SolidColorBrush(Color.FromRgb(245, 246, 250));
            LoadWindowIcon();

            DockPanel root = new DockPanel();

            // 1. Top Header Bar (Dark Slate Blue #3E495E)
            Border topBar = new Border
            {
                Height = 32,
                Background = new SolidColorBrush(Color.FromRgb(62, 73, 94)),
                Padding = new Thickness(10, 0, 10, 0)
            };
            StackPanel topRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 16,
                VerticalAlignment = VerticalAlignment.Center
            };

            // Menu: File, Help, About
            Button btnFile = CreateTopBarMenuButton("File");
            MenuFlyout fileFlyout = new MenuFlyout();

            MenuItem miStartPage = new MenuItem { Header = "Start Page" };
            miStartPage.Click += (s, e) => SelectStartPage();

            MenuItem miDisconnectAll = new MenuItem { Header = "Disconnect All Sessions" };
            miDisconnectAll.Click += (s, e) => DisconnectAllSessions();

            MenuItem miCloseAll = new MenuItem { Header = "Close All Tabs" };
            miCloseAll.Click += (s, e) => CloseAllTabs();

            MenuItem miExit = new MenuItem { Header = "Exit" };
            miExit.Click += (s, e) => Close();

            fileFlyout.Items.Add(miStartPage);
            fileFlyout.Items.Add(miDisconnectAll);
            fileFlyout.Items.Add(miCloseAll);
            fileFlyout.Items.Add(new Separator());
            fileFlyout.Items.Add(miExit);
            btnFile.Flyout = fileFlyout;

            Button btnHelp = CreateTopBarMenuButton("Help");
            btnHelp.Click += async (s, e) => await ShowHelpDialogAsync();

            Button btnAbout = CreateTopBarMenuButton("About");
            btnAbout.Click += async (s, e) => await ShowAboutDialogAsync();

            TextBlock lblVersion = new TextBlock
            {
                Text = "Version: 0.8.1",
                Foreground = Brushes.White,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };

            _lblRamStatus = new TextBlock
            {
                Text = "Ram: 25.0MB",
                Foreground = Brushes.Yellow,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            _lblTabStatus = new TextBlock
            {
                Text = "AutoReconnect Default: False  |  Tabs: 0  |  Connected: 0  |  Servers Running: 0",
                Foreground = Brushes.White,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };

            topRow.Children.Add(btnFile);
            topRow.Children.Add(btnHelp);
            topRow.Children.Add(btnAbout);
            topRow.Children.Add(lblVersion);
            topRow.Children.Add(_lblRamStatus);
            topRow.Children.Add(_lblTabStatus);
            topBar.Child = topRow;
            DockPanel.SetDock(topBar, Dock.Top);
            root.Children.Add(topBar);

            // 2. Left Device List Panel
            Border leftPanel = new Border
            {
                Width = 232,
                Margin = new Thickness(2),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Background = Brushes.White
            };
            DockPanel leftDock = new DockPanel();
            Border devHeader = new Border
            {
                Height = 26,
                Background = new SolidColorBrush(Color.FromRgb(62, 73, 94)),
                Padding = new Thickness(8, 0, 8, 0),
                Child = new TextBlock
                {
                    Text = "Device List",
                    Foreground = Brushes.White,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            DockPanel.SetDock(devHeader, Dock.Top);
            leftDock.Children.Add(devHeader);

            _treeDevices = new TreeView
            {
                Background = Brushes.White,
                FontSize = 12
            };
            leftDock.Children.Add(_treeDevices);
            leftPanel.Child = leftDock;
            DockPanel.SetDock(leftPanel, Dock.Left);
            root.Children.Add(leftPanel);

            // 3. Right Tabbed Workspace
            _tabWorkspace = new TabControl
            {
                Margin = new Thickness(2),
                Padding = new Thickness(0)
            };
            _tabWorkspace.SelectionChanged += (s, e) => UpdateTabHeaderColors();
            root.Children.Add(_tabWorkspace);

            Content = root;
        }

        private void PopulateDeviceTree()
        {
            _treeDevices.Items.Clear();

            // 1. Modbus
            TreeViewItem nodeModbus = CreateCategoryNode("Modbus", expanded: true);
            nodeModbus.Items.Add(CreateProtocolNode("Modbus Tcp"));
            nodeModbus.Items.Add(CreateProtocolNode("Modbus RTU over TCP"));
            nodeModbus.Items.Add(CreateProtocolNode("Modbus Serial Rtu"));
            _treeDevices.Items.Add(nodeModbus);

            // 2. Haiwell
            TreeViewItem nodeHaiwell = CreateCategoryNode("Haiwell", expanded: true);
            nodeHaiwell.Items.Add(CreateProtocolNode("Haiwell Tcp"));
            nodeHaiwell.Items.Add(CreateProtocolNode("Haiwell Serial Rtu"));
            nodeHaiwell.Items.Add(CreateProtocolNode("NetToHaiwellHappy.Core"));
            _treeDevices.Items.Add(nodeHaiwell);

            // 3. Omron
            TreeViewItem nodeOmron = CreateCategoryNode("Omron", expanded: true);
            nodeOmron.Items.Add(CreateProtocolNode("Omron Fins Tcp"));
            nodeOmron.Items.Add(CreateProtocolNode("Omron Fins Udp"));
            nodeOmron.Items.Add(CreateProtocolNode("Omron HostLink Serial"));
            nodeOmron.Items.Add(CreateProtocolNode("Omron CP Usb Direct"));
            nodeOmron.Items.Add(CreateProtocolNode("NetToCXSim.Core"));
            _treeDevices.Items.Add(nodeOmron);

            // 4. Keyence
            TreeViewItem nodeKeyence = CreateCategoryNode("Keyence", expanded: false);
            nodeKeyence.Items.Add(CreateProtocolNode("Keyence Kv Tcp"));
            nodeKeyence.Items.Add(CreateProtocolNode("Keyence Kv Udp"));
            _treeDevices.Items.Add(nodeKeyence);

            // 5. IDEC
            TreeViewItem nodeIdec = CreateCategoryNode("IDEC", expanded: false);
            nodeIdec.Items.Add(CreateProtocolNode("IDEC FC6A Tcp"));
            nodeIdec.Items.Add(CreateProtocolNode("IDEC MicroSmart Tcp"));
            nodeIdec.Items.Add(CreateProtocolNode("IDEC Micro Tcp"));
            nodeIdec.Items.Add(CreateProtocolNode("NetToIDECWindldr.Core"));
            _treeDevices.Items.Add(nodeIdec);

            // 6. Schneider
            TreeViewItem nodeSchneider = CreateCategoryNode("Schneider", expanded: false);
            nodeSchneider.Items.Add(CreateProtocolNode("Schneider M221 Tcp"));
            nodeSchneider.Items.Add(CreateProtocolNode("NetToMachineExpertBasic.Core"));
            nodeSchneider.Items.Add(CreateProtocolNode("Schneider M241 Tcp"));
            nodeSchneider.Items.Add(CreateProtocolNode("Schneider M251 Tcp"));
            _treeDevices.Items.Add(nodeSchneider);

            // 7. Mitsubishi
            TreeViewItem nodeMitsubishi = CreateCategoryNode("Mitsubishi", expanded: true);
            nodeMitsubishi.Items.Add(CreateProtocolNode("FX5U Ethernet"));
            nodeMitsubishi.Items.Add(CreateProtocolNode("FX3U Ethernet"));
            nodeMitsubishi.Items.Add(CreateProtocolNode("QJ71E71 Ethernet"));
            nodeMitsubishi.Items.Add(CreateProtocolNode("MELSEC-Q Ethernet"));
            nodeMitsubishi.Items.Add(CreateProtocolNode("NetToGXSim2.Core"));
            nodeMitsubishi.Items.Add(CreateProtocolNode("NetToGXSim3.Core"));
            _treeDevices.Items.Add(nodeMitsubishi);

            // 7B. Siemens
            TreeViewItem nodeSiemens = CreateCategoryNode("Siemens", expanded: false);
            nodeSiemens.Items.Add(CreateProtocolNode("Siemens S7 Tcp"));
            _treeDevices.Items.Add(nodeSiemens);

            TreeViewItem nodeDelta = CreateCategoryNode("Delta", expanded: false);
            nodeDelta.Items.Add(CreateProtocolNode("NWDeltaDVPEthernet"));
            _treeDevices.Items.Add(nodeDelta);

            TreeViewItem nodeOpc = CreateCategoryNode("OPC", expanded: true);
            nodeOpc.Items.Add(CreateProtocolNode(OpcClientSession.UaKey));
            nodeOpc.Items.Add(CreateProtocolNode(OpcClientSession.DaKey));
            _treeDevices.Items.Add(nodeOpc);

            // 8. Server
            TreeViewItem nodeServer = CreateCategoryNode("Server", expanded: true);
            nodeServer.Items.Add(CreateProtocolNode(PlcServerSessionView.ModbusServerKey));
            nodeServer.Items.Add(CreateProtocolNode(ModbusRtuTcpServerView.ProtocolKey));
            nodeServer.Items.Add(CreateProtocolNode(PlcServerSessionView.HaiwellServerKey));
            nodeServer.Items.Add(CreateProtocolNode(PlcServerSessionView.OmronServerKey));
            nodeServer.Items.Add(CreateProtocolNode(PlcServerSessionView.MitsubishiServerKey));
            nodeServer.Items.Add(CreateProtocolNode(PlcServerSessionView.IdecServerKey));
            nodeServer.Items.Add(CreateProtocolNode(PlcServerSessionView.KeyenceServerKey));
            nodeServer.Items.Add(CreateProtocolNode(PlcServerSessionView.M221ServerKey));
            _treeDevices.Items.Add(nodeServer);
        }

        private static TreeViewItem CreateCategoryNode(string title, bool expanded)
        {
            return new TreeViewItem
            {
                Header = new TextBlock
                {
                    Text = title,
                    FontWeight = FontWeight.Bold,
                    FontSize = 12
                },
                IsExpanded = expanded
            };
        }

        private TreeViewItem CreateProtocolNode(string protocolName)
        {
            TextBlock label = new TextBlock
            {
                Text = protocolName,
                FontSize = 12,
                Cursor = new Cursor(StandardCursorType.Hand)
            };

            TreeViewItem item = new TreeViewItem
            {
                Header = label,
                Tag = protocolName
            };
            item.PointerPressed += (s, e) =>
            {
                if (e.GetCurrentPoint(item).Properties.IsLeftButtonPressed)
                {
                    OpenProtocolTab(protocolName);
                    e.Handled = true;
                }
            };
            return item;
        }

        private void BuildStartPageTab()
        {
            ScrollViewer scroll = new ScrollViewer { Background = Brushes.White };
            StackPanel welcome = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 12
            };

            welcome.Children.Add(new TextBlock
            {
                Text = "NWPLC Unified Industrial Communication Test Tool",
                FontSize = 20,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123))
            });

            welcome.Children.Add(new TextBlock
            {
                Text = "Select any PLC protocol on the left Device List to open a new test tab.\n" +
                       "You can open multiple tabs simultaneously (Modbus TCP, Haiwell, Omron, Keyence, IDEC, Schneider, Mitsubishi, Siemens S7comm).\n" +
                       "The Server group opens slave/server tabs (Mitsubishi MC 3E TCP/UDP, IDEC Modbus/Maintenance) which run outside IPlcClient.",
                FontSize = 13,
                Foreground = Brushes.DimGray,
                TextWrapping = TextWrapping.Wrap
            });

            Border quickBox = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 8, 0, 0),
                MaxWidth = 900,
                HorizontalAlignment = HorizontalAlignment.Left
            };

            StackPanel quickStack = new StackPanel { Spacing = 10 };
            quickStack.Children.Add(new TextBlock
            {
                Text = "Quick Launch Protocol Tab",
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(46, 77, 123))
            });

            WrapPanel wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            string[] quickProtocols = new[]
            {
                "Modbus Tcp", "Modbus RTU over TCP", "Modbus Serial Rtu", "Haiwell Tcp", "Haiwell Serial Rtu", "NetToHaiwellHappy.Core",
                "Omron Fins Tcp", "Omron Fins Udp", "Omron HostLink Serial", "Omron CP Usb Direct",
                "Keyence Kv Tcp", "Keyence Kv Udp", "IDEC FC6A Tcp", "NetToIDECWindldr.Core", "Schneider M221 Tcp",
                "NetToMachineExpertBasic.Core",
                OpcClientSession.UaKey, OpcClientSession.DaKey,
                PlcServerSessionView.ModbusServerKey, ModbusRtuTcpServerView.ProtocolKey, PlcServerSessionView.HaiwellServerKey, PlcServerSessionView.OmronServerKey, PlcServerSessionView.MitsubishiServerKey, PlcServerSessionView.IdecServerKey, PlcServerSessionView.KeyenceServerKey,
                PlcServerSessionView.M221ServerKey,
                "FX5U Ethernet", "FX3U Ethernet", "QJ71E71 Ethernet", "MELSEC-Q Ethernet", "NetToCXSim.Core", "NetToGXSim2.Core", "NetToGXSim3.Core",
                "Siemens S7 Tcp", "NWDeltaDVPEthernet"
            };

            for (int i = 0; i < quickProtocols.Length; i++)
            {
                string proto = quickProtocols[i];
                Button btn = new Button
                {
                    Content = proto,
                    Width = 204,
                    Height = 36,
                    Margin = new Thickness(0, 0, 10, 10),
                    FontSize = 12,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                btn.Click += (s, e) => OpenProtocolTab(proto);
                wrap.Children.Add(btn);
            }

            quickStack.Children.Add(wrap);
            quickBox.Child = quickStack;
            welcome.Children.Add(quickBox);
            scroll.Content = welcome;

            TabItem startTab = new TabItem
            {
                Header = BuildTabHeader("Start Page", closable: false, tabRef: null),
                Content = scroll,
                Padding = new Thickness(0)
            };

            _tabWorkspace.Items.Add(startTab);
            _tabWorkspace.SelectedItem = startTab;
            UpdateTabHeaderColors();
        }

        private void OpenProtocolTab(string protocolKey)
        {
            Control contentControl;
            if (protocolKey == OpcClientSession.UaKey || protocolKey == OpcClientSession.DaKey)
            {
                contentControl = new OpcClientView(protocolKey);
            }
            else if (protocolKey == ModbusRtuTcpServerView.ProtocolKey)
            {
                contentControl = new ModbusRtuTcpServerView();
            }
            else if (PlcServerSessionView.IsServerKey(protocolKey))
            {
                contentControl = new PlcServerSessionView(protocolKey);
            }
            else
            {
                contentControl = new PlcSessionView(protocolKey);
            }

            TabItem tab = new TabItem
            {
                Content = contentControl,
                Tag = protocolKey,
                Padding = new Thickness(0)
            };
            tab.Header = BuildTabHeader(protocolKey + " Demo", closable: true, tabRef: tab);

            _tabWorkspace.Items.Add(tab);
            _tabWorkspace.SelectedItem = tab;
            UpdateTabHeaderColors();
            UpdateStatusCounters();
        }

        private Border BuildTabHeader(string title, bool closable, TabItem? tabRef)
        {
            Border pill = new Border
            {
                Padding = new Thickness(10, 4, 8, 4),
                CornerRadius = new CornerRadius(3, 3, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(62, 73, 94))
            };

            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };

            TextBlock lbl = new TextBlock
            {
                Text = title,
                FontSize = 12,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(lbl);

            if (closable && tabRef != null)
            {
                Button btnClose = new Button
                {
                    Content = "脳",
                    Width = 18,
                    Height = 18,
                    Padding = new Thickness(0),
                    FontSize = 12,
                    FontWeight = FontWeight.Bold,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = Brushes.White,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                btnClose.Click += (s, e) => CloseTab(tabRef);
                row.Children.Add(btnClose);
            }

            pill.Child = row;
            return pill;
        }

        private void UpdateTabHeaderColors()
        {
            foreach (object? obj in _tabWorkspace.Items)
            {
                if (obj is TabItem tab && tab.Header is Border pill && pill.Child is StackPanel row)
                {
                    bool isSelected = ReferenceEquals(_tabWorkspace.SelectedItem, tab);
                    IBrush bg;
                    IBrush fg;
                    if (isSelected)
                    {
                        bg = new SolidColorBrush(Color.FromRgb(255, 212, 96));
                        fg = Brushes.Black;
                    }
                    else
                    {
                        bg = new SolidColorBrush(Color.FromRgb(62, 73, 94));
                        fg = Brushes.White;
                    }

                    pill.Background = bg;
                    foreach (Control child in row.Children)
                    {
                        if (child is TextBlock tb)
                        {
                            tb.Foreground = fg;
                        }
                        else if (child is Button btn)
                        {
                            btn.Foreground = fg;
                        }
                    }
                }
            }
        }

        private void LoadWindowIcon()
        {
            try
            {
                System.Reflection.Assembly asm = typeof(MainWindow).Assembly;
                using (System.IO.Stream? stream = asm.GetManifestResourceStream("NWPLC.DemoAvalonia.Assets.nwplc.png"))
                {
                    if (stream != null)
                    {
                        Icon = new WindowIcon(stream);
                    }
                }
            }
            catch
            {
            }
        }

        private static Button CreateTopBarMenuButton(string text)
        {
            return new Button
            {
                Content = text,
                Foreground = Brushes.White,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 2, 6, 2),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
        }

        private void SelectStartPage()
        {
            if (_tabWorkspace.Items.Count > 0)
            {
                _tabWorkspace.SelectedIndex = 0;
                UpdateTabHeaderColors();
            }
        }

        private void DisconnectAllSessions()
        {
            foreach (object? obj in _tabWorkspace.Items)
            {
                if (obj is TabItem tab)
                {
                    if (tab.Content is OpcClientView opc)
                    {
                        opc.CloseSession();
                    }
                    else if (tab.Content is PlcSessionView session)
                    {
                        session.CloseSession();
                    }
                    else if (tab.Content is PlcServerSessionView serverSession)
                    {
                        serverSession.CloseSession();
                    }
                    else if (tab.Content is ModbusRtuTcpServerView rtuSession)
                    {
                        rtuSession.CloseSession();
                    }
                }
            }
            UpdateStatusCounters();
        }

        private void CloseAllTabs()
        {
            for (int i = _tabWorkspace.Items.Count - 1; i >= 1; i--)
            {
                if (_tabWorkspace.Items[i] is TabItem tab)
                {
                    CloseTab(tab);
                }
            }
            SelectStartPage();
        }

        private async System.Threading.Tasks.Task ShowHelpDialogAsync()
        {
            string helpText =
                "Quick Guide:\n" +
                "1. Pick any PLC protocol or Simulator from the left Device List (or Start Page).\n" +
                "2. Enter connection settings and click Connect.\n" +
                "3. Use Read / Write controls to test single values, arrays, strings, or timer polling.\n" +
                "4. Check the bottom 'How To & Protocol Reference' panel for ready-to-copy C# code.\n\n" +
                "Common Address Formats:\n" +
                "- Modbus TCP : 4x1, 0x1, 1x1, 3x1, 4x1.5, 2#4x1\n" +
                "- Haiwell    : V0, V100.5, M0, X0, Y0, TV0, CV0\n" +
                "- Omron      : D0, D100.5, CIO0.00, W0.00, H0, A0\n" +
                "- Keyence    : DM100, DM100.5, MR0, R0, EM0\n" +
                "- IDEC       : D0, D100.5, M0, I0, Q0\n" +
                "- Schneider  : %MW0, %MW0.5, %M0, %I0.0, %Q0.0\n" +
                "- Mitsubishi : D0, D100.5, M0, L0, X0, Y0, R0, W0\n" +
                "- Siemens    : MW100, M0.0, I0.1, Q0.0, MB0, DB1.DBW0, DB1.DBX0.0\n" +
                "Server tabs  : Mitsubishi MC 3E (TCP default, UDP via the server tab checkbox), IDEC Modbus/Maintenance";

            await DialogHelper.ShowMessageAsync(this, "NWPLC Help", helpText);
        }

        private async System.Threading.Tasks.Task ShowAboutDialogAsync()
        {
            string aboutText =
                "NWPLC Test Tool by Ismail Lowkey\n" +
                "Version : 0.8.1\n" +
                "Runtime : " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription + "\n" +
                "OS      : " + System.Runtime.InteropServices.RuntimeInformation.OSDescription + "\n\n" +
                "Unified Industrial PLC & Modbus Tester powered by NWPLC.\n" +
                "Supports Modbus, Haiwell, Omron, Keyence, IDEC, Schneider, Mitsubishi, Siemens S7comm Simulators (Windows), and Server modes.";

            await DialogHelper.ShowMessageAsync(this, "About NWPLC Test Tool", aboutText);
        }

        private void CloseTab(TabItem tab)
        {
            if (tab.Content is OpcClientView opc)
            {
                opc.CloseSession();
            }
            else if (tab.Content is PlcSessionView session)
            {
                session.CloseSession();
            }
            else if (tab.Content is PlcServerSessionView serverSession)
            {
                serverSession.CloseSession();
            }
            else if (tab.Content is ModbusRtuTcpServerView rtuSession)
            {
                rtuSession.CloseSession();
            }

            _tabWorkspace.Items.Remove(tab);
            UpdateTabHeaderColors();
            UpdateStatusCounters();
        }

        private void StatusTimer_Tick(object? sender, EventArgs e)
        {
            try
            {
                double ramMb = Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024.0);
                _lblRamStatus.Text = "Ram: " + ramMb.ToString("F1") + "MB";
                UpdateStatusCounters();
            }
            catch
            {
            }
        }

        private void UpdateStatusCounters()
        {
            int totalTabs = Math.Max(0, _tabWorkspace.Items.Count - 1);
            int connectedCount = 0;
            int runningServerCount = 0;

            foreach (object? obj in _tabWorkspace.Items)
            {
                if (obj is TabItem tab)
                {
                    if (tab.Content is OpcClientView opc && opc.IsConnected)
                    {
                        connectedCount++;
                    }
                    else if (tab.Content is PlcSessionView session && session.IsPlcConnected)
                    {
                        connectedCount++;
                    }
                    else if (tab.Content is PlcServerSessionView serverSession && serverSession.IsServerRunning)
                    {
                        runningServerCount++;
                    }
                    else if (tab.Content is ModbusRtuTcpServerView rtuSession && rtuSession.IsServerRunning)
                    {
                        runningServerCount++;
                    }
                }
            }

            _lblTabStatus.Text = "AutoReconnect Default: False  |  Tabs: " + totalTabs +
                                 "  |  Connected: " + connectedCount +
                                 "  |  Servers Running: " + runningServerCount;
        }

        private void MainWindow_Closing(object? sender, WindowClosingEventArgs e)
        {
            _statusTimer.Stop();
            for (int i = _tabWorkspace.Items.Count - 1; i >= 1; i--)
            {
                if (_tabWorkspace.Items[i] is TabItem tab)
                {
                    CloseTab(tab);
                }
            }
        }
    }
}
