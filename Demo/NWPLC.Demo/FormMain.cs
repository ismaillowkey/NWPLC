using System;
using NWPLC.DemoShared;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using NWPLC.Demo.Controls;

namespace NWPLC.Demo
{
    /// <summary>
    /// Main window of the NWPLC Test Tool modeled after HslCommunication Test Tool.
    /// Features a left-side PLC Device TreeView and a right-side multi-tabbed workspace with closable tabs.
    /// </summary>
    public class FormMain : Form
    {
        private TreeView _treeDevices = null!;
        private TabControl _tabWorkspace = null!;
        private Label _lblRamStatus = null!;
        private Label _lblTabStatus = null!;
        private System.Windows.Forms.Timer _statusTimer = null!;

        public FormMain()
        {
            InitializeWindowLayout();
            PopulateDeviceTree();
            BuildStartPageTab();

            _statusTimer = new System.Windows.Forms.Timer();
            _statusTimer.Interval = 1500;
            _statusTimer.Tick += StatusTimer_Tick;
            _statusTimer.Start();
        }

        private void InitializeWindowLayout()
        {
            this.Text = "NWPLC Test Tool - Unified Industrial PLC & Modbus Tester by Ismail Lowkey";
            this.Size = new Size(1260, 880);
            this.MinimumSize = new Size(1060, 760);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.WindowState = FormWindowState.Maximized;
            this.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            LoadWindowIcon();

            // 1. Top Header Bar (Dark Slate Blue like HslCommunication Test Tool)
            Panel pnlTopBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 32,
                BackColor = Color.FromArgb(62, 73, 94)
            };

            // Menu: File, Help, About
            ContextMenuStrip fileMenu = new ContextMenuStrip();
            fileMenu.Items.Add("Start Page", null, (s, e) => SelectStartPage());
            fileMenu.Items.Add("Disconnect All Sessions", null, (s, e) => DisconnectAllSessions());
            fileMenu.Items.Add("Close All Tabs", null, (s, e) => CloseAllTabs());
            fileMenu.Items.Add(new ToolStripSeparator());
            fileMenu.Items.Add("Exit", null, (s, e) => this.Close());

            Label lblFile = CreateTopBarMenuLabel("File", 12);
            lblFile.Click += (s, e) => fileMenu.Show(lblFile, new Point(0, lblFile.Height + 4));

            Label lblHelp = CreateTopBarMenuLabel("Help", 56);
            lblHelp.Click += (s, e) => ShowHelpDialog();

            Label lblAbout = CreateTopBarMenuLabel("About", 106);
            lblAbout.Click += (s, e) => ShowAboutDialog();

            Label lblVersion = new Label
            {
                Text = "Version: 0.8.1",
                Location = new Point(168, 7),
                AutoSize = true,
                ForeColor = Color.White
            };

            _lblRamStatus = new Label
            {
                Text = "Ram: 25.0 MB",
                Location = new Point(275, 7),
                AutoSize = true,
                ForeColor = Color.Yellow
            };

            _lblTabStatus = new Label
            {
                Text = "AutoReconnect Default: False  |  Active Sessions: 0",
                Location = new Point(390, 7),
                AutoSize = true,
                ForeColor = Color.White
            };

            pnlTopBar.Controls.Add(lblFile);
            pnlTopBar.Controls.Add(lblHelp);
            pnlTopBar.Controls.Add(lblAbout);
            pnlTopBar.Controls.Add(lblVersion);
            pnlTopBar.Controls.Add(_lblRamStatus);
            pnlTopBar.Controls.Add(_lblTabStatus);

            // 2. Left Device List Panel
            Panel pnlLeft = new Panel
            {
                Dock = DockStyle.Left,
                Width = 225,
                Padding = new Padding(2)
            };

            Panel pnlDeviceHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
                BackColor = Color.FromArgb(62, 73, 94)
            };
            Label lblDeviceTitle = new Label
            {
                Text = "Device List",
                Location = new Point(6, 4),
                AutoSize = true,
                ForeColor = Color.White
            };
            pnlDeviceHeader.Controls.Add(lblDeviceTitle);

