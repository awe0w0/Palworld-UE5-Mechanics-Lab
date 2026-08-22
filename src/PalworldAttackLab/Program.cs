using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace PalworldAttackLab;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0)
        {
            AttachToParentConsole();
            return RunCommandLine(args);
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    private static int RunCommandLine(string[] args)
    {
        try
        {
            if (args.SequenceEqual(["--protocol-size"]))
            {
                WriteJson(new
                {
                    requestSize = Marshal.SizeOf<BridgeRequest>(),
                    responseSize = Marshal.SizeOf<BridgeResponse>(),
                    expectedRequestSize = 44,
                    expectedResponseSize = 200
                });
                return Marshal.SizeOf<BridgeRequest>() == 44 && Marshal.SizeOf<BridgeResponse>() == 200 ? 0 : 1;
            }

            if (args.SequenceEqual(["--probe"]))
            {
                using AttackSession session = AttackSession.Attach();
                WriteJson(ToReport(session.Refresh()));
                return 0;
            }

            if (args.SequenceEqual(["--verify-write-restore", "--single-player-test-confirmed"]))
                return VerifyAttackWriteRestore();

            if (args.SequenceEqual(["--probe-bridge", "--single-player-test-confirmed"]))
                return ProbeBridge();

            if (args.SequenceEqual(["--query-selected-pal", "--single-player-test-confirmed"]))
                return QuerySelectedPal();

            if (args.SequenceEqual(["--verify-movement-write-restore", "--single-player-test-confirmed"]))
                return VerifyMovementWriteRestore();

            if (args.SequenceEqual(["--verify-fly-toggle-restore", "--single-player-test-confirmed"]))
                return VerifyFlyToggleRestore();

            if (args.SequenceEqual(["--query-extended", "--single-player-test-confirmed"]))
                return QueryExtendedMechanics();

            if (args.SequenceEqual(["--verify-fall-toggle-restore", "--single-player-test-confirmed"]))
                return VerifyFallToggleRestore();

            if (args.SequenceEqual(["--verify-status-points-write-restore", "--single-player-test-confirmed"]))
                return VerifyStatusPointsWriteRestore();

            if (args.SequenceEqual(["--verify-status-limit-toggle-restore", "--single-player-test-confirmed"]))
                return VerifyStatusLimitToggleRestore();

            if (args.SequenceEqual(["--verify-technology-write-restore", "--single-player-test-confirmed"]))
                return VerifyTechnologyWriteRestore();

            if (args.SequenceEqual(["--verify-capture-toggle-restore", "--single-player-test-confirmed"]))
                return VerifyCaptureToggleRestore();

            if (args.SequenceEqual(["--verify-time-dilation-write-restore", "--single-player-test-confirmed"]))
                return VerifyTimeDilationWriteRestore();

            PrintUsage();
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ERROR: {ex.Message}");
            return 1;
        }
    }

    private static int VerifyAttackWriteRestore()
    {
        using AttackSession session = AttackSession.Attach();
        AttackSnapshot before = session.Refresh();
        float original = before.ReflectedObject.AttackMultiplier;
        float temporary = NextDistinctPositiveFinite(original);
        AttackSnapshot? written = null;
        try
        {
            written = session.WriteMultiplier(temporary);
        }
        finally
        {
            session.RestoreOriginal();
        }

        AttackSnapshot restored = session.Refresh();
        WriteJson(new
        {
            status = "write-read-restore-verified",
            limitPolicy = "positive finite float; no artificial maximum",
            address = $"0x{before.ReflectedObject.Address + TargetProfile.AttackMultiplierObjectOffset:X}",
            original,
            temporaryRequested = temporary,
            temporaryReadBack = written?.ReflectedObject.AttackMultiplier,
            restoredReadBack = restored.ReflectedObject.AttackMultiplier,
            isMultiplay = restored.ReflectedObject.IsMultiplay,
            isPvp = restored.ReflectedObject.IsPvp
        });
        return 0;
    }

    private static int ProbeBridge()
    {
        using AttackSession session = AttackSession.Attach();
        try
        {
            BridgeResponse response = session.ProbeBridge();
            WriteJson(new
            {
                status = "bridge-game-thread-ping-ok",
                protocolRequestSize = Marshal.SizeOf<BridgeRequest>(),
                protocolResponseSize = Marshal.SizeOf<BridgeResponse>(),
                response = ToBridgeReport(response)
            });
            return 0;
        }
        finally
        {
            session.ShutdownBridge();
        }
    }

    private static int QuerySelectedPal()
    {
        using AttackSession session = AttackSession.Attach();
        try
        {
            BridgeResponse response = session.QuerySelectedPal();
            WriteJson(new
            {
                status = "selected-party-pal-query-ok",
                selectedSlot = response.SelectedSlot,
                dead = response.Dead,
                holder = $"0x{response.OtomoHolder:X}",
                handle = $"0x{response.SelectedHandle:X}",
                parameter = $"0x{response.SelectedParameter:X}",
                actor = $"0x{response.SelectedActor:X}"
            });
            return 0;
        }
        finally
        {
            session.ShutdownBridge();
        }
    }

    private static int VerifyMovementWriteRestore()
    {
        using AttackSession session = AttackSession.Attach();
        BridgeResponse before = session.ProbeBridge();
        AttackSnapshot? applied = null;
        AttackSnapshot restored;
        try
        {
            applied = session.ApplyMovementMultipliers(1.01f, 1.01f);
        }
        finally
        {
            restored = session.RestoreAll();
        }

        BridgeResponse? appliedResponse = applied?.LastBridgeResponse;
        BridgeResponse? restoredResponse = restored.LastBridgeResponse;
        try
        {
            WriteJson(new
            {
                status = "movement-functions-write-read-restore-verified",
                before = ToBridgeReport(before),
                temporary = appliedResponse.HasValue ? ToBridgeReport(appliedResponse.Value) : null,
                restored = restoredResponse.HasValue ? ToBridgeReport(restoredResponse.Value) : null
            });
            return 0;
        }
        finally
        {
            session.ShutdownBridge();
        }
    }

    private static int VerifyFlyToggleRestore()
    {
        using AttackSession session = AttackSession.Attach();
        AttackSnapshot before = session.Refresh();
        bool temporaryState = !before.Player.IsFlying;
        AttackSnapshot? toggled = null;
        AttackSnapshot restored;
        try
        {
            toggled = session.SetFlying(temporaryState);
        }
        finally
        {
            restored = session.RestoreAll();
        }

        try
        {
            WriteJson(new
            {
                status = "fly-toggle-read-restore-verified",
                originalFlying = before.Player.IsFlying,
                temporaryRequested = temporaryState,
                temporaryReadBack = toggled?.Player.IsFlying,
                temporaryMovementMode = toggled?.Player.MovementMode,
                restoredFlying = restored.Player.IsFlying,
                restoredMovementMode = restored.Player.MovementMode
            });
            return 0;
        }
        finally
        {
            session.ShutdownBridge();
        }
    }

    private static int QueryExtendedMechanics()
    {
        using AttackSession session = AttackSession.Attach();
        try
        {
            BridgeResponse response = session.QueryExtendedMechanics();
            WriteJson(new
            {
                status = "extended-mechanics-query-ok",
                response = ToExtendedBridgeReport(response)
            });
            return 0;
        }
        finally
        {
            session.ShutdownBridge();
        }
    }

    private static int VerifyFallToggleRestore()
    {
        using AttackSession session = AttackSession.Attach();
        BridgeResponse before = session.QueryExtendedMechanics();
        BridgeResponse? temporary = null;
        BridgeResponse? restored = null;
        try
        {
            temporary = session.SetFallDamageDisabled(!before.IsFallDamageDisabled);
        }
        finally
        {
            session.RestoreAll();
            restored = session.QueryExtendedMechanics();
            session.ShutdownBridge();
        }
        WriteJson(new
        {
            status = "fall-damage-toggle-read-restore-verified",
            original = before.IsFallDamageDisabled,
            temporary = temporary?.IsFallDamageDisabled,
            restored = restored?.IsFallDamageDisabled
        });
        return 0;
    }

    private static int VerifyStatusPointsWriteRestore()
    {
        using AttackSession session = AttackSession.Attach();
        BridgeResponse before = session.QueryExtendedMechanics();
        int temporaryTarget = NextReversibleNonNegative(before.UnusedStatusPoints, TargetProfile.MaximumUnusedStatusPoints);
        BridgeResponse? temporary = null;
        BridgeResponse? restored = null;
        try
        {
            temporary = session.SetAvailableStatusPoints(temporaryTarget);
        }
        finally
        {
            session.RestoreAll();
            restored = session.QueryExtendedMechanics();
            session.ShutdownBridge();
        }
        WriteJson(new
        {
            status = "available-status-points-field-onrep-write-read-restore-verified",
            storageRange = $"0..{TargetProfile.MaximumUnusedStatusPoints} (uint16)",
            original = before.UnusedStatusPoints,
            temporaryRequested = temporaryTarget,
            temporaryReadBack = temporary?.UnusedStatusPoints,
            restoredReadBack = restored?.UnusedStatusPoints
        });
        return 0;
    }

    private static int VerifyStatusLimitToggleRestore()
    {
        using AttackSession session = AttackSession.Attach();
        BridgeResponse before = session.QueryExtendedMechanics();
        BridgeResponse? temporary = null;
        BridgeResponse? restored = null;
        try
        {
            temporary = session.SetStatusPointLimitRemoved(true);
        }
        finally
        {
            session.RestoreAll();
            restored = session.QueryExtendedMechanics();
            session.ShutdownBridge();
        }
        WriteJson(new
        {
            status = before.IsStatusPointLimitRemoved
                ? "status-point-limit-already-removed-and-restored"
                : "status-point-limit-remove-read-restore-verified",
            original = before.StatusPointPerParameterLimit,
            temporary = temporary?.StatusPointPerParameterLimit,
            technicalNoLimitValue = int.MaxValue,
            restored = restored?.StatusPointPerParameterLimit
        });
        return 0;
    }

    private static int VerifyTechnologyWriteRestore()
    {
        using AttackSession session = AttackSession.Attach();
        BridgeResponse before = session.QueryExtendedMechanics();
        int temporaryTechnology = NextReversibleNonNegative(before.TechnologyPoints, int.MaxValue);
        int temporaryBossTechnology = NextReversibleNonNegative(before.BossTechnologyPoints, int.MaxValue);
        BridgeResponse? temporary = null;
        BridgeResponse? restored = null;
        try
        {
            temporary = session.SetTechnologyPoints(temporaryTechnology, temporaryBossTechnology);
        }
        finally
        {
            session.RestoreAll();
            restored = session.QueryExtendedMechanics();
            session.ShutdownBridge();
        }
        WriteJson(new
        {
            status = "technology-points-fields-onrep-write-read-restore-verified",
            originalTechnology = before.TechnologyPoints,
            temporaryTechnologyRequested = temporaryTechnology,
            temporaryTechnologyReadBack = temporary?.TechnologyPoints,
            restoredTechnology = restored?.TechnologyPoints,
            originalAncientTechnology = before.BossTechnologyPoints,
            temporaryAncientTechnologyRequested = temporaryBossTechnology,
            temporaryAncientTechnologyReadBack = temporary?.BossTechnologyPoints,
            restoredAncientTechnology = restored?.BossTechnologyPoints
        });
        return 0;
    }

    private static int VerifyCaptureToggleRestore()
    {
        using AttackSession session = AttackSession.Attach();
        BridgeResponse before = session.QueryExtendedMechanics();
        BridgeResponse? temporary = null;
        BridgeResponse? restored = null;
        try
        {
            temporary = session.SetCaptureAlways(!before.IsCaptureAlways);
        }
        finally
        {
            session.RestoreAll();
            restored = session.QueryExtendedMechanics();
            session.ShutdownBridge();
        }
        WriteJson(new
        {
            status = "capture-success-functions-toggle-read-restore-verified",
            mechanismFunctionIndex = $"0x{TargetProfile.CaptureResultToAllFunctionIndex:X}",
            reflectedCheatFunctionIndex = $"0x{TargetProfile.CaptureSuccessAlwaysFunctionIndex:X}",
            original = before.IsCaptureAlways,
            temporary = temporary?.IsCaptureAlways,
            restored = restored?.IsCaptureAlways,
            overrideCount = restored?.CaptureOverrideCount,
            cheatFunctionsStubbed = before.Has(BridgeAvailability.CaptureCheatFunctionsStubbed)
        });
        return 0;
    }

    private static int VerifyTimeDilationWriteRestore()
    {
        using AttackSession session = AttackSession.Attach();
        BridgeResponse before = session.QueryExtendedMechanics();
        if (!before.Has(BridgeAvailability.GlobalTimeDilation))
            throw new InvalidOperationException("Global time dilation reflection is unavailable in the current world.");

        float temporaryTarget = NextReversibleTimeDilation(
            before.GlobalTimeDilation,
            before.MinGlobalTimeDilation,
            before.MaxGlobalTimeDilation);
        BridgeResponse? temporary = null;
        BridgeResponse? restored = null;
        try
        {
            temporary = session.SetGlobalTimeDilation(temporaryTarget);
        }
        finally
        {
            try
            {
                restored = session.RestoreGlobalTimeDilation();
            }
            finally
            {
                session.ShutdownBridge();
            }
        }

        WriteJson(new
        {
            status = "global-time-dilation-ufunction-write-read-restore-verified",
            getterFunctionIndex = $"0x{TargetProfile.GetGlobalTimeDilationFunctionIndex:X}",
            setterFunctionIndex = $"0x{TargetProfile.SetGlobalTimeDilationFunctionIndex:X}",
            worldSettingsFunctionIndex = $"0x{TargetProfile.GetWorldSettingsFunctionIndex:X}",
            engineRange = new { minimum = before.MinGlobalTimeDilation, maximum = before.MaxGlobalTimeDilation },
            original = before.GlobalTimeDilation,
            temporaryRequested = temporaryTarget,
            temporaryReadBack = temporary?.GlobalTimeDilation,
            restoredReadBack = restored?.GlobalTimeDilation
        });
        return 0;
    }

    private static object ToReport(AttackSnapshot snapshot) => new
    {
        status = "read-only-probe-ok",
        processId = snapshot.ProcessId,
        executablePath = snapshot.ExecutablePath,
        sha256 = snapshot.Sha256,
        engineVersion = TargetProfile.EngineVersion,
        steamBuildId = TargetProfile.SteamBuildId,
        moduleBase = $"0x{snapshot.ModuleBase:X}",
        gObjects = $"0x{snapshot.ModuleBase + TargetProfile.GObjectsRva:X}",
        gNames = $"0x{snapshot.ModuleBase + TargetProfile.GNamesRva:X}",
        appendString = $"0x{snapshot.ModuleBase + TargetProfile.AppendStringRva:X}",
        processEvent = $"0x{snapshot.ModuleBase + TargetProfile.ProcessEventRva:X}",
        processEventVtableIndex = $"0x{TargetProfile.ProcessEventVtableIndex:X}",
        gObjectCount = snapshot.GObjectCount,
        gWorld = $"0x{snapshot.WorldAddress:X}",
        reflectedObjectIndex = $"0x{snapshot.ReflectedObject.ObjectIndex:X}",
        reflectedObject = $"0x{snapshot.ReflectedObject.Address:X}",
        objectName = snapshot.ReflectedObject.ObjectName,
        outerChain = snapshot.ReflectedObject.OuterNames,
        attackAddress = $"0x{snapshot.ReflectedObject.Address + TargetProfile.AttackMultiplierObjectOffset:X}",
        attackMultiplier = snapshot.ReflectedObject.AttackMultiplier,
        cachedAttackMultiplier = snapshot.ReflectedObject.CachedAttackMultiplier,
        multiplierPolicy = "positive finite float; no artificial maximum",
        isMultiplay = snapshot.ReflectedObject.IsMultiplay,
        isPvp = snapshot.ReflectedObject.IsPvp,
        player = new
        {
            gameInstance = $"0x{snapshot.Player.GameInstanceAddress:X}",
            localPlayer = $"0x{snapshot.Player.LocalPlayerAddress:X}",
            controller = $"0x{snapshot.Player.PlayerControllerAddress:X}",
            character = $"0x{snapshot.Player.PlayerCharacterAddress:X}",
            movement = $"0x{snapshot.Player.MovementComponentAddress:X}",
            movementMode = snapshot.Player.MovementMode,
            isFlying = snapshot.Player.IsFlying,
            jumpZVelocity = snapshot.Player.JumpZVelocity,
            maxWalkSpeed = snapshot.Player.MaxWalkSpeed,
            maxSwimSpeed = snapshot.Player.MaxSwimSpeed,
            maxFlySpeed = snapshot.Player.MaxFlySpeed
        },
        reflectedMechanics = new
        {
            playerControllerClass = $"0x{snapshot.MechanicReflection.PalPlayerControllerClass:X}",
            characterClass = $"0x{snapshot.MechanicReflection.PalCharacterClass:X}",
            movementClass = $"0x{snapshot.MechanicReflection.PalCharacterMovementClass:X}",
            utilityClass = $"0x{snapshot.MechanicReflection.PalUtilityClass:X}",
            utilityCdo = $"0x{snapshot.MechanicReflection.PalUtilityDefaultObject:X}",
            gameplayStaticsClass = $"0x{snapshot.MechanicReflection.GameplayStaticsClass:X}",
            gameplayStaticsCdo = $"0x{snapshot.MechanicReflection.GameplayStaticsDefaultObject:X}",
            worldClass = $"0x{snapshot.MechanicReflection.WorldClass:X}",
            worldSettingsClass = $"0x{snapshot.MechanicReflection.WorldSettingsClass:X}",
            validatedFunctionCount = snapshot.MechanicReflection.FunctionObjects.Count,
            captureSuccessAlwaysNative = $"0x{snapshot.MechanicReflection.FunctionNativeAddresses[TargetProfile.CaptureSuccessAlwaysFunctionIndex]:X}",
            isCaptureSuccessAlwaysNative = $"0x{snapshot.MechanicReflection.FunctionNativeAddresses[TargetProfile.IsCaptureSuccessAlwaysFunctionIndex]:X}",
            challengeCaptureNative = $"0x{snapshot.MechanicReflection.FunctionNativeAddresses[TargetProfile.ChallengeCaptureFunctionIndex]:X}",
            challengeCaptureToServerNative = $"0x{snapshot.MechanicReflection.FunctionNativeAddresses[TargetProfile.ChallengeCaptureToServerFunctionIndex]:X}"
        }
    };

    private static object ToBridgeReport(BridgeResponse response) => new
    {
        status = response.Status.ToString(),
        world = $"0x{response.World:X}",
        controller = $"0x{response.PlayerController:X}",
        character = $"0x{response.PlayerCharacter:X}",
        movement = $"0x{response.MovementComponent:X}",
        movementMode = response.MovementMode,
        flying = response.Flying,
        jumpMultiplier = response.JumpMultiplier,
        walkMultiplier = response.WalkMultiplier,
        swimMultiplier = response.SwimMultiplier,
        jumpZVelocity = response.JumpZVelocity,
        maxWalkSpeed = response.MaxWalkSpeed,
        maxSwimSpeed = response.MaxSwimSpeed,
        maxFlySpeed = response.MaxFlySpeed
    };

    private static object ToExtendedBridgeReport(BridgeResponse response) => new
    {
        status = response.Status.ToString(),
        availability = response.Availability.ToString(),
        playerParameter = $"0x{response.PlayerParameter:X}",
        cheatManager = $"0x{response.CheatManager:X}",
        debugSetting = $"0x{response.DebugSetting:X}",
        gameSetting = $"0x{response.GameSetting:X}",
        technologyData = $"0x{response.TechnologyData:X}",
        fallDamageDisabled = response.IsFallDamageDisabled,
        unusedStatusPoints = response.UnusedStatusPoints,
        statusPointPerParameterLimit = response.StatusPointPerParameterLimit,
        statusPointLimitRemoved = response.IsStatusPointLimitRemoved,
        technologyPoints = response.TechnologyPoints,
        ancientTechnologyPoints = response.BossTechnologyPoints,
        captureAlways = response.IsCaptureAlways,
        captureFunctionsReflected = response.Has(BridgeAvailability.CaptureFunctions),
        liveCheatManager = response.Has(BridgeAvailability.CheatManager),
        captureCheatFunctionsStubbed = response.Has(BridgeAvailability.CaptureCheatFunctionsStubbed),
        captureCheatQueryRaw = response.CaptureCheatQueryResult != 0,
        captureOverrideCount = response.CaptureOverrideCount,
        globalTimeDilationAvailable = response.Has(BridgeAvailability.GlobalTimeDilation),
        globalTimeDilation = response.GlobalTimeDilation,
        minimumGlobalTimeDilation = response.MinGlobalTimeDilation,
        maximumGlobalTimeDilation = response.MaxGlobalTimeDilation
    };

    private static int NextReversibleNonNegative(int current, int maximum)
    {
        if (current < 0 || current > maximum)
            throw new InvalidDataException($"Current value {current} is outside 0..{maximum}.");
        return current < maximum ? current + 1 : current - 1;
    }

    private static float NextDistinctPositiveFinite(float original)
    {
        float candidate = original <= float.MaxValue / 1.01f ? original * 1.01f : original / 1.01f;
        if (float.IsFinite(candidate) && candidate > 0.0f &&
            BitConverter.SingleToInt32Bits(candidate) != BitConverter.SingleToInt32Bits(original))
        {
            return candidate;
        }

        int bits = BitConverter.SingleToInt32Bits(original);
        float adjacent = BitConverter.Int32BitsToSingle(bits + 1);
        if (!float.IsFinite(adjacent) || adjacent <= 0.0f)
            throw new InvalidOperationException("Could not choose a reversible positive finite test multiplier.");
        return adjacent;
    }

    private static float NextReversibleTimeDilation(float original, float minimum, float maximum)
    {
        if (!float.IsFinite(original) || !float.IsFinite(minimum) || !float.IsFinite(maximum) ||
            minimum <= 0.0f || minimum > original || original > maximum)
        {
            throw new InvalidDataException("Current global time dilation or engine range is invalid.");
        }

        float increased = original <= maximum / 1.01f ? original * 1.01f : float.NaN;
        if (float.IsFinite(increased) && increased <= maximum &&
            BitConverter.SingleToInt32Bits(increased) != BitConverter.SingleToInt32Bits(original))
        {
            return increased;
        }

        float decreased = original / 1.01f;
        if (float.IsFinite(decreased) && decreased >= minimum &&
            BitConverter.SingleToInt32Bits(decreased) != BitConverter.SingleToInt32Bits(original))
        {
            return decreased;
        }

        int bits = BitConverter.SingleToInt32Bits(original);
        float adjacentUp = BitConverter.Int32BitsToSingle(bits + 1);
        if (float.IsFinite(adjacentUp) && adjacentUp <= maximum)
            return adjacentUp;
        float adjacentDown = BitConverter.Int32BitsToSingle(bits - 1);
        if (float.IsFinite(adjacentDown) && adjacentDown >= minimum && adjacentDown > 0.0f)
            return adjacentDown;
        throw new InvalidOperationException("The current engine time-dilation range contains no distinct reversible test value.");
    }

    private static void WriteJson(object value) => Console.WriteLine(JsonSerializer.Serialize(value, JsonOptions));

    private static void PrintUsage()
    {
        Console.Error.WriteLine("Usage: PalworldAttackLab.exe --probe");
        Console.Error.WriteLine("       PalworldAttackLab.exe --protocol-size");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-write-restore --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --probe-bridge --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --query-selected-pal --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-movement-write-restore --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-fly-toggle-restore --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --query-extended --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-fall-toggle-restore --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-status-points-write-restore --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-status-limit-toggle-restore --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-technology-write-restore --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-capture-toggle-restore --single-player-test-confirmed");
        Console.Error.WriteLine("       PalworldAttackLab.exe --verify-time-dilation-write-restore --single-player-test-confirmed");
    }

    private static void AttachToParentConsole()
    {
        try
        {
            NativeMethods.AttachConsole(NativeMethods.AttachParentProcess);
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
        }
        catch
        {
            // Redirected Console streams remain usable when no parent console exists.
        }
    }
}
