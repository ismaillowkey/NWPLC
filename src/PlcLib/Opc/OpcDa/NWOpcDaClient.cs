using Microsoft.Win32;
using NWPLC.OpcDa;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
#if NET6_0_OR_GREATER
using System.Runtime.Versioning;
#endif

namespace NWPLC
{
#if NET6_0_OR_GREATER
    [SupportedOSPlatform("windows")]
#endif
    public sealed class NWOpcDaClient : NWOpcClientBase
    {
        private IOPCServer? server;
        private object? group;
        private int groupHandle;
        private readonly Dictionary<string, int> handles = new Dictionary<string, int>(StringComparer.Ordinal);

        [DllImport("oleaut32.dll")]
        private static extern int VariantClear(IntPtr value);

        public string ProgId { get; set; }
        public override bool IsConnected => group != null;

        public NWOpcDaClient(string progId)
        {
            ProgId = progId;
        }

        public static string[] DiscoverLocalServers()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return Array.Empty<string>();

            var servers = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "{63D5F430-CFE4-11d1-B2C8-0060083BA1FB}",
                "{63D5F432-CFE4-11d1-B2C8-0060083BA1FB}",
                "{CC603642-66D7-48f1-B69A-B625E73652D7}"
            };

            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                using var registry = RegistryKey.OpenBaseKey(hive, view);
                using var classes = registry.OpenSubKey(@"Software\Classes\CLSID");
                if (classes == null)
                    continue;

