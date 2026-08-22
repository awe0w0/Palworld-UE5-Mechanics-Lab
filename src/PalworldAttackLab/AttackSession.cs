using System.Diagnostics;
using System.Security.Cryptography;

namespace PalworldAttackLab;

internal sealed record ExtendedOriginalState(
    bool FallDamageDisabled,
    bool CaptureAlways,
    int StatusPointPerParameterLimit,
    int UnusedStatusPoints,
    int TechnologyPoints,
    int BossTechnologyPoints,
    float GlobalTimeDilation);

internal sealed record AttackSnapshot(
    int ProcessId,
    string ExecutablePath,
    string Sha256,
    ulong ModuleBase,
    uint ModuleSize,
    int GObjectCount,
    ulong TargetClassAddress,
    ulong TargetClassDefaultObjectAddress,
    ulong WorldAddress,
    int TargetClassSize,
    ReflectedObject ReflectedObject,
    PlayerRuntime Player,
    MechanicReflection MechanicReflection,
    float OriginalMultiplier,
    bool OriginalFlying,
    bool AttackModified,
    bool MovementModified,
    bool FlyingModified,
    bool ExtendedTemporaryModified,
    bool ProgressionModified,
    bool BridgeLoaded,
    BridgeResponse? LastBridgeResponse,
    BridgeResponse? LastExtendedResponse,
    ExtendedOriginalState? ExtendedOriginal)
{
    public bool IsModified => AttackModified || MovementModified || FlyingModified ||
                              ExtendedTemporaryModified || ProgressionModified;
}

internal sealed class AttackSession : IDisposable
{
    private readonly ProcessMemory _readMemory;
    private readonly UnrealReflectionScanner _scanner;
    private ReflectedObject _target;
    private PlayerRuntime _player;
    private readonly MechanicReflection _mechanicReflection;
    private readonly DateTime _processStartTimeUtc;
    private BridgeClient? _bridge;
    private BridgeResponse? _lastBridgeResponse;
    private BridgeResponse? _lastExtendedResponse;
    private ExtendedOriginalState? _extendedOriginal;
    private float _requestedJumpMultiplier = 1.0f;
    private float _requestedMoveMultiplier = 1.0f;

    private AttackSession(
        ProcessMemory readMemory,
        UnrealReflectionScanner scanner,
        ReflectedObject target,
        PlayerRuntime player,
        MechanicReflection mechanicReflection,
        int processId,
        DateTime processStartTimeUtc,
        string executablePath,
        string sha256,
        ulong moduleBase,
        uint moduleSize)
    {
        _readMemory = readMemory;
        _scanner = scanner;
        _target = target;
        _player = player;
        _mechanicReflection = mechanicReflection;
        ProcessId = processId;
        _processStartTimeUtc = processStartTimeUtc;
        ExecutablePath = executablePath;
        Sha256 = sha256;
        ModuleBase = moduleBase;
        ModuleSize = moduleSize;
        OriginalMultiplier = target.AttackMultiplier;
        OriginalFlying = player.IsFlying;
    }

    public int ProcessId { get; }
    public string ExecutablePath { get; }
    public string Sha256 { get; }
    public ulong ModuleBase { get; }
    public uint ModuleSize { get; }
    public float OriginalMultiplier { get; }
    public bool OriginalFlying { get; }
    public bool AttackModified { get; private set; }
    public bool MovementModified { get; private set; }
    public bool FlyingModified { get; private set; }
    public bool ExtendedTemporaryModified { get; private set; }
    public bool ProgressionModified { get; private set; }
    public bool IsModified => AttackModified || MovementModified || FlyingModified ||
                              ExtendedTemporaryModified || ProgressionModified;
    public bool BridgeLoaded => _bridge is not null;

