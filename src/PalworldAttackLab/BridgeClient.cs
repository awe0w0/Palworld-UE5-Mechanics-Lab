using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PalworldAttackLab;

internal sealed class BridgeClient : IDisposable
{
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;
    private const uint WaitObject0 = 0;
    private readonly NamedPipeClientStream _pipe;
    private readonly object _sync = new();
    private bool _disposed;

    private BridgeClient(int processId, string dllPath, string dllSha256, NamedPipeClientStream pipe)
    {
        ProcessId = processId;
        DllPath = dllPath;
        DllSha256 = dllSha256;
        _pipe = pipe;
    }

    public int ProcessId { get; }
    public string DllPath { get; }
    public string DllSha256 { get; }

    public static BridgeClient LoadAndConnect(int processId)
    {
        string expectedPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, TargetProfile.BridgeFileName));
        if (!File.Exists(expectedPath))
            throw new FileNotFoundException("游戏线程桥 DLL 不在程序目录中。", expectedPath);
        if (!string.Equals(Path.GetFileName(expectedPath), TargetProfile.BridgeFileName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("桥 DLL 文件名不符合固定配置。");

        string sha256;
        using (FileStream stream = File.OpenRead(expectedPath))
            sha256 = Convert.ToHexString(SHA256.HashData(stream));

        using Process process = Process.GetProcessById(processId);
        ValidateTargetProcess(process);
        ProcessModule? existing = FindBridgeModule(process);
        if (existing is not null && !string.Equals(Path.GetFullPath(existing.FileName), expectedPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"目标进程已加载同名但路径不同的桥 DLL：{existing.FileName}");

        if (existing is null)
        {
            InjectLibrary(process, expectedPath);
            bool loaded = false;
            for (int attempt = 0; attempt < 50; attempt++)
            {
                Thread.Sleep(100);
                process.Refresh();
                ProcessModule? module = FindBridgeModule(process);
                if (module is not null && string.Equals(Path.GetFullPath(module.FileName), expectedPath, StringComparison.OrdinalIgnoreCase))
                {
                    loaded = true;
                    break;
                }
            }
            if (!loaded)
                throw new IOException("LoadLibraryW 已返回，但目标进程中没有出现桥 DLL。");
        }

        var pipe = new NamedPipeClientStream(
            ".",
            $"PalworldMechanicsBridge_{processId}",
            PipeDirection.InOut,
            PipeOptions.WriteThrough);
        try
        {
            pipe.Connect(8_000);
            pipe.ReadMode = PipeTransmissionMode.Message;
            var client = new BridgeClient(processId, expectedPath, sha256, pipe);
            BridgeResponse ping = client.Send(BridgeRequest.Create(BridgeOperation.Ping), allowError: false);
            if (ping.PlayerController == 0 || ping.MovementComponent == 0)
                throw new InvalidDataException("桥已连接，但本地玩家指针验证失败。");
            return client;
        }
        catch
        {
            pipe.Dispose();
            throw;
        }
    }

    public BridgeResponse ApplyMovement(ulong optionSubsystem, float? jumpMultiplier, float? moveMultiplier)
    {
        BridgeRequest request = BridgeRequest.Create(BridgeOperation.ApplyMovementMultipliers, optionSubsystem);
        if (jumpMultiplier.HasValue)
        {
            request.Flags |= BridgeRequestFlags.ApplyJump;
            request.JumpMultiplier = jumpMultiplier.Value;
        }
        if (moveMultiplier.HasValue)
        {
            request.Flags |= BridgeRequestFlags.ApplyMove;
            request.MoveMultiplier = moveMultiplier.Value;
        }
        return Send(request, allowError: false);
    }

    public BridgeResponse RestoreMovement(ulong optionSubsystem) =>
        Send(BridgeRequest.Create(BridgeOperation.RestoreMovementMultipliers, optionSubsystem), allowError: false);

    public BridgeResponse SetFlying(ulong optionSubsystem, bool enabled)
    {
        BridgeRequest request = BridgeRequest.Create(BridgeOperation.SetFlying, optionSubsystem);
        if (enabled)
            request.Flags |= BridgeRequestFlags.EnableFlying;
        return Send(request, allowError: false);
    }

    public BridgeResponse RestoreOriginalFlying(ulong optionSubsystem) =>
        Send(BridgeRequest.Create(BridgeOperation.RestoreOriginalFlying, optionSubsystem), allowError: false);

    public BridgeResponse QuerySelectedPal(ulong optionSubsystem) =>
        Send(BridgeRequest.Create(BridgeOperation.QuerySelectedPal, optionSubsystem), allowError: true);

    public BridgeResponse ReviveSelectedPal(ulong optionSubsystem) =>
        Send(BridgeRequest.Create(BridgeOperation.ReviveSelectedPal, optionSubsystem), allowError: true);

    public BridgeResponse QueryExtendedMechanics(ulong optionSubsystem) =>
        Send(BridgeRequest.Create(BridgeOperation.QueryExtendedMechanics, optionSubsystem), allowError: false);

    public BridgeResponse SetFallDamageDisabled(ulong optionSubsystem, bool enabled)
    {
        BridgeRequest request = BridgeRequest.Create(BridgeOperation.SetFallDamageDisabled, optionSubsystem);
        if (enabled)
            request.Flags |= BridgeRequestFlags.EnableFallDamageDisabled;
        return Send(request, allowError: false);
    }

    public BridgeResponse SetAvailableStatusPoints(ulong optionSubsystem, int targetValue)
    {
        BridgeRequest request = BridgeRequest.Create(BridgeOperation.SetAvailableStatusPoints, optionSubsystem);
        request.PrimaryValue = targetValue;
        return Send(request, allowError: false);
    }

    public BridgeResponse SetStatusPointLimitRemoved(ulong optionSubsystem, bool enabled)
    {
        BridgeRequest request = BridgeRequest.Create(BridgeOperation.SetStatusPointLimitRemoved, optionSubsystem);
        if (enabled)
            request.Flags |= BridgeRequestFlags.EnableStatusPointLimitRemoved;
        return Send(request, allowError: false);
    }

    public BridgeResponse SetTechnologyPoints(ulong optionSubsystem, int? technologyPoints, int? bossTechnologyPoints)
    {
        if (!technologyPoints.HasValue && !bossTechnologyPoints.HasValue)
            throw new ArgumentException("至少需要提供一种科技点目标值。");
        BridgeRequest request = BridgeRequest.Create(BridgeOperation.SetTechnologyPoints, optionSubsystem);
        if (technologyPoints.HasValue)
        {
            request.Flags |= BridgeRequestFlags.ApplyTechnologyPoints;
            request.PrimaryValue = technologyPoints.Value;
        }
        if (bossTechnologyPoints.HasValue)
        {
            request.Flags |= BridgeRequestFlags.ApplyBossTechnologyPoints;
            request.SecondaryValue = bossTechnologyPoints.Value;
        }
        return Send(request, allowError: false);
    }

    public BridgeResponse SetCaptureAlways(ulong optionSubsystem, bool enabled)
    {
        BridgeRequest request = BridgeRequest.Create(BridgeOperation.SetCaptureAlways, optionSubsystem);
        if (enabled)
            request.Flags |= BridgeRequestFlags.EnableCaptureAlways;
        return Send(request, allowError: false);
    }

    public BridgeResponse RestoreExtendedMechanics(ulong optionSubsystem) =>
        Send(BridgeRequest.Create(BridgeOperation.RestoreExtendedMechanics, optionSubsystem), allowError: false);

    public BridgeResponse SetGlobalTimeDilation(ulong optionSubsystem, float target)
    {
        BridgeRequest request = BridgeRequest.Create(BridgeOperation.SetGlobalTimeDilation, optionSubsystem);
        request.TimeDilation = target;
        return Send(request, allowError: false);
    }

    public BridgeResponse RestoreGlobalTimeDilation(ulong optionSubsystem) =>
        Send(BridgeRequest.Create(BridgeOperation.RestoreGlobalTimeDilation, optionSubsystem), allowError: false);

    public BridgeResponse Send(BridgeRequest request, bool allowError)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            byte[] requestBytes = StructureToBytes(request);
            _pipe.Write(requestBytes, 0, requestBytes.Length);
            _pipe.Flush();
            byte[] responseBytes = new byte[Marshal.SizeOf<BridgeResponse>()];
            ReadExactly(_pipe, responseBytes);
            BridgeResponse response = BytesToStructure<BridgeResponse>(responseBytes);
            if (response.Magic != TargetProfile.BridgeProtocolMagic ||
                response.Version != TargetProfile.BridgeProtocolVersion ||
                response.Size != responseBytes.Length ||
                response.Operation != request.Operation)
            {
                throw new InvalidDataException("桥响应协议头不匹配。");
            }
            if (!allowError && response.Status != BridgeStatus.Ok)
                throw new BridgeCommandException(response);
            return response;
        }
    }

    public void ShutdownAndUnload()
    {
        if (_disposed)
            return;
        try
        {
            Send(BridgeRequest.Create(BridgeOperation.Shutdown), allowError: true);
        }
        finally
        {
            _disposed = true;
            _pipe.Dispose();
        }

        using Process process = Process.GetProcessById(ProcessId);
        ProcessModule? module = FindBridgeModule(process);
        if (module is null)
            return;
        Thread.Sleep(100);
        EjectLibrary(process, module.BaseAddress);

        for (int attempt = 0; attempt < 40; attempt++)
        {
            Thread.Sleep(50);
            process.Refresh();
            if (FindBridgeModule(process) is null)
                return;
        }
        throw new IOException("桥已解除 ProcessEvent 钩子，但 DLL 未在时限内从目标进程卸载。");
    }

    public static string DescribeStatus(BridgeStatus status, uint detail = 0) => status switch
    {
        BridgeStatus.Ok => "成功",
        BridgeStatus.BadRequest => "桥拒绝了无效参数。",
        BridgeStatus.InvalidBuild => "活动对象或固定构建指纹不匹配。",
        BridgeStatus.MultiplayerBlocked => "实时世界已进入多人或 PvP，桥拒绝修改。",
        BridgeStatus.WorldUnavailable => "GWorld 当前不可用。",
        BridgeStatus.PlayerUnavailable => "未找到已附身的本地玩家角色。",
        BridgeStatus.MovementUnavailable => "未找到 Pal 角色移动组件。",
        BridgeStatus.ReflectionMismatch => "所需 UClass/UFunction 反射关系不匹配。",
        BridgeStatus.OtomoHolderUnavailable => "未找到本地玩家的队伍帕鲁 Holder。",
        BridgeStatus.SelectedSlotUnavailable => "当前没有有效的队伍帕鲁选中槽位。",
        BridgeStatus.SelectedHandleUnavailable => "当前选中槽位没有有效帕鲁 Handle。",
        BridgeStatus.SelectedParameterUnavailable => "当前选中帕鲁的参数对象尚未就绪。",
        BridgeStatus.SelectedPalNotDead => "当前选中的队伍帕鲁没有死亡，不需要复活。",
        BridgeStatus.ReviveDidNotComplete => "已调用恢复链，但死亡状态回读仍为 true。",
        BridgeStatus.GameThreadTimeout => "等待游戏线程执行反射命令超时。",
        BridgeStatus.InternalException => $"桥内捕获到结构化异常 0x{detail:X8}。",
        BridgeStatus.DebugSettingUnavailable => "当前世界没有可用的 PalDebugSetting 对象。",
        BridgeStatus.GameSettingUnavailable => "当前世界没有可用的 PalGameSetting 对象。",
        BridgeStatus.LocalPlayerParameterUnavailable => "当前玩家参数对象尚未就绪。",
        BridgeStatus.TechnologyDataUnavailable => "当前玩家科技数据对象尚未就绪。",
        BridgeStatus.CheatManagerUnavailable => "SDK 中存在所需命令，但本局没有可用的 PalCheatManager 实例。",
        BridgeStatus.ValueOutOfRange => "目标值超出当前字段的可表示范围。",
        BridgeStatus.WriteVerificationFailed => "命令已调用，但目标值回读未达到预期；请立即执行恢复。",
        BridgeStatus.CaptureFunctionUnavailable => "捕获结果 UFunction 未通过当前构建的反射校验，无法启用必中拦截。",
        BridgeStatus.WorldSettingsUnavailable => "当前世界没有可用的 AWorldSettings 实例。",
        BridgeStatus.TimeDilationUnavailable => "全局时间倍率或其引擎范围未通过反射回读校验。",
        _ => $"未知桥状态 {(int)status}。",
    };

    private static void ValidateTargetProcess(Process process)
    {
        if (process.HasExited || !process.ProcessName.Equals(TargetProfile.ProcessName, StringComparison.Ordinal))
            throw new InvalidOperationException("桥只允许加载到固定 Palworld 测试进程。");
        string path = process.MainModule?.FileName ?? string.Empty;
        if (!string.Equals(Path.GetFileName(path), TargetProfile.ExpectedExecutableFileName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("桥目标进程可执行文件名不匹配。");
        using FileStream stream = File.OpenRead(path);
        string hash = Convert.ToHexString(SHA256.HashData(stream));
        if (!hash.Equals(TargetProfile.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("桥目标进程 SHA-256 不匹配。");
    }

    private static ProcessModule? FindBridgeModule(Process process)
    {
        process.Refresh();
        return process.Modules.Cast<ProcessModule>()
            .FirstOrDefault(module => module.ModuleName.Equals(TargetProfile.BridgeFileName, StringComparison.OrdinalIgnoreCase));
    }

    private static void InjectLibrary(Process process, string dllPath)
    {
        ProcessAccess access = ProcessAccess.CreateThread | ProcessAccess.QueryInformation |
                               ProcessAccess.VmOperation | ProcessAccess.VmWrite | ProcessAccess.VmRead;
        using SafeProcessHandle handle = NativeMethods.OpenProcess(access, false, process.Id);
        if (handle.IsInvalid)
            throw NativeMethods.LastError("OpenProcess(load bridge)");

        byte[] pathBytes = Encoding.Unicode.GetBytes(dllPath + '\0');
        nint remoteBuffer = NativeMethods.VirtualAllocEx(handle, 0, (nuint)pathBytes.Length, MemCommit | MemReserve, PageReadWrite);
        if (remoteBuffer == 0)
            throw NativeMethods.LastError("VirtualAllocEx(bridge path)");
        nint thread = 0;
        try
        {
            if (!NativeMethods.WriteProcessMemory(handle, remoteBuffer, pathBytes, (nuint)pathBytes.Length, out nuint written) || written != (nuint)pathBytes.Length)
                throw NativeMethods.LastError("WriteProcessMemory(bridge path)");
            nint remoteLoadLibrary = ResolveRemoteKernel32Procedure(process, "LoadLibraryW");
            thread = NativeMethods.CreateRemoteThread(handle, 0, 0, remoteLoadLibrary, remoteBuffer, 0, out _);
            if (thread == 0)
                throw NativeMethods.LastError("CreateRemoteThread(LoadLibraryW)");
            if (NativeMethods.WaitForSingleObject(thread, 15_000) != WaitObject0 ||
                !NativeMethods.GetExitCodeThread(thread, out uint exitCode) || exitCode == 0)
            {
                throw new IOException("远程 LoadLibraryW 未成功完成。");
            }
        }
        finally
        {
            if (thread != 0)
                NativeMethods.CloseHandle(thread);
            NativeMethods.VirtualFreeEx(handle, remoteBuffer, 0, MemRelease);
        }
    }

    private static void EjectLibrary(Process process, nint moduleAddress)
    {
        ProcessAccess access = ProcessAccess.CreateThread | ProcessAccess.QueryInformation | ProcessAccess.VmOperation;
        using SafeProcessHandle handle = NativeMethods.OpenProcess(access, false, process.Id);
        if (handle.IsInvalid)
            throw NativeMethods.LastError("OpenProcess(unload bridge)");
        nint remoteFreeLibrary = ResolveRemoteKernel32Procedure(process, "FreeLibrary");
        nint thread = NativeMethods.CreateRemoteThread(handle, 0, 0, remoteFreeLibrary, moduleAddress, 0, out _);
        if (thread == 0)
            throw NativeMethods.LastError("CreateRemoteThread(FreeLibrary)");
        try
        {
            if (NativeMethods.WaitForSingleObject(thread, 10_000) != WaitObject0 ||
                !NativeMethods.GetExitCodeThread(thread, out uint result) || result == 0)
            {
                throw new IOException("远程 FreeLibrary 未成功完成。");
            }
        }
        finally
        {
            NativeMethods.CloseHandle(thread);
        }
    }

    private static nint ResolveRemoteKernel32Procedure(Process process, string procedure)
    {
        nint localKernel32 = NativeMethods.GetModuleHandleW("kernel32.dll");
        nint localProcedure = NativeMethods.GetProcAddress(localKernel32, procedure);
        if (localKernel32 == 0 || localProcedure == 0)
            throw NativeMethods.LastError($"GetProcAddress({procedure})");
        long rva = localProcedure.ToInt64() - localKernel32.ToInt64();
        ProcessModule remoteKernel32 = process.Modules.Cast<ProcessModule>()
            .First(module => module.ModuleName.Equals("kernel32.dll", StringComparison.OrdinalIgnoreCase));
        return new nint(remoteKernel32.BaseAddress.ToInt64() + rva);
    }

    private static byte[] StructureToBytes<T>(T value) where T : struct
    {
        int size = Marshal.SizeOf<T>();
        byte[] bytes = new byte[size];
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(value, buffer, false);
            Marshal.Copy(buffer, bytes, 0, size);
            return bytes;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static T BytesToStructure<T>(byte[] bytes) where T : struct
    {
        nint buffer = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            return Marshal.PtrToStructure<T>(buffer);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void ReadExactly(Stream stream, byte[] buffer)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = stream.Read(buffer, offset, buffer.Length - offset);
            if (read == 0)
                throw new EndOfStreamException("桥管道在完整响应前关闭。");
            offset += read;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        try
        {
            ShutdownAndUnload();
        }
        catch
        {
            _disposed = true;
            _pipe.Dispose();
        }
    }
}
