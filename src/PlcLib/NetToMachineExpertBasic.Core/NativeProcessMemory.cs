using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace NetToMachineExpertBasic.Core;

internal sealed class NativeProcessMemory : IDisposable
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, int processId);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(SafeProcessHandle process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr bytesRead);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(SafeProcessHandle process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr bytesWritten);
    private readonly SafeProcessHandle _handle;
    internal NativeProcessMemory(int processId)
    {
        _handle = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008, false, processId);
        if (_handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot open the simulator process. Check Windows privileges.");
    }
    private static IntPtr Address(ulong value)
    {
        if (value == 0 || value > uint.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
        if (IntPtr.Size == 4) return new IntPtr(unchecked((int)(uint)value));
        return new IntPtr((long)value);
    }
    internal byte[] Read(ulong address, int count)
    {
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        byte[] data = new byte[count];
        if (!ReadProcessMemory(_handle, Address(address), data, new UIntPtr((uint)count), out UIntPtr read) || read.ToUInt64() != (ulong)count)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Simulator memory could not be read completely.");
        return data;
    }
    internal void Write(ulong address, byte[] data)
    {
        if (data.Length == 0) throw new ArgumentOutOfRangeException(nameof(data));
        if (!WriteProcessMemory(_handle, Address(address), data, new UIntPtr((uint)data.Length), out UIntPtr written) || written.ToUInt64() != (ulong)data.Length)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Simulator memory could not be written completely.");
    }
    public void Dispose() => _handle.Dispose();
}