    public static AttackSession Attach()
    {
        Process[] matches = Process.GetProcessesByName(TargetProfile.ProcessName);
        try
        {
            if (matches.Length != 1)
                throw new InvalidOperationException($"Expected exactly one {TargetProfile.ProcessName}.exe process, found {matches.Length}.");

            Process process = matches[0];
            string executablePath = process.MainModule?.FileName
                ?? throw new InvalidOperationException("Could not resolve the target executable path.");
            string normalizedActual = Path.GetFullPath(executablePath);
            if (!string.Equals(Path.GetFileName(normalizedActual), TargetProfile.ExpectedExecutableFileName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Target executable name mismatch. Refusing process: {normalizedActual}");

            string sha256;
            using (FileStream stream = File.OpenRead(normalizedActual))
                sha256 = Convert.ToHexString(SHA256.HashData(stream));
            if (!string.Equals(sha256, TargetProfile.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Target SHA-256 mismatch. Refusing build: {sha256}");

            int processId = process.Id;
            DateTime startTimeUtc = process.StartTime.ToUniversalTime();
            ulong moduleBase = unchecked((ulong)process.MainModule.BaseAddress.ToInt64());
            uint moduleSize = checked((uint)process.MainModule.ModuleMemorySize);

            ProcessMemory readMemory = ProcessMemory.OpenRead(processId);
            try
            {
                var scanner = new UnrealReflectionScanner(readMemory, moduleBase, moduleSize);
                ReflectedObject target = scanner.FindActiveOptionSubsystem();
                if (target.IsMultiplay || target.IsPvp)
                    throw new InvalidOperationException("Live reflected world settings indicate multiplayer or PvP; writes are disabled.");
                PlayerRuntime player = scanner.FindPlayerRuntime();
                MechanicReflection mechanicReflection = scanner.ValidateMechanicReflection();

                return new AttackSession(
                    readMemory,
                    scanner,
                    target,
                    player,
                    mechanicReflection,
                    processId,
                    startTimeUtc,
                    normalizedActual,
                    sha256,
                    moduleBase,
                    moduleSize);
            }
            catch
            {
                readMemory.Dispose();
                throw;
            }
        }
        finally
        {
            foreach (Process process in matches)
                process.Dispose();
        }
    }

    public AttackSnapshot Refresh()
    {
        EnsureSameProcess();
        _target = _scanner.Revalidate(_target);
        _player = _scanner.FindPlayerRuntime();
        if (_target.IsMultiplay || _target.IsPvp)
            throw new InvalidOperationException("Live reflected world settings changed to multiplayer/PvP; writes are disabled.");

        AttackModified = !SameFloat(_target.AttackMultiplier, OriginalMultiplier);
        return Snapshot();
    }

    public AttackSnapshot WriteMultiplier(float requestedValue)
    {
        ValidateMultiplier(requestedValue, nameof(requestedValue));

        Refresh();
        if (_target.IsMultiplay || _target.IsPvp)
            throw new InvalidOperationException("Multiplayer/PvP guard rejected the write.");

        ulong address = _target.Address + TargetProfile.AttackMultiplierObjectOffset;
        using (ProcessMemory writer = ProcessMemory.OpenTransientWrite(ProcessId))
            writer.WriteSingle(address, requestedValue);

        // From this point onward the write may have succeeded even if a later
        // read-back fails, so keep restoration enabled pessimistically.
        AttackModified = true;

        _target = _scanner.Revalidate(_target);
        if (!SameFloat(_target.AttackMultiplier, requestedValue))
            throw new IOException($"Write verification failed: requested {requestedValue:R}, read {_target.AttackMultiplier:R}.");

        AttackModified = !SameFloat(_target.AttackMultiplier, OriginalMultiplier);
        return Snapshot();
    }

    public AttackSnapshot ApplyMovementMultipliers(float? jumpMultiplier, float? moveMultiplier)
    {
        if (!jumpMultiplier.HasValue && !moveMultiplier.HasValue)
            throw new ArgumentException("At least one movement multiplier must be supplied.");
        if (jumpMultiplier.HasValue)
            ValidateMultiplier(jumpMultiplier.Value, nameof(jumpMultiplier));
        if (moveMultiplier.HasValue)
            ValidateMultiplier(moveMultiplier.Value, nameof(moveMultiplier));

        EnsureWritableState();
        BridgeClient bridge = EnsureBridge();
        // A lost response can occur after ProcessEvent has already executed.
        // Keep the restore path available until a verified response proves the
        // requested values are effectively neutral.
        MovementModified = true;
        BridgeResponse response = bridge.ApplyMovement(_target.Address, jumpMultiplier, moveMultiplier);
        ValidateBridgePlayer(response);
        _lastBridgeResponse = response;
        if (jumpMultiplier.HasValue)
            _requestedJumpMultiplier = jumpMultiplier.Value;
        if (moveMultiplier.HasValue)
            _requestedMoveMultiplier = moveMultiplier.Value;
        MovementModified = !SameFloat(_requestedJumpMultiplier, 1.0f) || !SameFloat(_requestedMoveMultiplier, 1.0f);
        return Refresh();
    }

    public AttackSnapshot SetFlying(bool enabled)
    {
        EnsureWritableState();
        BridgeClient bridge = EnsureBridge();
        FlyingModified = true;
        BridgeResponse response = bridge.SetFlying(_target.Address, enabled);
        ValidateBridgePlayer(response);
        _lastBridgeResponse = response;
        FlyingModified = enabled != OriginalFlying;

        // The single-player server RPC normally applies synchronously. Poll the
        // direct movement-mode byte briefly so the UI reports the authoritative state.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            _player = _scanner.FindPlayerRuntime();
            if (_player.IsFlying == enabled)
                break;
            Thread.Sleep(25);
        }
        if (_player.IsFlying != enabled)
            throw new IOException($"飞行命令已调用，但 MovementMode 未切换到预期状态（期望={enabled}，当前={_player.IsFlying}）。");
        return Refresh();
    }

    public BridgeResponse ProbeBridge()
    {
        EnsureWritableState();
        BridgeResponse response = EnsureBridge().Send(BridgeRequest.Create(BridgeOperation.Ping), allowError: false);
        ValidateBridgePlayer(response);
        _lastBridgeResponse = response;
        return response;
    }

    public BridgeResponse QuerySelectedPal()
    {
        EnsureWritableState();
        BridgeResponse response = EnsureBridge().QuerySelectedPal(_target.Address);
        _lastBridgeResponse = response;
        if (response.Status != BridgeStatus.Ok)
            throw new BridgeCommandException(response);
        ValidateBridgePlayer(response);
        return response;
    }

    public BridgeResponse ReviveSelectedPal()
    {
        EnsureWritableState();
        BridgeResponse response = EnsureBridge().ReviveSelectedPal(_target.Address);
        _lastBridgeResponse = response;
        if (response.Status != BridgeStatus.Ok)
            throw new BridgeCommandException(response);
        ValidateBridgePlayer(response);
        return response;
    }

    public BridgeResponse QueryExtendedMechanics()
    {
        EnsureWritableState();
        BridgeResponse response = EnsureBridge().QueryExtendedMechanics(_target.Address);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: true);
        return response;
    }

    public BridgeResponse SetFallDamageDisabled(bool enabled)
    {
        EnsureExtendedOriginal();
        RequireExtendedFeatures(BridgeAvailability.DebugSetting);
        ExtendedTemporaryModified = true;
        BridgeResponse response = EnsureBridge().SetFallDamageDisabled(_target.Address, enabled);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: false);
        return response;
    }

    public BridgeResponse SetAvailableStatusPoints(int targetValue)
    {
        if (targetValue < 0 || targetValue > TargetProfile.MaximumUnusedStatusPoints)
            throw new ArgumentOutOfRangeException(nameof(targetValue), $"可用属性点必须在 0 到 {TargetProfile.MaximumUnusedStatusPoints} 之间（底层字段为 uint16）。");
        EnsureExtendedOriginal();
        RequireExtendedFeatures(BridgeAvailability.LocalPlayerParameter | BridgeAvailability.ProgressionFunctions);
        ProgressionModified = true;
        BridgeResponse response = EnsureBridge().SetAvailableStatusPoints(_target.Address, targetValue);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: false);
        return response;
    }

