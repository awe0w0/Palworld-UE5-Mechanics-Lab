using System.Buffers.Binary;

namespace PalworldAttackLab;

internal sealed record ReflectedObject(
    int ObjectIndex,
    ulong Address,
    ulong ClassAddress,
    string ObjectName,
    uint ObjectNameNumber,
    string ClassName,
    IReadOnlyList<string> OuterNames,
    float AttackMultiplier,
    float CachedAttackMultiplier,
    bool IsMultiplay,
    bool IsPvp);

internal sealed record PlayerRuntime(
    ulong GameInstanceAddress,
    ulong LocalPlayerAddress,
    ulong PlayerControllerAddress,
    ulong PlayerCharacterAddress,
    ulong MovementComponentAddress,
    byte MovementMode,
    float JumpZVelocity,
    float MaxWalkSpeed,
    float MaxSwimSpeed,
    float MaxFlySpeed)
{
    public bool IsFlying => MovementMode == TargetProfile.MovementModeFlying;
}

internal sealed record MechanicReflection(
    ulong PalPlayerControllerClass,
    ulong PalCharacterClass,
    ulong PalCharacterMovementClass,
    ulong PalUtilityClass,
    ulong PalUtilityDefaultObject,
    ulong GameplayStaticsClass,
    ulong GameplayStaticsDefaultObject,
    ulong WorldClass,
    ulong WorldSettingsClass,
    IReadOnlyDictionary<int, ulong> FunctionObjects,
    IReadOnlyDictionary<int, ulong> FunctionNativeAddresses);

internal sealed class UnrealReflectionScanner
{
    private readonly ProcessMemory _memory;
    private readonly ulong _moduleBase;
    private readonly ulong _moduleEnd;
    private readonly int _numElements;
    private readonly ulong[] _objectChunks;
    private readonly ulong _targetClassAddress;
    private readonly ulong _targetCdoAddress;
    private readonly ulong _worldAddress;
    private readonly int _targetClassComparisonIndex;

    public UnrealReflectionScanner(ProcessMemory memory, ulong moduleBase, uint moduleSize)
    {
        _memory = memory;
        _moduleBase = moduleBase;
        _moduleEnd = moduleBase + moduleSize;

        ulong objectArrayAddress = moduleBase + TargetProfile.GObjectsRva;
        ulong objectsPointer = memory.ReadUInt64(objectArrayAddress);
        _numElements = memory.ReadInt32(objectArrayAddress + 0x14);
        int numChunks = memory.ReadInt32(objectArrayAddress + 0x1C);

        if (objectsPointer < 0x10000 || _numElements <= 0 || _numElements > 5_000_000 || numChunks <= 0 || numChunks > 1024)
            throw new InvalidDataException("Live GObjects header failed sanity checks.");

        byte[] chunkBytes = memory.ReadBytes(objectsPointer, numChunks * sizeof(ulong));
        _objectChunks = new ulong[numChunks];
        for (int i = 0; i < numChunks; i++)
            _objectChunks[i] = BinaryPrimitives.ReadUInt64LittleEndian(chunkBytes.AsSpan(i * 8, 8));
        if (_objectChunks.Any(pointer => pointer < 0x10000))
            throw new InvalidDataException("Live GObjects contained an invalid object chunk pointer.");

        _targetClassAddress = GetObjectAddress(TargetProfile.TargetClassObjectIndex);
        _targetCdoAddress = GetObjectAddress(TargetProfile.TargetClassDefaultObjectIndex);
        _worldAddress = memory.ReadUInt64(moduleBase + TargetProfile.GWorldRva);
        ValidateClassFingerprint();
        ValidateWorldFingerprint();
        _targetClassComparisonIndex = memory.ReadInt32(_targetClassAddress + TargetProfile.UObjectNameOffset);
    }

    public int ObjectCount => _numElements;
    public ulong TargetClassAddress => _targetClassAddress;
    public ulong TargetClassDefaultObjectAddress => _targetCdoAddress;
    public ulong WorldAddress => _worldAddress;
    public int TargetClassSize => _memory.ReadInt32(_targetClassAddress + TargetProfile.UStructSizeOffset);