            _treeDevices = new TreeView
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                FullRowSelect = true,
                HideSelection = false,
                ItemHeight = 22,
                ShowLines = true,
                ShowPlusMinus = true,
                ShowRootLines = true,
                Font = new Font("Segoe UI", 9F)
            };
            _treeDevices.NodeMouseDoubleClick += TreeDevices_NodeMouseDoubleClick;
            _treeDevices.NodeMouseClick += TreeDevices_NodeMouseClick;

            pnlLeft.Controls.Add(_treeDevices);
            pnlLeft.Controls.Add(pnlDeviceHeader);

            // 3. Right Tabbed Workspace
            Panel pnlRight = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(2)
            };

            _tabWorkspace = new TabControl
            {
                Dock = DockStyle.Fill,
                DrawMode = TabDrawMode.OwnerDrawFixed,
                Padding = new Point(18, 4),
                ItemSize = new Size(175, 25)
            };
            _tabWorkspace.DrawItem += TabWorkspace_DrawItem;
            _tabWorkspace.MouseDown += TabWorkspace_MouseDown;

            pnlRight.Controls.Add(_tabWorkspace);

            // Add to Form in correct Dock Z-order
            this.Controls.Add(pnlRight);
            this.Controls.Add(pnlLeft);
            this.Controls.Add(pnlTopBar);
        }

        private void PopulateDeviceTree()
        {
            _treeDevices.BeginUpdate();
            _treeDevices.Nodes.Clear();

            // 1. Modbus
            TreeNode nodeModbus = CreateCategoryNode("Modbus");
            nodeModbus.Nodes.Add(CreateProtocolNode("Modbus Tcp"));
            nodeModbus.Nodes.Add(CreateProtocolNode("Modbus RTU over TCP"));
            nodeModbus.Nodes.Add(CreateProtocolNode("Modbus Serial Rtu"));
            _treeDevices.Nodes.Add(nodeModbus);

            // 2. Haiwell
            TreeNode nodeHaiwell = CreateCategoryNode("Haiwell");
            nodeHaiwell.Nodes.Add(CreateProtocolNode("Haiwell Tcp"));
            nodeHaiwell.Nodes.Add(CreateProtocolNode("Haiwell Serial Rtu"));
            nodeHaiwell.Nodes.Add(CreateProtocolNode("NetToHaiwellHappy.Core"));
            _treeDevices.Nodes.Add(nodeHaiwell);

            // 3. Omron
            TreeNode nodeOmron = CreateCategoryNode("Omron");
            nodeOmron.Nodes.Add(CreateProtocolNode("Omron Fins Tcp"));
            nodeOmron.Nodes.Add(CreateProtocolNode("Omron Fins Udp"));
            nodeOmron.Nodes.Add(CreateProtocolNode("Omron HostLink Serial"));
            nodeOmron.Nodes.Add(CreateProtocolNode("Omron CP Usb Direct"));
            nodeOmron.Nodes.Add(CreateProtocolNode("NetToCXSim.Core"));
            _treeDevices.Nodes.Add(nodeOmron);

            // 4. Keyence
            TreeNode nodeKeyence = CreateCategoryNode("Keyence");
            nodeKeyence.Nodes.Add(CreateProtocolNode("Keyence Kv Tcp"));
            nodeKeyence.Nodes.Add(CreateProtocolNode("Keyence Kv Udp"));
            _treeDevices.Nodes.Add(nodeKeyence);

            // 5. IDEC
            TreeNode nodeIdec = CreateCategoryNode("IDEC");
            nodeIdec.Nodes.Add(CreateProtocolNode("IDEC FC6A Tcp"));
            nodeIdec.Nodes.Add(CreateProtocolNode("IDEC MicroSmart Tcp"));
            nodeIdec.Nodes.Add(CreateProtocolNode("IDEC Micro Tcp"));
            nodeIdec.Nodes.Add(CreateProtocolNode("NetToIDECWindldr.Core"));
            _treeDevices.Nodes.Add(nodeIdec);

            // 6. Schneider
            TreeNode nodeSchneider = CreateCategoryNode("Schneider");
            nodeSchneider.Nodes.Add(CreateProtocolNode("Schneider M221 Tcp"));
            nodeSchneider.Nodes.Add(CreateProtocolNode("NetToMachineExpertBasic.Core"));
            nodeSchneider.Nodes.Add(CreateProtocolNode("Schneider M241 Tcp"));
            nodeSchneider.Nodes.Add(CreateProtocolNode("Schneider M251 Tcp"));
            _treeDevices.Nodes.Add(nodeSchneider);

            // 7. Mitsubishi
            TreeNode nodeMitsubishi = CreateCategoryNode("Mitsubishi");
            nodeMitsubishi.Nodes.Add(CreateProtocolNode("FX5U Ethernet"));
            nodeMitsubishi.Nodes.Add(CreateProtocolNode("FX3U Ethernet"));
            nodeMitsubishi.Nodes.Add(CreateProtocolNode("QJ71E71 Ethernet"));
            nodeMitsubishi.Nodes.Add(CreateProtocolNode("MELSEC-Q Ethernet"));
            nodeMitsubishi.Nodes.Add(CreateProtocolNode("MELSEC-Q EasySocket"));
            nodeMitsubishi.Nodes.Add(CreateProtocolNode("NetToGXSim2.Core"));
            nodeMitsubishi.Nodes.Add(CreateProtocolNode("NetToGXSim3.Core"));
            _treeDevices.Nodes.Add(nodeMitsubishi);

            // 7B. Siemens
            TreeNode nodeSiemens = CreateCategoryNode("Siemens");
            nodeSiemens.Nodes.Add(CreateProtocolNode("Siemens S7 Tcp"));
            _treeDevices.Nodes.Add(nodeSiemens);

            TreeNode nodeDelta = CreateCategoryNode("Delta");
            nodeDelta.Nodes.Add(CreateProtocolNode("NWDeltaDVPEthernet"));
            _treeDevices.Nodes.Add(nodeDelta);

            TreeNode nodeOpc = CreateCategoryNode("OPC");
            nodeOpc.Nodes.Add(CreateProtocolNode(OpcClientSession.UaKey));
            nodeOpc.Nodes.Add(CreateProtocolNode(OpcClientSession.DaKey));
            _treeDevices.Nodes.Add(nodeOpc);
            nodeOpc.Expand();

            // 8. Server (slave) modes - these live outside IPlcClient.
            TreeNode nodeServer = CreateCategoryNode("Server");
            nodeServer.Nodes.Add(CreateProtocolNode(UserControlPlcServerSession.ModbusServerKey));
            nodeServer.Nodes.Add(CreateProtocolNode(ModbusRtuTcpServerSession.ProtocolKey));
            nodeServer.Nodes.Add(CreateProtocolNode(UserControlPlcServerSession.HaiwellServerKey));
            nodeServer.Nodes.Add(CreateProtocolNode(UserControlPlcServerSession.OmronServerKey));
            nodeServer.Nodes.Add(CreateProtocolNode(UserControlPlcServerSession.MitsubishiServerKey));
            nodeServer.Nodes.Add(CreateProtocolNode(UserControlPlcServerSession.IdecServerKey));
            nodeServer.Nodes.Add(CreateProtocolNode(UserControlPlcServerSession.KeyenceServerKey));
            nodeServer.Nodes.Add(CreateProtocolNode(UserControlPlcServerSession.M221ServerKey));
            _treeDevices.Nodes.Add(nodeServer);

            nodeModbus.Expand();
            nodeHaiwell.Expand();
            nodeOmron.Expand();
            nodeMitsubishi.Expand();
            nodeSiemens.Expand();
            nodeServer.Expand();
            _treeDevices.EndUpdate();
        }

        private static TreeNode CreateCategoryNode(string title)
        {
            TreeNode node = new TreeNode(title + " ");
            node.NodeFont = new Font("Segoe UI", 9F, FontStyle.Bold);
            return node;
        }

        private static TreeNode CreateProtocolNode(string protocolName)
        {
            TreeNode node = new TreeNode(protocolName);
            node.Tag = protocolName;
            return node;
        }

        private void BuildStartPageTab()
        {
            TabPage startTab = new TabPage("Start Page");
            startTab.BackColor = Color.White;

            Panel pnlWelcome = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24),
                AutoScroll = true
            };

            Label lblTitle = new Label
            {
                Text = "NWPLC Unified Industrial Communication Test Tool",
                Location = new Point(24, 20),
                AutoSize = true,
                Font = new Font("Segoe UI", 15F, FontStyle.Bold),
                ForeColor = Color.FromArgb(46, 77, 123)
            };

            Label lblSub = new Label
            {
                Text = "Select any PLC protocol on the left Device List (click or double-click) to open a new test tab.\r\n" +
                       "You can open multiple tabs simultaneously (e.g., Modbus TCP, Haiwell TCP, Omron FINS UDP, Keyence KV, IDEC FC6A, Schneider M221, Siemens S7comm).\r\n" +
                       "The Server group opens slave/server tabs (Mitsubishi MC 3E TCP/UDP, IDEC Modbus/Maintenance) which run outside IPlcClient.",
                Location = new Point(26, 56),
                Size = new Size(860, 60),
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = Color.DimGray
            };

            GroupBox grpQuick = new GroupBox
            {
                Text = "Quick Launch Protocol Tab",
                Location = new Point(26, 112),
                Size = new Size(880, 448)
            };

            string[] quickProtocols = new string[]
            {
                "Modbus Tcp", "Modbus RTU over TCP", "Modbus Serial Rtu", "Haiwell Tcp", "Haiwell Serial Rtu", "NetToHaiwellHappy.Core",
                "Omron Fins Tcp", "Omron Fins Udp", "Omron HostLink Serial", "Omron CP Usb Direct",
                "Keyence Kv Tcp", "Keyence Kv Udp", "IDEC FC6A Tcp", "NetToIDECWindldr.Core", "Schneider M221 Tcp",
                "NetToMachineExpertBasic.Core",
                OpcClientSession.UaKey, OpcClientSession.DaKey,
                UserControlPlcServerSession.ModbusServerKey, ModbusRtuTcpServerSession.ProtocolKey, UserControlPlcServerSession.HaiwellServerKey, UserControlPlcServerSession.OmronServerKey, UserControlPlcServerSession.MitsubishiServerKey, UserControlPlcServerSession.IdecServerKey, UserControlPlcServerSession.KeyenceServerKey,
                UserControlPlcServerSession.M221ServerKey,
                "FX5U Ethernet", "FX3U Ethernet", "QJ71E71 Ethernet", "MELSEC-Q Ethernet", "MELSEC-Q EasySocket", "NetToCXSim.Core", "NetToGXSim2.Core", "NetToGXSim3.Core",
                "Siemens S7 Tcp", "NWDeltaDVPEthernet"
            };

            for (int i = 0; i < quickProtocols.Length; i++)
            {
                string proto = quickProtocols[i];
                int col = i % 4;
                int row = i / 4;
                Button btn = new Button
                {
                    Text = proto,
                    Location = new Point(18 + (col * 212), 28 + (row * 46)),
                    Size = new Size(198, 36),
                    FlatStyle = FlatStyle.System
                };
                btn.Click += (s, e) => OpenProtocolTab(proto);
                grpQuick.Controls.Add(btn);
            }

            pnlWelcome.Controls.Add(lblTitle);
            pnlWelcome.Controls.Add(lblSub);
            pnlWelcome.Controls.Add(grpQuick);
            startTab.Controls.Add(pnlWelcome);

            _tabWorkspace.TabPages.Add(startTab);
        }

        private void TreeDevices_NodeMouseClick(object? sender, TreeNodeMouseClickEventArgs e)
        {
            // When clicking a leaf protocol node, open a new tab immediately as requested by Paduka Raja.ST
            if (e.Node != null && e.Node.Tag is string protocolKey)
            {
                OpenProtocolTab(protocolKey);
            }
        }

        private void TreeDevices_NodeMouseDoubleClick(object? sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node != null && e.Node.Tag is string protocolKey)
            {
                OpenProtocolTab(protocolKey);
            }
        }

        private void OpenProtocolTab(string protocolKey)
        {
            string tabTitle = protocolKey + " Demo   ";
            TabPage page = new TabPage(tabTitle);
            page.Tag = protocolKey;

            // Server (slave) keys belong to the PlcLibServer layer, which sits outside IPlcClient.
            if (protocolKey == OpcClientSession.UaKey || protocolKey == OpcClientSession.DaKey)
            {
                page.Controls.Add(new UserControlOpcClient(protocolKey) { Dock = DockStyle.Fill });
            }
            else if (protocolKey == ModbusRtuTcpServerSession.ProtocolKey)
            {
                ModbusRtuTcpServerSession serverControl = new ModbusRtuTcpServerSession();
                serverControl.Dock = DockStyle.Fill;
                page.Controls.Add(serverControl);
            }
            else if (UserControlPlcServerSession.IsServerKey(protocolKey))
            {
                UserControlPlcServerSession serverControl = new UserControlPlcServerSession(protocolKey);
                serverControl.Dock = DockStyle.Fill;
                page.Controls.Add(serverControl);
            }
            else
            {
                UserControlPlcSession sessionControl = new UserControlPlcSession(protocolKey);
                sessionControl.Dock = DockStyle.Fill;
                page.Controls.Add(sessionControl);
            }

            _tabWorkspace.TabPages.Add(page);
            _tabWorkspace.SelectedTab = page;
            UpdateStatusCounters();
        }

        #region Owner-Drawn Closable Tabs (Orange Active Highlight + Close 'X' Button)

        private void TabWorkspace_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _tabWorkspace.TabPages.Count)
            {
                return;
            }

            TabPage page = _tabWorkspace.TabPages[e.Index];
            Rectangle tabRect = _tabWorkspace.GetTabRect(e.Index);
            bool isSelected = (_tabWorkspace.SelectedIndex == e.Index);

            Color backColor;
            Color foreColor;
            if (isSelected)
            {
                // Gold/Orange active tab style matching HslCommunication Test Tool screenshot
                backColor = Color.FromArgb(255, 212, 96);
                foreColor = Color.Black;
            }
            else
            {
                backColor = Color.FromArgb(62, 73, 94);
                foreColor = Color.White;
            }

            using (SolidBrush brush = new SolidBrush(backColor))
            {
                e.Graphics.FillRectangle(brush, tabRect);
            }

            string title = page.Text.Trim();
            Rectangle textRect = new Rectangle(tabRect.X + 6, tabRect.Y + 4, tabRect.Width - 24, tabRect.Height - 4);
            TextRenderer.DrawText(e.Graphics, title, this.Font, textRect, foreColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            // Draw Close '脳' button on all tabs except Start Page (index 0)
            if (e.Index > 0)
            {
                Rectangle closeRect = GetCloseButtonRect(tabRect);
                TextRenderer.DrawText(e.Graphics, "脳", new Font("Segoe UI", 10F, FontStyle.Bold), closeRect, foreColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private void TabWorkspace_MouseDown(object? sender, MouseEventArgs e)
        {
            for (int i = 1; i < _tabWorkspace.TabPages.Count; i++)
            {
                Rectangle tabRect = _tabWorkspace.GetTabRect(i);
                Rectangle closeRect = GetCloseButtonRect(tabRect);
                if (closeRect.Contains(e.Location))
                {
                    CloseTabAt(i);
                    break;
                }
            }
        }

        private static Rectangle GetCloseButtonRect(Rectangle tabRect)
        {
            return new Rectangle(tabRect.Right - 20, tabRect.Top + 4, 16, 16);
        }

        private void LoadWindowIcon()
        {
            try
            {
                System.Reflection.Assembly asm = typeof(FormMain).Assembly;
                using (System.IO.Stream? stream = asm.GetManifestResourceStream("NWPLC.Demo.Assets.nwplc.ico"))
                {
                    if (stream != null)
                    {
                        this.Icon = new Icon(stream);
                        return;
                    }
                }

                Icon? associated = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (associated != null)
                {
                    this.Icon = associated;
                }
            }
            catch
            {
            }
        }

        private static Label CreateTopBarMenuLabel(string text, int x)
        {
            Label lbl = new Label
            {
                Text = text,
                Location = new Point(x, 7),
                AutoSize = true,
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            lbl.MouseEnter += (s, e) => lbl.ForeColor = Color.FromArgb(255, 212, 96);
            lbl.MouseLeave += (s, e) => lbl.ForeColor = Color.White;
            return lbl;
        }

        private void SelectStartPage()
        {
            if (_tabWorkspace.TabPages.Count > 0)
            {
                _tabWorkspace.SelectedIndex = 0;
            }
        }

        private void DisconnectAllSessions()
        {
            for (int i = 1; i < _tabWorkspace.TabPages.Count; i++)
            {
                foreach (Control ctrl in _tabWorkspace.TabPages[i].Controls)
                {
                    if (ctrl is UserControlOpcClient opc)
                    {
                        opc.CloseSession();
                    }
                    else if (ctrl is UserControlPlcSession session)
                    {
                        session.CloseSession();
                    }
                    else if (ctrl is UserControlPlcServerSession serverSession)
                    {
                        serverSession.CloseSession();
                    }
                    else if (ctrl is ModbusRtuTcpServerSession rtuSession)
                    {
                        rtuSession.StopServer();
                    }
                }
            }
            UpdateStatusCounters();
        }

        private void CloseAllTabs()
        {
            for (int i = _tabWorkspace.TabPages.Count - 1; i >= 1; i--)
            {
                CloseTabAt(i);
            }
            SelectStartPage();
        }

        private void ShowHelpDialog()
        {
            string helpText =
                "Quick Guide:\r\n" +
                "1. Pick any PLC protocol or Simulator from the left Device List (or Start Page).\r\n" +
                "2. Enter connection settings and click Connect.\r\n" +
                "3. Use Read / Write controls to test single values, arrays, strings, or timer polling.\r\n" +
                "4. Check the bottom 'How To & Protocol Reference' panel for ready-to-copy C# code.\r\n\r\n" +
                "Common Address Formats:\r\n" +
                "- Modbus TCP : 4x1, 0x1, 1x1, 3x1, 4x1.5, 2#4x1\r\n" +
                "- Haiwell    : V0, V100.5, M0, X0, Y0, TV0, CV0\r\n" +
                "- Omron      : D0, D100.5, CIO0.00, W0.00, H0, A0\r\n" +
                "- Keyence    : DM100, DM100.5, MR0, R0, EM0\r\n" +
                "- IDEC       : D0, D100.5, M0, I0, Q0\r\n" +
                "- Schneider  : %MW0, %MW0.5, %M0, %I0.0, %Q0.0\r\n" +
                "- Mitsubishi : D0, D100.5, M0, L0, X0, Y0, R0, W0\r\n" +
                "- Siemens    : MW100, M0.0, I0.1, Q0.0, MB0, DB1.DBW0, DB1.DBX0.0\r\n" +
                "Server tabs  : Mitsubishi MC 3E (TCP default, UDP via the server tab checkbox), IDEC Modbus/Maintenance";

            MessageBox.Show(this, helpText, "NWPLC Help", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowAboutDialog()
        {
            string aboutText =
                "NWPLC Test Tool by Ismail Lowkey\r\n" +
                "Version : 0.8.1\r\n" +
                "Runtime : .NET Framework 4.7.2\r\n\r\n" +
                "Unified Industrial PLC & Modbus Tester powered by NWPLC.\r\n" +
                "Supports Modbus, Haiwell, Omron, Keyence, IDEC, Schneider, Mitsubishi, Siemens S7comm Simulators, and Server modes.";

            MessageBox.Show(this, aboutText, "About NWPLC Test Tool", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void CloseTabAt(int index)
        {
            if (index <= 0 || index >= _tabWorkspace.TabPages.Count)
            {
                return;
            }

            TabPage page = _tabWorkspace.TabPages[index];
            foreach (Control ctrl in page.Controls)
            {
                if (ctrl is UserControlOpcClient opc)
                {
                    opc.CloseSession();
                }
                else if (ctrl is UserControlPlcSession session)
                {
                    session.CloseSession();
                }

                if (ctrl is UserControlPlcServerSession serverSession)
                {
                    serverSession.CloseSession();
                }
                if (ctrl is ModbusRtuTcpServerSession rtuSession)
                {
                    rtuSession.StopServer();
                }
            }

            _tabWorkspace.TabPages.RemoveAt(index);
            page.Dispose();
            UpdateStatusCounters();
        }

        #endregion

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
            int totalSessions = Math.Max(0, _tabWorkspace.TabPages.Count - 1);
            int connectedCount = 0;
            int runningServerCount = 0;

            for (int i = 1; i < _tabWorkspace.TabPages.Count; i++)
            {
                foreach (Control ctrl in _tabWorkspace.TabPages[i].Controls)
                {
                    if (ctrl is UserControlOpcClient opc && opc.IsConnected)
                    {
                        connectedCount++;
                    }
                    else if (ctrl is UserControlPlcSession session && session.IsPlcConnected)
                    {
                        connectedCount++;
                    }

                    // Server tabs are counted separately because they are not PLC clients.
                    if (ctrl is UserControlPlcServerSession serverSession && serverSession.IsServerRunning)
                    {
                        runningServerCount++;
                    }
                    if (ctrl is ModbusRtuTcpServerSession rtuSession && rtuSession.IsServerRunning)
                    {
                        runningServerCount++;
                    }
                }
            }

            _lblTabStatus.Text = "AutoReconnect Default: False  |  Tabs: " + totalSessions +
                                 "  |  Connected: " + connectedCount +
                                 "  |  Servers Running: " + runningServerCount;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            for (int i = _tabWorkspace.TabPages.Count - 1; i >= 1; i--)
            {
                CloseTabAt(i);
            }
            base.OnFormClosing(e);
        }
    }
}