    public BridgeResponse SetStatusPointLimitRemoved(bool enabled)
    {
        EnsureExtendedOriginal();
        RequireExtendedFeatures(BridgeAvailability.GameSetting);
        ExtendedTemporaryModified = true;
        BridgeResponse response = EnsureBridge().SetStatusPointLimitRemoved(_target.Address, enabled);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: false);
        return response;
    }

    public BridgeResponse SetTechnologyPoints(int? technologyPoints, int? bossTechnologyPoints)
    {
        if (!technologyPoints.HasValue && !bossTechnologyPoints.HasValue)
            throw new ArgumentException("至少需要提供一种科技点目标值。");
        if (technologyPoints is < 0)
            throw new ArgumentOutOfRangeException(nameof(technologyPoints), "科技点不能小于 0。");
        if (bossTechnologyPoints is < 0)
            throw new ArgumentOutOfRangeException(nameof(bossTechnologyPoints), "古代科技点不能小于 0。");

        EnsureExtendedOriginal();
        RequireExtendedFeatures(BridgeAvailability.TechnologyData | BridgeAvailability.ProgressionFunctions);
        ProgressionModified = true;
        BridgeResponse response = EnsureBridge().SetTechnologyPoints(_target.Address, technologyPoints, bossTechnologyPoints);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: false);
        return response;
    }

    public BridgeResponse SetCaptureAlways(bool enabled)
    {
        EnsureExtendedOriginal();
        RequireExtendedFeatures(BridgeAvailability.CaptureFunctions);
        ExtendedTemporaryModified = true;
        BridgeResponse response = EnsureBridge().SetCaptureAlways(_target.Address, enabled);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: false);
        return response;
    }

    public BridgeResponse SetGlobalTimeDilation(float target)
    {
        if (!float.IsFinite(target) || target <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(target), "全局 Tick / 游戏速度倍率必须是大于 0 的有限 float。");

        EnsureExtendedOriginal();
        RequireExtendedFeatures(BridgeAvailability.GlobalTimeDilation);
        BridgeResponse before = _lastExtendedResponse!.Value;
        if (target < before.MinGlobalTimeDilation || target > before.MaxGlobalTimeDilation)
        {
            throw new ArgumentOutOfRangeException(
                nameof(target),
                $"当前世界的引擎有效范围是 {before.MinGlobalTimeDilation:R} 到 {before.MaxGlobalTimeDilation:R}。");
        }

        ExtendedTemporaryModified = true;
        BridgeResponse response = EnsureBridge().SetGlobalTimeDilation(_target.Address, target);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: false);
        return response;
    }

    public BridgeResponse RestoreGlobalTimeDilation()
    {
        EnsureWritableState();
        BridgeResponse response = EnsureBridge().RestoreGlobalTimeDilation(_target.Address);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: false);
        return response;
    }

    public AttackSnapshot RestoreOriginal()
    {
        Refresh();
        ulong address = _target.Address + TargetProfile.AttackMultiplierObjectOffset;
        using (ProcessMemory writer = ProcessMemory.OpenTransientWrite(ProcessId))
            writer.WriteSingle(address, OriginalMultiplier);

        _target = _scanner.Revalidate(_target);
        if (!SameFloat(_target.AttackMultiplier, OriginalMultiplier))
            throw new IOException($"Restore verification failed: expected {OriginalMultiplier:R}, read {_target.AttackMultiplier:R}.");

        AttackModified = false;
        return Snapshot();
    }

    public AttackSnapshot RestoreAll()
    {
        var errors = new List<Exception>();
        try
        {
            if (ProgressionModified && _bridge is not null && _extendedOriginal is ExtendedOriginalState original)
            {
                BridgeResponse points = _bridge.SetAvailableStatusPoints(_target.Address, original.UnusedStatusPoints);
                ValidateBridgePlayer(points);
                UpdateExtendedState(points, captureOriginal: false);

                BridgeResponse technology = _bridge.SetTechnologyPoints(
                    _target.Address,
                    original.TechnologyPoints,
                    original.BossTechnologyPoints);
                ValidateBridgePlayer(technology);
                UpdateExtendedState(technology, captureOriginal: false);
                if (ProgressionModified)
                    throw new IOException("点数恢复后的回读值与本次连接原值不一致。");
            }
        }
        catch (Exception ex)
        {
            errors.Add(new IOException("恢复可用属性点 / 科技点失败。", ex));
        }

        try
        {
            if (ExtendedTemporaryModified && _bridge is not null)
            {
                BridgeResponse response = _bridge.RestoreExtendedMechanics(_target.Address);
                ValidateBridgePlayer(response);
                UpdateExtendedState(response, captureOriginal: false);
                if (ExtendedTemporaryModified)
                    throw new IOException("扩展机制恢复后的回读值与本次连接原值不一致。");
            }
        }
        catch (Exception ex)
        {
            errors.Add(new IOException("恢复摔落伤害 / 属性上限 / 捕获必中失败。", ex));
        }

        try
        {
            if (MovementModified && _bridge is not null)
            {
                BridgeResponse response = _bridge.RestoreMovement(_target.Address);
                _lastBridgeResponse = response;
                _requestedJumpMultiplier = 1.0f;
                _requestedMoveMultiplier = 1.0f;
                MovementModified = false;
            }
        }
        catch (Exception ex)
        {
            errors.Add(new IOException("恢复跳跃/移动倍率失败。", ex));
        }

        try
        {
            if (FlyingModified && _bridge is not null)
            {
                BridgeResponse response = _bridge.RestoreOriginalFlying(_target.Address);
                _lastBridgeResponse = response;
                FlyingModified = false;
            }
        }
        catch (Exception ex)
        {
            errors.Add(new IOException("恢复连接时飞行模式失败。", ex));
        }

        try
        {
            if (AttackModified)
                RestoreOriginal();
        }
        catch (Exception ex)
        {
            errors.Add(new IOException("恢复攻击倍率失败。", ex));
        }

        if (errors.Count > 0)
            throw new AggregateException("一个或多个恢复操作失败。", errors);
        return Refresh();
    }

    public void ShutdownBridge()
    {
        BridgeClient? bridge = _bridge;
        _bridge = null;
        if (bridge is null)
            return;
        bridge.ShutdownAndUnload();
    }

    private AttackSnapshot Snapshot() => new(
        ProcessId,
        ExecutablePath,
        Sha256,
        ModuleBase,
        ModuleSize,
        _scanner.ObjectCount,
        _scanner.TargetClassAddress,
        _scanner.TargetClassDefaultObjectAddress,
        _scanner.WorldAddress,
        _scanner.TargetClassSize,
        _target,
        _player,
        _mechanicReflection,
        OriginalMultiplier,
        OriginalFlying,
        AttackModified,
        MovementModified,
        FlyingModified,
        ExtendedTemporaryModified,
        ProgressionModified,
        BridgeLoaded,
        _lastBridgeResponse,
        _lastExtendedResponse,
        _extendedOriginal);

    private void EnsureWritableState()
    {
        Refresh();
        if (_target.IsMultiplay || _target.IsPvp)
            throw new InvalidOperationException("Multiplayer/PvP guard rejected the operation.");
        _scanner.ValidateMechanicReflection();
    }

    private BridgeClient EnsureBridge()
    {
        if (_bridge is not null)
            return _bridge;
        BridgeClient bridge = BridgeClient.LoadAndConnect(ProcessId);
        try
        {
            BridgeResponse ping = bridge.Send(BridgeRequest.Create(BridgeOperation.Ping), allowError: false);
            ValidateBridgePlayer(ping);
            _lastBridgeResponse = ping;
            _bridge = bridge;
            return bridge;
        }
        catch
        {
            bridge.Dispose();
            throw;
        }
    }

    private void EnsureExtendedOriginal()
    {
        EnsureWritableState();
        if (_extendedOriginal is not null)
            return;
        BridgeResponse response = EnsureBridge().QueryExtendedMechanics(_target.Address);
        ValidateBridgePlayer(response);
        UpdateExtendedState(response, captureOriginal: true);
    }

    private void UpdateExtendedState(BridgeResponse response, bool captureOriginal)
    {
        _lastBridgeResponse = response;
        _lastExtendedResponse = response;
        if (captureOriginal && _extendedOriginal is null)
        {
            if (!response.Has(BridgeAvailability.DebugSetting) ||
                !response.Has(BridgeAvailability.GameSetting) ||
                !response.Has(BridgeAvailability.LocalPlayerParameter) ||
                !response.Has(BridgeAvailability.TechnologyData) ||
                !response.Has(BridgeAvailability.GlobalTimeDilation))
            {
                return;
            }
            _extendedOriginal = new ExtendedOriginalState(
                response.IsFallDamageDisabled,
                response.IsCaptureAlways,
                response.StatusPointPerParameterLimit,
                response.UnusedStatusPoints,
                response.TechnologyPoints,
                response.BossTechnologyPoints,
                response.GlobalTimeDilation);
        }

        if (_extendedOriginal is not ExtendedOriginalState original)
            return;
        ExtendedTemporaryModified = response.IsFallDamageDisabled != original.FallDamageDisabled ||
                                    response.IsCaptureAlways != original.CaptureAlways ||
                                    response.StatusPointPerParameterLimit != original.StatusPointPerParameterLimit ||
                                    !SameFloat(response.GlobalTimeDilation, original.GlobalTimeDilation);
        ProgressionModified = response.UnusedStatusPoints != original.UnusedStatusPoints ||
                              response.TechnologyPoints != original.TechnologyPoints ||
                              response.BossTechnologyPoints != original.BossTechnologyPoints;
    }

    private void RequireExtendedFeatures(BridgeAvailability required)
    {
        if (_lastExtendedResponse is not BridgeResponse response || !response.Has(required))
            throw new InvalidOperationException($"当前世界缺少所需扩展对象或函数：{required}。");
    }

    private void ValidateBridgePlayer(BridgeResponse response)
    {
        if (response.World != _scanner.WorldAddress || response.PlayerController != _player.PlayerControllerAddress ||
            response.MovementComponent != _player.MovementComponentAddress)
        {
            throw new InvalidDataException("桥返回的 GWorld/本地玩家/移动组件与外部只读扫描结果不一致。");
        }
    }

    private void EnsureSameProcess()
    {
        using Process process = Process.GetProcessById(ProcessId);
        if (process.HasExited || process.StartTime.ToUniversalTime() != _processStartTimeUtc)
            throw new InvalidOperationException("The attached process exited or PID was reused.");

        string path = process.MainModule?.FileName ?? string.Empty;
        ulong moduleBase = unchecked((ulong)(process.MainModule?.BaseAddress.ToInt64() ?? 0));
        if (!string.Equals(Path.GetFullPath(path), ExecutablePath, StringComparison.OrdinalIgnoreCase) || moduleBase != ModuleBase)
            throw new InvalidOperationException("The attached process identity changed.");
    }

    private static void ValidateMultiplier(float value, string parameterName)
    {
        if (!float.IsFinite(value) || value <= 0.0f)
            throw new ArgumentOutOfRangeException(parameterName, "倍率必须是大于 0 的有限 float；程序不设置最大倍率上限。");
    }

    private static bool SameFloat(float left, float right) =>
        BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right);

    public void Dispose()
    {
        try
        {
            _bridge?.Dispose();
        }
        finally
        {
            _bridge = null;
            _readMemory.Dispose();
        }
    }
}