                foreach (string key in classes.GetSubKeyNames())
                {
                    try
                    {
                        using var cls = classes.OpenSubKey(key);
                        using var implemented = cls?.OpenSubKey("Implemented Categories");
                        if (implemented == null || !categories.Overlaps(implemented.GetSubKeyNames()))
                            continue;
                        using var progId = cls!.OpenSubKey("ProgID") ?? cls.OpenSubKey("VersionIndependentProgID");
                        if (progId?.GetValue("") is string name && !string.IsNullOrWhiteSpace(name))
                            servers.Add(name);
                    }
                    catch (UnauthorizedAccessException) { /* Skip inaccessible registrations. */ }
                    catch (System.Security.SecurityException) { }
                }
            }
            var result = new string[servers.Count];
            servers.CopyTo(result);
            return result;
        }

        protected override Task OpenAsync()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                throw new PlatformNotSupportedException("OPC DA requires Windows.");
            if (string.IsNullOrWhiteSpace(ProgId))
                throw new ArgumentException("Specify a server ProgID.");

            var type = Type.GetTypeFromProgID(ProgId.Trim(), true);
            object instance = Activator.CreateInstance(type!)!;
            server = instance as IOPCServer;
            if (server == null)
            {
                Release(instance);
                throw new InvalidOperationException("Server does not implement IOPCServer.");
            }

            var iid = typeof(IOPCItemMgt).GUID;
            int hr = server.AddGroup("NWPLC_" + Guid.NewGuid().ToString("N"), true, 500, 1,
                IntPtr.Zero, IntPtr.Zero, 0, out groupHandle, out _, ref iid, out group);
            Marshal.ThrowExceptionForHR(hr);
            if (!(group is IOPCSyncIO))
                throw new NotSupportedException("Server does not support synchronous OPC DA I/O.");
            return Task.CompletedTask;
        }

        private static void Release(object? instance)
        {
            if (instance != null && Marshal.IsComObject(instance))
                Marshal.ReleaseComObject(instance);
        }

        protected override Task CloseAsync()
        {
            handles.Clear();
            try
            {
                if (group != null)
                    server!.RemoveGroup(groupHandle, true);
            }
            finally
            {
                Release(group);
                group = null;
                Release(server);
                server = null;
            }
            return Task.CompletedTask;
        }

        protected override bool IsConnectionError(Exception error)
        {
            switch ((uint)error.HResult)
            {
                case 0x80010108: // RPC_E_DISCONNECTED
                case 0x800706BA: // RPC_S_SERVER_UNAVAILABLE
                case 0x800706BE: // RPC_S_CALL_FAILED
                case 0x800401FD: // CO_E_OBJNOTCONNECTED
                    return true;
                default:
                    return error is InvalidComObjectException;
            }
        }

        private static IEnumerable<string> BrowseNames(IOPCBrowseServerAddressSpace browser, OPCBROWSETYPE type)
        {
            int hr = browser.BrowseOPCItemIDs(type, "", 0, 0, out var names);
            Marshal.ThrowExceptionForHR(hr);
            if (names == null)
                yield break;
            try
            {
                var buffer = new string[1];
                while ((hr = names.Next(1, buffer, IntPtr.Zero)) == 0)
                    yield return buffer[0];
                Marshal.ThrowExceptionForHR(hr);
            }
            finally { Release(names); }
        }

        protected override Task<OpcBrowseItem[]> BrowseCoreAsync(string? parent)
        {
            if (!(server is IOPCBrowseServerAddressSpace browser))
                throw new NotSupportedException("Server does not support Browse. Enter an Item ID.");

            var result = new List<OpcBrowseItem>();
            Marshal.ThrowExceptionForHR(browser.QueryOrganization(out var organization));
            var filter = OPCBROWSETYPE.OPC_FLAT;
            if (organization == OPCNAMESPACETYPE.OPC_NS_HIERARCHICAL)
            {
                if (browser.ChangeBrowsePosition(OPCBROWSEDIRECTION.OPC_BROWSE_TO, "") < 0)
                {
                    while (browser.ChangeBrowsePosition(OPCBROWSEDIRECTION.OPC_BROWSE_UP, "") == 0) { }
                }

                if (!string.IsNullOrEmpty(parent))
                {
                    foreach (string part in parent!.Split('\0'))
                        Marshal.ThrowExceptionForHR(browser.ChangeBrowsePosition(OPCBROWSEDIRECTION.OPC_BROWSE_DOWN, part));
                }
                foreach (string branch in BrowseNames(browser, OPCBROWSETYPE.OPC_BRANCH))
                {
                    string path = branch;
                    if (!string.IsNullOrEmpty(parent))
                        path = parent + "\0" + branch;
                    result.Add(new OpcBrowseItem(path, branch, false, true));
                }
                filter = OPCBROWSETYPE.OPC_LEAF;
            }

            foreach (string leaf in BrowseNames(browser, filter))
            {
                string id = leaf;
                if (filter == OPCBROWSETYPE.OPC_LEAF)
                    Marshal.ThrowExceptionForHR(browser.GetItemID(leaf, out id));
                result.Add(new OpcBrowseItem(id, leaf, true, false));
            }
            return Task.FromResult(result.ToArray());
        }

        private static void CheckItem(int hr, IntPtr errors)
        {
            try
            {
                Marshal.ThrowExceptionForHR(hr);
                if (errors != IntPtr.Zero)
                    Marshal.ThrowExceptionForHR(Marshal.ReadInt32(errors));
            }
            finally { Marshal.FreeCoTaskMem(errors); }
        }

        private int Resolve(string address)
        {
            if (handles.TryGetValue(address, out int handle))
                return handle;

            var item = new OPCITEMDEF
            {
                szAccessPath = "",
                szItemID = address,
                bActive = 1,
                hClient = handles.Count + 1
            };
            int hr = ((IOPCItemMgt)group!).AddItems(1, new[] { item }, out var results, out var errors);
            try
            {
                CheckItem(hr, errors);
                if (results == IntPtr.Zero)
                    throw new InvalidOperationException("Missing AddItems response.");
                var result = Marshal.PtrToStructure<OPCITEMRESULT>(results);
                Marshal.FreeCoTaskMem(result.pBlob);
                handles.Add(address, result.hServer);
                return result.hServer;
            }
            finally { Marshal.FreeCoTaskMem(results); }
        }

        protected override Task<OpcTagValue[]> ReadCoreAsync(string[] addresses)
        {
            var tags = new OpcTagValue[addresses.Length];
            var ids = new List<int>();
            var indices = new List<int>();
            for (int i = 0; i < addresses.Length; i++)
            {
                try
                {
                    ids.Add(Resolve(addresses[i]));
                    indices.Add(i);
                }
                catch (COMException ex) when (!IsConnectionError(ex))
                {
                    tags[i] = new OpcTagValue(addresses[i], null, false, ex.Message, DateTime.MinValue);
                }
            }
            if (ids.Count == 0)
                return Task.FromResult(tags);

            int hr = ((IOPCSyncIO)group!).Read(OPCDATASOURCE.OPC_DS_DEVICE, ids.Count, ids.ToArray(),
                out var states, out var errors);
            try
            {
                Marshal.ThrowExceptionForHR(hr);
                if (states == IntPtr.Zero)
                    throw new InvalidOperationException("Missing item states.");

                // OPCITEMSTATE has a 16-byte header followed by an architecture-sized VARIANT.
                int stride = 16 + VariantSize;
                for (int i = 0; i < ids.Count; i++)
                {
                    int index = indices[i];
                    var state = IntPtr.Add(states, i * stride);
                    var variant = IntPtr.Add(state, 16);
                    int code = Marshal.ReadInt32(errors, i * sizeof(int));
                    if (code < 0)
                    {
                        tags[index] = new OpcTagValue(addresses[index], null, false, "0x" + code.ToString("X8"), DateTime.MinValue);
                        continue;
                    }
                    long time = Marshal.ReadInt64(state, 4);
                    int quality = Marshal.ReadInt16(state, 12) & 0xC0;
                    string status = "Bad";
                    if (quality == 192)
                        status = "Good";
                    else if (quality == 64)
                        status = "Uncertain";
                    var timestamp = DateTime.MinValue;
                    if (time > 0)
                        timestamp = DateTime.FromFileTimeUtc(time);
                    tags[index] = new OpcTagValue(addresses[index], Marshal.GetObjectForNativeVariant(variant),
                        quality == 192, status, timestamp);
                }
            }
            finally
            {
                if (hr >= 0 && states != IntPtr.Zero)
                {
                    for (int i = 0; i < ids.Count; i++)
                        VariantClear(IntPtr.Add(states, i * (16 + VariantSize) + 16));
                }
                Marshal.FreeCoTaskMem(states);
                Marshal.FreeCoTaskMem(errors);
            }
            return Task.FromResult(tags);
        }

        private static int VariantSize => 8 + 2 * IntPtr.Size;

        protected override Task WriteCoreAsync(string address, object value)
        {
            int handle = Resolve(address);
            var variant = Marshal.AllocCoTaskMem(VariantSize);
            Marshal.WriteInt16(variant, 0);
            try
            {
                Marshal.GetNativeVariantForObject(value, variant);
                int hr = ((IOPCSyncIO)group!).Write(1, new[] { handle }, variant, out var errors);
                CheckItem(hr, errors);
            }
            finally
            {
                VariantClear(variant);
                Marshal.FreeCoTaskMem(variant);
            }
            return Task.CompletedTask;
        }
    }
}
