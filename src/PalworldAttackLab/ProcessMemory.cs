using Microsoft.Win32.SafeHandles;
using System.Buffers.Binary;

namespace PalworldAttackLab;

internal sealed class ProcessMemory : IDisposable
{
    private readonly SafeProcessHandle _handle;

    private ProcessMemory(SafeProcessHandle handle, int processId, bool canWrite)
    {
        _handle = handle;
        ProcessId = processId;
        CanWrite = canWrite;
    }

    public int ProcessId { get; }
    public bool CanWrite { get; }

    public static ProcessMemory OpenRead(int processId)
    {
        ProcessAccess access = ProcessAccess.QueryLimitedInformation | ProcessAccess.VmRead;
        SafeProcessHandle handle = NativeMethods.OpenProcess(access, false, processId);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            throw NativeMethods.LastError($"OpenProcess(read, PID {processId}) failed");
        }

        return new ProcessMemory(handle, processId, canWrite: false);
    }

    public static ProcessMemory OpenTransientWrite(int processId)
    {
        ProcessAccess access = ProcessAccess.QueryLimitedInformation |
                               ProcessAccess.VmRead |
                               ProcessAccess.VmWrite |
                               ProcessAccess.VmOperation;
        SafeProcessHandle handle = NativeMethods.OpenProcess(access, false, processId);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            throw NativeMethods.LastError($"OpenProcess(write, PID {processId}) failed");
        }

        return new ProcessMemory(handle, processId, canWrite: true);
    }

    public byte[] ReadBytes(ulong address, int count)
    {
        if (count <= 0)
            throw new ArgumentOutOfRangeException(nameof(count));

        byte[] buffer = new byte[count];
        if (!NativeMethods.ReadProcessMemory(_handle, ToIntPtr(address), buffer, (nuint)count, out nuint read) || read != (nuint)count)
            throw NativeMethods.LastError($"ReadProcessMemory(0x{address:X}, {count}) failed or was partial ({read}/{count})");

        return buffer;
    }

    public bool TryReadBytes(ulong address, int count, out byte[] buffer)
    {
        buffer = new byte[count];
        if (!NativeMethods.ReadProcessMemory(_handle, ToIntPtr(address), buffer, (nuint)count, out nuint read) || read != (nuint)count)
        {
            buffer = Array.Empty<byte>();
            return false;
        }

        return true;
    }

    public int ReadInt32(ulong address) => BinaryPrimitives.ReadInt32LittleEndian(ReadBytes(address, 4));
    public uint ReadUInt32(ulong address) => BinaryPrimitives.ReadUInt32LittleEndian(ReadBytes(address, 4));
    public ulong ReadUInt64(ulong address) => BinaryPrimitives.ReadUInt64LittleEndian(ReadBytes(address, 8));
    public ushort ReadUInt16(ulong address) => BinaryPrimitives.ReadUInt16LittleEndian(ReadBytes(address, 2));
    public float ReadSingle(ulong address) => BitConverter.Int32BitsToSingle(ReadInt32(address));
    public bool ReadBoolean(ulong address) => ReadBytes(address, 1)[0] != 0;

    public bool TryReadInt32(ulong address, out int value)
    {
        value = 0;
        if (!TryReadBytes(address, 4, out byte[] bytes))
            return false;
        value = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        return true;
    }

    public bool TryReadUInt64(ulong address, out ulong value)
    {
        value = 0;
        if (!TryReadBytes(address, 8, out byte[] bytes))
            return false;
        value = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        return true;
    }

    public void WriteSingle(ulong address, float value)
    {
        if (!CanWrite)
            throw new InvalidOperationException("This handle was opened read-only.");

        byte[] buffer = BitConverter.GetBytes(value);
        if (!NativeMethods.WriteProcessMemory(_handle, ToIntPtr(address), buffer, (nuint)buffer.Length, out nuint written) || written != (nuint)buffer.Length)
            throw NativeMethods.LastError($"WriteProcessMemory(0x{address:X}, 4) failed or was partial ({written}/4)");
    }

    private static nint ToIntPtr(ulong address) => new(unchecked((long)address));

    public void Dispose() => _handle.Dispose();
}