    public ReflectedObject FindActiveOptionSubsystem()
    {
        var visited = new HashSet<int>();
        foreach (int index in SeededIndices())
        {
            if (!visited.Add(index))
                continue;
            if (TryGetTarget(index, out ReflectedObject? target))
                return target!;
        }

        // Fallback for a changed load order: find any live object whose Class pointer is
        // the exact UClass validated through the class-default-object relationship.
        for (int chunkIndex = 0; chunkIndex < _objectChunks.Length; chunkIndex++)
        {
            int firstIndex = chunkIndex * TargetProfile.ElementsPerObjectChunk;
            int count = Math.Min(TargetProfile.ElementsPerObjectChunk, _numElements - firstIndex);
            if (count <= 0)
                break;

            byte[] items = _memory.ReadBytes(_objectChunks[chunkIndex], count * TargetProfile.UObjectItemSize);
            for (int inChunk = 0; inChunk < count; inChunk++)
            {
                int index = firstIndex + inChunk;
                if (visited.Contains(index))
                    continue;

                ulong objectAddress = BinaryPrimitives.ReadUInt64LittleEndian(
                    items.AsSpan(inChunk * TargetProfile.UObjectItemSize, sizeof(ulong)));
                if (objectAddress < 0x10000 || !_memory.TryReadUInt64(objectAddress + TargetProfile.UObjectClassOffset, out ulong classAddress))
                    continue;
                if (classAddress != _targetClassAddress)
                    continue;

                if (TryValidateTarget(index, objectAddress, out ReflectedObject? target))
                    return target!;
            }
        }

        throw new InvalidDataException("No active option-subsystem instance linked to the validated UClass and GWorld passed validation.");
    }

    public ReflectedObject Revalidate(ReflectedObject current)
    {
        ValidateClassFingerprint();
        ulong liveWorld = _memory.ReadUInt64(_moduleBase + TargetProfile.GWorldRva);
        if (liveWorld != _worldAddress)
            throw new InvalidDataException("GWorld changed; rescan before any write.");
        ValidateWorldFingerprint();

        if (!TryValidateTarget(current.ObjectIndex, current.Address, out ReflectedObject? target))
            throw new InvalidDataException("The reflected option-subsystem instance changed or no longer passes validation.");
        return target!;
    }

    public PlayerRuntime FindPlayerRuntime()
    {
        ValidateWorldFingerprint();

        ulong gameInstance = _memory.ReadUInt64(_worldAddress + TargetProfile.UWorldOwningGameInstanceOffset);
        ValidateLiveUObject(gameInstance, "OwningGameInstance");

        ulong localPlayersData = _memory.ReadUInt64(gameInstance + TargetProfile.UGameInstanceLocalPlayersOffset);
        int localPlayerCount = _memory.ReadInt32(gameInstance + TargetProfile.UGameInstanceLocalPlayersOffset + 0x8);
        int localPlayerCapacity = _memory.ReadInt32(gameInstance + TargetProfile.UGameInstanceLocalPlayersOffset + 0xC);
        if (localPlayersData < 0x10000 || localPlayerCount < 1 || localPlayerCount > 4 || localPlayerCapacity < localPlayerCount || localPlayerCapacity > 16)
            throw new InvalidDataException("UGameInstance.LocalPlayers failed validation.");

        ulong localPlayer = _memory.ReadUInt64(localPlayersData);
        ValidateLiveUObject(localPlayer, "LocalPlayer");

        ulong controller = _memory.ReadUInt64(localPlayer + TargetProfile.UPlayerPlayerControllerOffset);
        ulong controllerClass = ValidateLiveUObject(controller, "local PlayerController");
        ulong expectedControllerClass = GetObjectAddress(TargetProfile.PalPlayerControllerClassObjectIndex);
        if (!IsClassOrSubclass(controllerClass, expectedControllerClass))
            throw new InvalidDataException("Local PlayerController is not an APalPlayerController subclass.");

        ulong character = _memory.ReadUInt64(controller + TargetProfile.AControllerCharacterOffset);
        if (character < 0x10000)
            character = _memory.ReadUInt64(controller + TargetProfile.AControllerPawnOffset);
        ulong characterClass = ValidateLiveUObject(character, "local player character");
        ulong expectedCharacterClass = GetObjectAddress(TargetProfile.PalCharacterClassObjectIndex);
        if (!IsClassOrSubclass(characterClass, expectedCharacterClass))
            throw new InvalidDataException("Possessed character is not an APalCharacter subclass.");

        ulong movement = _memory.ReadUInt64(character + TargetProfile.ACharacterMovementComponentOffset);
        ulong movementClass = ValidateLiveUObject(movement, "PalCharacterMovementComponent");
        ulong expectedMovementClass = GetObjectAddress(TargetProfile.PalCharacterMovementClassObjectIndex);
        if (!IsClassOrSubclass(movementClass, expectedMovementClass))
            throw new InvalidDataException("Character movement object is not a UPalCharacterMovementComponent subclass.");

        byte mode = _memory.ReadBytes(movement + TargetProfile.CharacterMovementModeOffset, 1)[0];
        float jump = _memory.ReadSingle(movement + TargetProfile.CharacterMovementJumpZVelocityOffset);
        float walk = _memory.ReadSingle(movement + TargetProfile.CharacterMovementMaxWalkSpeedOffset);
        float swim = _memory.ReadSingle(movement + TargetProfile.CharacterMovementMaxSwimSpeedOffset);
        float fly = _memory.ReadSingle(movement + TargetProfile.CharacterMovementMaxFlySpeedOffset);
        if (mode > 7 || !IsPositiveFinite(jump) || !IsPositiveFinite(walk) || !IsPositiveFinite(swim) || !IsPositiveFinite(fly))
            throw new InvalidDataException("Local movement component values failed validation.");

        return new PlayerRuntime(gameInstance, localPlayer, controller, character, movement, mode, jump, walk, swim, fly);
    }

    public MechanicReflection ValidateMechanicReflection()
    {
        ulong playerControllerClass = ValidateClassObject(TargetProfile.PalPlayerControllerClassObjectIndex, "PalPlayerController");
        ulong captureJudgeClass = ValidateClassObject(TargetProfile.PalCaptureJudgeObjectClassObjectIndex, "PalCaptureJudgeObject");
        ulong characterClass = ValidateClassObject(TargetProfile.PalCharacterClassObjectIndex, "PalCharacter");
        ulong movementClass = ValidateClassObject(TargetProfile.PalCharacterMovementClassObjectIndex, "PalCharacterMovementComponent");
        ulong characterParameterClass = ValidateClassObject(TargetProfile.PalCharacterParameterComponentClassObjectIndex, "PalCharacterParameterComponent");
        ulong cheatManagerClass = ValidateClassObject(TargetProfile.PalCheatManagerClassObjectIndex, "PalCheatManager");
        ulong debugSettingClass = ValidateClassObject(TargetProfile.PalDebugSettingClassObjectIndex, "PalDebugSetting");
        ulong debugSettingDefaultObject = GetObjectAddress(TargetProfile.PalDebugSettingDefaultObjectIndex);
        ValidateIndexedUObject(debugSettingDefaultObject, TargetProfile.PalDebugSettingDefaultObjectIndex, requireClassDefaultFlag: true);
        if (_memory.ReadUInt64(debugSettingClass + TargetProfile.UClassDefaultObjectOffset) != debugSettingDefaultObject ||
            _memory.ReadUInt64(debugSettingDefaultObject + TargetProfile.UObjectClassOffset) != debugSettingClass)
        {
            throw new InvalidDataException("PalDebugSetting UClass -> CDO fingerprint failed.");
        }
        _ = ValidateClassObject(TargetProfile.PalGameSettingClassObjectIndex, "PalGameSetting");
        ulong handleClass = ValidateClassObject(TargetProfile.PalIndividualCharacterHandleClassObjectIndex, "PalIndividualCharacterHandle");
        ulong parameterClass = ValidateClassObject(TargetProfile.PalIndividualCharacterParameterClassObjectIndex, "PalIndividualCharacterParameter");
        ulong holderClass = ValidateClassObject(TargetProfile.PalOtomoHolderClassObjectIndex, "PalOtomoHolderComponentBase");
        ulong technologyDataClass = ValidateClassObject(TargetProfile.PalTechnologyDataClassObjectIndex, "PalTechnologyData");
        ulong utilityClass = ValidateClassObject(TargetProfile.PalUtilityClassObjectIndex, "PalUtility");
        ulong utilityDefaultObject = GetObjectAddress(TargetProfile.PalUtilityDefaultObjectIndex);
        ValidateIndexedUObject(utilityDefaultObject, TargetProfile.PalUtilityDefaultObjectIndex, requireClassDefaultFlag: true);
        if (_memory.ReadUInt64(utilityClass + TargetProfile.UClassDefaultObjectOffset) != utilityDefaultObject ||
            _memory.ReadUInt64(utilityDefaultObject + TargetProfile.UObjectClassOffset) != utilityClass)
        {
            throw new InvalidDataException("PalUtility UClass -> CDO fingerprint failed.");
        }

        ulong gameplayStaticsClass = ValidateClassObject(TargetProfile.GameplayStaticsClassObjectIndex, "GameplayStatics");
        ulong gameplayStaticsDefaultObject = GetObjectAddress(TargetProfile.GameplayStaticsDefaultObjectIndex);
        ValidateIndexedUObject(gameplayStaticsDefaultObject, TargetProfile.GameplayStaticsDefaultObjectIndex, requireClassDefaultFlag: true);
        if (_memory.ReadUInt64(gameplayStaticsClass + TargetProfile.UClassDefaultObjectOffset) != gameplayStaticsDefaultObject ||
            _memory.ReadUInt64(gameplayStaticsDefaultObject + TargetProfile.UObjectClassOffset) != gameplayStaticsClass)
        {
            throw new InvalidDataException("GameplayStatics UClass -> CDO fingerprint failed.");
        }
        ulong worldClass = ValidateClassObject(TargetProfile.WorldClassObjectIndex, "World");
        ulong worldSettingsClass = ValidateClassObject(TargetProfile.WorldSettingsClassObjectIndex, "WorldSettings");
        ulong liveWorldClass = _memory.ReadUInt64(_worldAddress + TargetProfile.UObjectClassOffset);
        if (!IsClassOrSubclass(liveWorldClass, worldClass))
            throw new InvalidDataException("GWorld is not a UWorld subclass.");

        var functions = new Dictionary<int, ulong>();
        AddFunction(functions, TargetProfile.StartFlyToServerFunctionIndex, playerControllerClass);
        AddFunction(functions, TargetProfile.EndFlyToServerFunctionIndex, playerControllerClass);
        AddFunction(functions, TargetProfile.SetJumpMultiplierFunctionIndex, movementClass);
        AddFunction(functions, TargetProfile.SetWalkMultiplierFunctionIndex, movementClass);
        AddFunction(functions, TargetProfile.SetSwimMultiplierFunctionIndex, movementClass);
        AddFunction(functions, TargetProfile.GetJumpMultiplierFunctionIndex, movementClass);
        AddFunction(functions, TargetProfile.GetWalkMultiplierFunctionIndex, movementClass);
        AddFunction(functions, TargetProfile.GetSwimMultiplierFunctionIndex, movementClass);
        AddFunction(functions, TargetProfile.GetOtomoHolderComponentFunctionIndex, utilityClass);
        AddFunction(functions, TargetProfile.GetSelectedOtomoIdFunctionIndex, holderClass);
        AddFunction(functions, TargetProfile.GetOtomoIndividualHandleFunctionIndex, holderClass);
        AddFunction(functions, TargetProfile.IsDeadSelectedOtomoFunctionIndex, holderClass);
        AddFunction(functions, TargetProfile.TryGetIndividualActorFunctionIndex, handleClass);
        AddFunction(functions, TargetProfile.TryGetIndividualParameterFunctionIndex, handleClass);
        AddFunction(functions, TargetProfile.FullRecoveryHpFunctionIndex, parameterClass);
        AddFunction(functions, TargetProfile.IndividualParameterIsDeadFunctionIndex, parameterClass);
        AddFunction(functions, TargetProfile.GetCharacterParameterComponentFunctionIndex, characterClass);
        AddFunction(functions, TargetProfile.ReviveFromDyingFunctionIndex, characterParameterClass);
        AddFunction(functions, TargetProfile.GetIndividualParameterFunctionIndex, characterParameterClass);
        AddFunction(functions, TargetProfile.GetUnusedStatusPointFunctionIndex, parameterClass);
        AddFunction(functions, TargetProfile.OnRepSaveParameterFunctionIndex, parameterClass);
        AddFunction(functions, TargetProfile.GetGameSettingFunctionIndex, utilityClass);
        AddFunction(functions, TargetProfile.GetLocalTechnologyDataFunctionIndex, utilityClass);
        AddFunction(functions, TargetProfile.GetPalCheatManagerFunctionIndex, utilityClass);
        AddFunction(functions, TargetProfile.GetPalDebugSettingFunctionIndex, utilityClass);
        AddFunction(functions, TargetProfile.GetTechnologyPointsFunctionIndex, technologyDataClass);
        AddFunction(functions, TargetProfile.GetBossTechnologyPointsFunctionIndex, technologyDataClass);
        AddFunction(functions, TargetProfile.OnRepTechnologyPointFunctionIndex, technologyDataClass);
        AddFunction(functions, TargetProfile.OnRepBossTechnologyPointFunctionIndex, technologyDataClass);
        AddFunction(functions, TargetProfile.AddExStatusPointFunctionIndex, cheatManagerClass);
        AddFunction(functions, TargetProfile.AddTechnologyPointsFunctionIndex, cheatManagerClass);
        AddFunction(functions, TargetProfile.AddBossTechnologyPointsFunctionIndex, cheatManagerClass);
        AddFunction(functions, TargetProfile.CaptureSuccessAlwaysFunctionIndex, cheatManagerClass);
        AddFunction(functions, TargetProfile.IsCaptureSuccessAlwaysFunctionIndex, cheatManagerClass);
        AddFunction(functions, TargetProfile.ChallengeCaptureFunctionIndex, captureJudgeClass);
        AddFunction(functions, TargetProfile.ChallengeCaptureToServerFunctionIndex, captureJudgeClass);
        AddFunction(functions, TargetProfile.CaptureResultToAllFunctionIndex, captureJudgeClass);
        AddFunction(functions, TargetProfile.GetGlobalTimeDilationFunctionIndex, gameplayStaticsClass);
        AddFunction(functions, TargetProfile.SetGlobalTimeDilationFunctionIndex, gameplayStaticsClass);
        AddFunction(functions, TargetProfile.GetWorldSettingsFunctionIndex, worldClass);

        var nativeFunctions = functions.ToDictionary(
            pair => pair.Key,
            pair => _memory.ReadUInt64(pair.Value + TargetProfile.UFunctionNativeFunctionOffset));
        if (nativeFunctions.Values.Any(address => address < _moduleBase || address >= _moduleEnd))
            throw new InvalidDataException("A validated UFunction native entry point was outside the target module.");

        return new MechanicReflection(
            playerControllerClass,
            characterClass,
            movementClass,
            utilityClass,
            utilityDefaultObject,
            gameplayStaticsClass,
            gameplayStaticsDefaultObject,
            worldClass,
            worldSettingsClass,
            functions,
            nativeFunctions);
    }

    private IEnumerable<int> SeededIndices()
    {
        if (TargetProfile.SeedObjectIndex >= 0 && TargetProfile.SeedObjectIndex < _numElements)
            yield return TargetProfile.SeedObjectIndex;

        const int localRadius = 4096;
        for (int distance = 1; distance <= localRadius; distance++)
        {
            int below = TargetProfile.SeedObjectIndex - distance;
            int above = TargetProfile.SeedObjectIndex + distance;
            if (below >= 0)
                yield return below;
            if (above < _numElements)
                yield return above;
        }
    }

    private bool TryGetTarget(int index, out ReflectedObject? target)
    {
        target = null;
        ulong objectAddress = GetObjectAddress(index);
        if (objectAddress < 0x10000 || !_memory.TryReadUInt64(objectAddress + TargetProfile.UObjectClassOffset, out ulong classAddress))
            return false;
        if (classAddress != _targetClassAddress)
            return false;
        return TryValidateTarget(index, objectAddress, out target);
    }

    private bool TryValidateTarget(int index, ulong objectAddress, out ReflectedObject? target)
    {
        target = null;
        try
        {
            byte[] header = _memory.ReadBytes(objectAddress, 0x28);
            ulong vtable = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(0x00, 8));
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(TargetProfile.UObjectFlagsOffset, 4));
            int internalIndex = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(TargetProfile.UObjectIndexOffset, 4));
            ulong classAddress = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(TargetProfile.UObjectClassOffset, 8));
            int comparisonIndex = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(TargetProfile.UObjectNameOffset, 4));
            uint nameNumber = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(TargetProfile.UObjectNameOffset + 4, 4));

            if (vtable < _moduleBase || vtable >= _moduleEnd || internalIndex != index || classAddress != _targetClassAddress)
                return false;
            if ((flags & TargetProfile.ClassDefaultObjectFlag) != 0 || comparisonIndex != _targetClassComparisonIndex)
                return false;

            ulong outer = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(TargetProfile.UObjectOuterOffset, 8));
            if (!OuterChainContainsWorld(outer))
                return false;
            if (!SettingsLookPlausible(objectAddress))
                return false;

            float attack = _memory.ReadSingle(objectAddress + TargetProfile.AttackMultiplierObjectOffset);
            float cachedAttack = _memory.ReadSingle(objectAddress + TargetProfile.CachedAttackMultiplierObjectOffset);
            bool isMultiplay = _memory.ReadBoolean(objectAddress + TargetProfile.IsMultiplayObjectOffset);
            bool isPvp = _memory.ReadBoolean(objectAddress + TargetProfile.IsPvpObjectOffset);

            target = new ReflectedObject(
                index,
                objectAddress,
                classAddress,
                TargetProfile.TargetObjectName,
                nameNumber,
                TargetProfile.TargetObjectName,
                [$"{TargetProfile.RequiredOuterName}@0x{_worldAddress:X}"],
                attack,
                cachedAttack,
                isMultiplay,
                isPvp);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void ValidateClassFingerprint()
    {
        ValidateIndexedUObject(_targetClassAddress, TargetProfile.TargetClassObjectIndex, requireClassDefaultFlag: false);
        ValidateIndexedUObject(_targetCdoAddress, TargetProfile.TargetClassDefaultObjectIndex, requireClassDefaultFlag: true);

        int classSize = _memory.ReadInt32(_targetClassAddress + TargetProfile.UStructSizeOffset);
        ulong classDefaultObject = _memory.ReadUInt64(_targetClassAddress + TargetProfile.UClassDefaultObjectOffset);
        ulong cdoClass = _memory.ReadUInt64(_targetCdoAddress + TargetProfile.UObjectClassOffset);
        if (classSize != TargetProfile.TargetClassSize || classDefaultObject != _targetCdoAddress || cdoClass != _targetClassAddress)
            throw new InvalidDataException("Target UClass -> ClassDefaultObject fingerprint failed.");

        if (!SettingsLookPlausible(_targetCdoAddress))
            throw new InvalidDataException("Target class-default object's option layout failed validation.");
    }

    private void ValidateWorldFingerprint()
    {
        if (_worldAddress < 0x10000)
            throw new InvalidDataException("GWorld is null or invalid.");
        int worldIndex = _memory.ReadInt32(_worldAddress + TargetProfile.UObjectIndexOffset);
        if (worldIndex < 0 || worldIndex >= _numElements || GetObjectAddress(worldIndex) != _worldAddress)
            throw new InvalidDataException("GWorld did not resolve back to the same GObjects entry.");
        ValidateIndexedUObject(_worldAddress, worldIndex, requireClassDefaultFlag: false);
    }

    private void ValidateIndexedUObject(ulong address, int expectedIndex, bool requireClassDefaultFlag)
    {
        if (address < 0x10000 || GetObjectAddress(expectedIndex) != address)
            throw new InvalidDataException($"GObjects index 0x{expectedIndex:X} did not resolve to the expected object.");

        byte[] header = _memory.ReadBytes(address, 0x18);
        ulong vtable = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(0, 8));
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(TargetProfile.UObjectFlagsOffset, 4));
        int internalIndex = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(TargetProfile.UObjectIndexOffset, 4));
        if (vtable < _moduleBase || vtable >= _moduleEnd || internalIndex != expectedIndex)
            throw new InvalidDataException($"UObject header fingerprint failed at GObjects[0x{expectedIndex:X}].");
        bool isClassDefault = (flags & TargetProfile.ClassDefaultObjectFlag) != 0;
        if (isClassDefault != requireClassDefaultFlag)
            throw new InvalidDataException($"Unexpected class-default-object flag at GObjects[0x{expectedIndex:X}].");
    }

    private ulong ValidateClassObject(int objectIndex, string label)
    {
        ulong address = GetObjectAddress(objectIndex);
        ValidateIndexedUObject(address, objectIndex, requireClassDefaultFlag: false);
        int size = _memory.ReadInt32(address + TargetProfile.UStructSizeOffset);
        if (size < 0x28 || size > 0x100000)
            throw new InvalidDataException($"{label} class size failed validation.");
        return address;
    }

    private void AddFunction(Dictionary<int, ulong> functions, int functionIndex, ulong expectedOuterClass)
    {
        ulong address = GetObjectAddress(functionIndex);
        ValidateIndexedUObject(address, functionIndex, requireClassDefaultFlag: false);
        ulong outer = _memory.ReadUInt64(address + TargetProfile.UObjectOuterOffset);
        if (outer != expectedOuterClass)
            throw new InvalidDataException($"UFunction GObjects[0x{functionIndex:X}] owner class mismatch.");
        functions.Add(functionIndex, address);
    }

    private ulong ValidateLiveUObject(ulong address, string label)
    {
        if (address < 0x10000)
            throw new InvalidDataException($"{label} is null or invalid.");

        byte[] header = _memory.ReadBytes(address, 0x18);
        ulong vtable = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(0, 8));
        int internalIndex = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(TargetProfile.UObjectIndexOffset, 4));
        ulong classAddress = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(TargetProfile.UObjectClassOffset, 8));
        if (vtable < _moduleBase || vtable >= _moduleEnd || internalIndex < 0 || internalIndex >= _numElements ||
            GetObjectAddress(internalIndex) != address || classAddress < 0x10000)
        {
            throw new InvalidDataException($"{label} UObject fingerprint failed.");
        }
        return classAddress;
    }

    private bool IsClassOrSubclass(ulong candidateClass, ulong expectedBaseClass)
    {
        var seen = new HashSet<ulong>();
        for (int depth = 0; depth < 64 && candidateClass >= 0x10000 && seen.Add(candidateClass); depth++)
        {
            if (candidateClass == expectedBaseClass)
                return true;
            if (!_memory.TryReadUInt64(candidateClass + TargetProfile.UStructSuperStructOffset, out candidateClass))
                return false;
        }
        return false;
    }

    private bool OuterChainContainsWorld(ulong outer)
    {
        var seen = new HashSet<ulong>();
        for (int depth = 0; depth < 8 && outer >= 0x10000 && seen.Add(outer); depth++)
        {
            if (outer == _worldAddress)
                return true;
            if (!_memory.TryReadUInt64(outer + TargetProfile.UObjectOuterOffset, out outer))
                return false;
        }
        return false;
    }

    private bool SettingsLookPlausible(ulong objectAddress)
    {
        byte[] settings = _memory.ReadBytes(objectAddress + TargetProfile.OptionWorldSettingsOffset, 0x7C);
        int[] floatOffsets = [0x1C, 0x20, 0x24, 0x28, 0x2C, 0x30, 0x34, 0x3C,
                              0x40, 0x44, 0x48, 0x4C, 0x50, 0x54, 0x58, 0x5C, 0x60, 0x64,
                              0x68, 0x6C, 0x70, 0x74, 0x78];
        foreach (int offset in floatOffsets)
        {
            float value = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(settings.AsSpan(offset, 4)));
            if (!float.IsFinite(value) || value < 0.0f || value > 100_000.0f)
                return false;
        }

        float attack = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(settings.AsSpan(0x38, 4)));
        return IsPositiveFinite(attack);
    }

    private static bool IsPositiveFinite(float value) => float.IsFinite(value) && value > 0.0f;

    private ulong GetObjectAddress(int index)
    {
        if ((uint)index >= (uint)_numElements)
            return 0;
        int chunkIndex = index / TargetProfile.ElementsPerObjectChunk;
        int inChunk = index % TargetProfile.ElementsPerObjectChunk;
        if ((uint)chunkIndex >= (uint)_objectChunks.Length)
            return 0;
        return _memory.ReadUInt64(_objectChunks[chunkIndex] + (ulong)(inChunk * TargetProfile.UObjectItemSize));
    }
}
