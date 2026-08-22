#include "protocol.h"

#include <windows.h>
#include <tlhelp32.h>

#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <limits>

namespace
{
    using palbridge::Operation;
    using palbridge::Request;
    using palbridge::Response;
    using palbridge::Status;

    constexpr std::uintptr_t GObjectsRva = 0x094F8910;
    constexpr std::uintptr_t GWorldRva = 0x09667260;
    constexpr std::uintptr_t ProcessEventRva = 0x0364D960;
    constexpr std::uintptr_t CaptureSuccessAlwaysImplementationRva = 0x00B81380;
    constexpr std::uintptr_t IsCaptureSuccessAlwaysImplementationRva = 0x00B81520;
    constexpr std::size_t ProcessEventPatchSize = 19;

    constexpr int ElementsPerChunk = 0x10000;
    constexpr int UObjectItemSize = 0x18;
    constexpr int UObjectFlagsOffset = 0x08;
    constexpr int UObjectIndexOffset = 0x0C;
    constexpr int UObjectClassOffset = 0x10;
    constexpr int UObjectNameOffset = 0x18;
    constexpr int UObjectOuterOffset = 0x20;
    constexpr int UStructSuperOffset = 0x40;
    constexpr int UClassDefaultObjectOffset = 0x110;
    constexpr std::uint32_t ClassDefaultObjectFlag = 0x10;

    constexpr int OptionClassIndex = 0xD543;
    constexpr int IsMultiplayObjectOffset = 0x418;
    constexpr int IsPvpObjectOffset = 0x419;

    constexpr int PalCharacterClassIndex = 0x09BD;
    constexpr int PalCaptureJudgeClassIndex = 0x09BB;
    constexpr int PalMovementClassIndex = 0x09C9;
    constexpr int PalCharacterParameterClassIndex = 0x09CB;
    constexpr int PalCheatManagerClassIndex = 0x09D6;
    constexpr int PalDebugSettingClassIndex = 0x0A1D;
    constexpr int PalGameSettingClassIndex = 0x0AC9;
    constexpr int PalHandleClassIndex = 0x0AE1;
    constexpr int PalIndividualParameterClassIndex = 0x0B42;
    constexpr int PalPlayerControllerClassIndex = 0x0DCE;
    constexpr int PalOtomoHolderClassIndex = 0x0DB2;
    constexpr int PalTechnologyDataClassIndex = 0x0EFF;
    constexpr int PalUtilityClassIndex = 0x0FC7;
    constexpr int PalUtilityDefaultObjectIndex = 0xA11E;
    constexpr int PalDebugSettingDefaultObjectIndex = 0x9A7F;
    constexpr int GameplayStaticsClassIndex = 0x160E;
    constexpr int GameplayStaticsDefaultObjectIndex = 0x8CFD;
    constexpr int WorldClassIndex = 0x0633;
    constexpr int WorldSettingsClassIndex = 0x0597;

    constexpr int GetCharacterParameterComponentFunctionIndex = 0x23DC;
    constexpr int EndFlyFunctionIndex = 0x2690;
    constexpr int StartFlyFunctionIndex = 0x2781;
    constexpr int GetJumpMultiplierFunctionIndex = 0x2DAE;
    constexpr int GetSwimMultiplierFunctionIndex = 0x2DB5;
    constexpr int GetWalkMultiplierFunctionIndex = 0x2DB8;
    constexpr int SetJumpMultiplierFunctionIndex = 0x2E0F;
    constexpr int SetSwimMultiplierFunctionIndex = 0x2E20;
    constexpr int SetWalkMultiplierFunctionIndex = 0x2E26;
    constexpr int ReviveFromDyingFunctionIndex = 0x2E86;
    constexpr int GetIndividualParameterFunctionIndex = 0x2E3F;
    constexpr int TryGetIndividualActorFunctionIndex = 0x311A;
    constexpr int TryGetIndividualParameterFunctionIndex = 0x311B;
    constexpr int FullRecoveryHpFunctionIndex = 0x3134;
    constexpr int GetUnusedStatusPointFunctionIndex = 0x3193;
    constexpr int OnRepSaveParameterFunctionIndex = 0x31CF;
    constexpr int IndividualParameterIsDeadFunctionIndex = 0x31A5;
    constexpr int GetOtomoIndividualHandleFunctionIndex = 0x3678;
    constexpr int GetSelectedOtomoIdFunctionIndex = 0x367C;
    constexpr int IsDeadSelectedOtomoFunctionIndex = 0x368F;
    constexpr int GetBossTechnologyPointsFunctionIndex = 0x3BBE;
    constexpr int GetTechnologyPointsFunctionIndex = 0x3BC6;
    constexpr int OnRepBossTechnologyPointFunctionIndex = 0x3BD4;
    constexpr int OnRepTechnologyPointFunctionIndex = 0x3BD5;
    constexpr int GetGameSettingFunctionIndex = 0x3E7C;
    constexpr int GetLocalTechnologyDataFunctionIndex = 0x3EA3;
    constexpr int GetPalCheatManagerFunctionIndex = 0x3ED0;
    constexpr int GetPalDebugSettingFunctionIndex = 0x3ED1;
    constexpr int GetOtomoHolderComponentFunctionIndex = 0x3EC9;
    constexpr int AddBossTechnologyPointsFunctionIndex = 0x68A2;
    constexpr int AddExStatusPointFunctionIndex = 0x68A4;
    constexpr int AddTechnologyPointsFunctionIndex = 0x68B3;
    constexpr int CaptureSuccessAlwaysFunctionIndex = 0x68C8;
    constexpr int IsCaptureSuccessAlwaysFunctionIndex = 0x69A3;
    constexpr int CaptureResultToAllFunctionIndex = 0x6822;
    constexpr int GetGlobalTimeDilationFunctionIndex = 0x81B9;
    constexpr int SetGlobalTimeDilationFunctionIndex = 0x81F6;
    constexpr int GetWorldSettingsFunctionIndex = 0x877C;

    constexpr int DebugDisableFallDamageOffset = 0x17C;
    constexpr int GameSettingStatusPointLimitOffset = 0x1CCC;
    constexpr int IndividualParameterUnusedStatusPointOffset = 0x544;
    constexpr int TechnologyPointOffset = 0x150;
    constexpr int BossTechnologyPointOffset = 0x154;
    constexpr int WorldSettingsTimeDilationOffset = 0x3C8;
    constexpr int WorldSettingsMinGlobalTimeDilationOffset = 0x3D4;
    constexpr int WorldSettingsMaxGlobalTimeDilationOffset = 0x3D8;
    constexpr std::int32_t RemovedStatusPointLimit = (std::numeric_limits<std::int32_t>::max)();
    constexpr std::int32_t MaximumUnusedStatusPoints = (std::numeric_limits<std::uint16_t>::max)();

    constexpr int WorldOwningGameInstanceOffset = 0x1B8;
    constexpr int GameInstanceLocalPlayersOffset = 0x38;
    constexpr int PlayerControllerOffset = 0x30;
    constexpr int ControllerPawnOffset = 0x2D0;
    constexpr int ControllerCharacterOffset = 0x2E0;
    constexpr int CharacterMovementOffset = 0x320;
    constexpr int JumpZVelocityOffset = 0x17C;
    constexpr int MovementModeOffset = 0x1AC;
    constexpr int MaxWalkSpeedOffset = 0x1F8;
    constexpr int MaxSwimSpeedOffset = 0x200;
    constexpr int MaxFlySpeedOffset = 0x204;
    constexpr std::uint8_t FlyingMode = 5;

    using ProcessEventFn = void(__fastcall*)(void*, void*, void*);

    HMODULE g_module = nullptr;
    std::uintptr_t g_imageBase = 0;
    DWORD g_gameThreadId = 0;
    void* g_processEventTarget = nullptr;
    void* g_trampoline = nullptr;
    ProcessEventFn g_originalProcessEvent = nullptr;
    void* g_captureResultFunction = nullptr;
    std::uint8_t g_originalProcessEventBytes[ProcessEventPatchSize]{};
    std::atomic<bool> g_hookInstalled{ false };
    std::atomic<bool> g_workerStopping{ false };
    std::atomic<bool> g_captureGuaranteeEnabled{ false };
    std::atomic<std::uint32_t> g_captureOverrideCount{ 0 };

    // 0 = idle, 1 = pending, 2 = processing, 3 = complete.
    std::atomic<long> g_requestState{ 0 };
    HANDLE g_responseEvent = nullptr;
    Request g_request{};
    Response g_response{};
    thread_local bool g_executingBridgeCommand = false;

    bool g_movementTouched = false;
    bool g_flyingTouched = false;
    bool g_originalFlying = false;
    bool g_fallDamageTouched = false;
    bool g_originalFallDamageDisabled = false;
    bool g_captureTouched = false;
    bool g_originalCaptureAlways = false;
    bool g_statusPointLimitTouched = false;
    std::int32_t g_originalStatusPointLimit = 0;
    bool g_timeDilationTouched = false;
    float g_originalGlobalTimeDilation = 1.0f;
    std::uint64_t g_lastOptionSubsystem = 0;

    void __fastcall HookProcessEvent(void* object, void* function, void* parameters);

    struct PlayerPointers
    {
        void* World{};
        void* Controller{};
        void* Character{};
        void* Movement{};
    };

    struct SetMultiplierParams
    {
        std::uint64_t FlagName;
        float Value;
    };

    struct UtilityGetHolderParams
    {
        void* WorldContextObject;
        void* ReturnValue;
    };

    struct UtilityObjectParams
    {
        void* WorldContextObject;
        void* ReturnValue;
    };

    struct PointerReturnParams
    {
        void* ReturnValue;
    };

    struct IntReturnParams
    {
        std::int32_t ReturnValue;
    };

    struct BoolReturnParams
    {
        std::uint8_t ReturnValue;
    };

    struct ExtendedPointers
    {
        void* PlayerParameter{};
        void* CheatManager{};
        void* DebugSetting{};
        void* GameSetting{};
        void* TechnologyData{};
        void* WorldSettings{};
    };

    struct GetGlobalTimeDilationParams
    {
        void* WorldContextObject;
        float ReturnValue;
        std::uint32_t Padding;
    };

    struct SetGlobalTimeDilationParams
    {
        void* WorldContextObject;
        float TimeDilation;
        std::uint32_t Padding;
    };

    struct GetWorldSettingsParams
    {
        void* ReturnValue;
    };

    static_assert(sizeof(GetGlobalTimeDilationParams) == 16);
    static_assert(sizeof(SetGlobalTimeDilationParams) == 16);
    static_assert(sizeof(GetWorldSettingsParams) == 8);

    struct CaptureResultData
    {
        std::uint8_t IsSuccess;
        std::uint8_t Padding1[3];
        std::int32_t TestSuccessCount;
        std::uint8_t FailedCaptureType;
        std::uint8_t Padding9[3];
    };

    struct CaptureResultToAllParams
    {
        void* Character;
        CaptureResultData Result;
        std::uint32_t Padding14;
    };

    static_assert(sizeof(CaptureResultData) == 12);
    static_assert(sizeof(CaptureResultToAllParams) == 24);

    struct GetSelectedSlotParams
    {
        std::int32_t ReturnValue;
    };

    struct GetHandleParams
    {
        std::int32_t SlotIndex;
        std::uint32_t Padding;
        void* ReturnValue;
    };

    template<typename T>
    T Read(std::uintptr_t address)
    {
        return *reinterpret_cast<T*>(address);
    }

    void* GetObjectByIndex(int index)
    {
        if (index < 0)
            return nullptr;

        const auto objectArray = g_imageBase + GObjectsRva;
        const auto chunks = Read<std::uintptr_t>(objectArray);
        const auto numElements = Read<std::int32_t>(objectArray + 0x14);
        const auto numChunks = Read<std::int32_t>(objectArray + 0x1C);
        if (chunks < 0x10000 || index >= numElements || numElements <= 0 || numElements > 5'000'000 || numChunks <= 0 || numChunks > 1024)
            return nullptr;

        const int chunkIndex = index / ElementsPerChunk;
        const int inChunk = index % ElementsPerChunk;
        if (chunkIndex >= numChunks)
            return nullptr;
        const auto chunk = Read<std::uintptr_t>(chunks + static_cast<std::uintptr_t>(chunkIndex) * sizeof(std::uintptr_t));
        if (chunk < 0x10000)
            return nullptr;
        return Read<void*>(chunk + static_cast<std::uintptr_t>(inChunk) * UObjectItemSize);
    }

    bool ValidateIndexedObject(void* object, int expectedIndex, bool requireCdo = false)
    {
        if (object == nullptr || reinterpret_cast<std::uintptr_t>(object) < 0x10000 || GetObjectByIndex(expectedIndex) != object)
            return false;
        const auto address = reinterpret_cast<std::uintptr_t>(object);
        if (Read<std::int32_t>(address + UObjectIndexOffset) != expectedIndex)
            return false;
        const bool isCdo = (Read<std::uint32_t>(address + UObjectFlagsOffset) & ClassDefaultObjectFlag) != 0;
        return isCdo == requireCdo;
    }

    bool ValidateLiveObject(void* object)
    {
        if (object == nullptr || reinterpret_cast<std::uintptr_t>(object) < 0x10000)
            return false;
        const auto address = reinterpret_cast<std::uintptr_t>(object);
        const int index = Read<std::int32_t>(address + UObjectIndexOffset);
        return index >= 0 && GetObjectByIndex(index) == object && Read<void*>(address + UObjectClassOffset) != nullptr;
    }

    bool IsClassOrSubclass(void* candidate, void* expectedBase)
    {
        for (int depth = 0; depth < 64 && candidate != nullptr; ++depth)
        {
            if (candidate == expectedBase)
                return true;
            candidate = Read<void*>(reinterpret_cast<std::uintptr_t>(candidate) + UStructSuperOffset);
        }
        return false;
    }

    bool ValidateFunction(int index, void* expectedOuter, void*& function)
    {
        function = GetObjectByIndex(index);
        return ValidateIndexedObject(function, index) &&
               Read<void*>(reinterpret_cast<std::uintptr_t>(function) + UObjectOuterOffset) == expectedOuter;
    }

    bool ValidateOptionSubsystem(std::uint64_t optionAddress)
    {
        auto* option = reinterpret_cast<void*>(static_cast<std::uintptr_t>(optionAddress));
        auto* optionClass = GetObjectByIndex(OptionClassIndex);
        if (!ValidateLiveObject(option) || !ValidateIndexedObject(optionClass, OptionClassIndex) ||
            Read<void*>(reinterpret_cast<std::uintptr_t>(option) + UObjectClassOffset) != optionClass)
        {
            return false;
        }

        void* world = Read<void*>(g_imageBase + GWorldRva);
        void* outer = Read<void*>(reinterpret_cast<std::uintptr_t>(option) + UObjectOuterOffset);
        for (int depth = 0; depth < 8 && outer != nullptr; ++depth)
        {
            if (outer == world)
                return true;
            outer = Read<void*>(reinterpret_cast<std::uintptr_t>(outer) + UObjectOuterOffset);
        }
        return false;
    }

    bool IsSinglePlayer(std::uint64_t optionAddress)
    {
        if (!ValidateOptionSubsystem(optionAddress))
            return false;
        const auto option = static_cast<std::uintptr_t>(optionAddress);
        return Read<std::uint8_t>(option + IsMultiplayObjectOffset) == 0 &&
               Read<std::uint8_t>(option + IsPvpObjectOffset) == 0;
    }

    Status ResolvePlayer(PlayerPointers& player)
    {
        player.World = Read<void*>(g_imageBase + GWorldRva);
        if (!ValidateLiveObject(player.World))
            return Status::WorldUnavailable;

        void* gameInstance = Read<void*>(reinterpret_cast<std::uintptr_t>(player.World) + WorldOwningGameInstanceOffset);
        if (!ValidateLiveObject(gameInstance))
            return Status::PlayerUnavailable;
        const auto localPlayers = reinterpret_cast<std::uintptr_t>(gameInstance) + GameInstanceLocalPlayersOffset;
        void* localPlayersData = Read<void*>(localPlayers);
        const int count = Read<std::int32_t>(localPlayers + 0x8);
        if (localPlayersData == nullptr || count < 1 || count > 4)
            return Status::PlayerUnavailable;

        void* localPlayer = Read<void*>(reinterpret_cast<std::uintptr_t>(localPlayersData));
        if (!ValidateLiveObject(localPlayer))
            return Status::PlayerUnavailable;
        player.Controller = Read<void*>(reinterpret_cast<std::uintptr_t>(localPlayer) + PlayerControllerOffset);
        void* controllerBase = GetObjectByIndex(PalPlayerControllerClassIndex);
        if (!ValidateLiveObject(player.Controller) || !ValidateIndexedObject(controllerBase, PalPlayerControllerClassIndex) ||
            !IsClassOrSubclass(Read<void*>(reinterpret_cast<std::uintptr_t>(player.Controller) + UObjectClassOffset), controllerBase))
        {
            return Status::PlayerUnavailable;
        }

        player.Character = Read<void*>(reinterpret_cast<std::uintptr_t>(player.Controller) + ControllerCharacterOffset);
        if (player.Character == nullptr)
            player.Character = Read<void*>(reinterpret_cast<std::uintptr_t>(player.Controller) + ControllerPawnOffset);
        void* characterBase = GetObjectByIndex(PalCharacterClassIndex);
        if (!ValidateLiveObject(player.Character) || !ValidateIndexedObject(characterBase, PalCharacterClassIndex) ||
            !IsClassOrSubclass(Read<void*>(reinterpret_cast<std::uintptr_t>(player.Character) + UObjectClassOffset), characterBase))
        {
            return Status::PlayerUnavailable;
        }

        player.Movement = Read<void*>(reinterpret_cast<std::uintptr_t>(player.Character) + CharacterMovementOffset);
        void* movementBase = GetObjectByIndex(PalMovementClassIndex);
        if (!ValidateLiveObject(player.Movement) || !ValidateIndexedObject(movementBase, PalMovementClassIndex) ||
            !IsClassOrSubclass(Read<void*>(reinterpret_cast<std::uintptr_t>(player.Movement) + UObjectClassOffset), movementBase))
        {
            return Status::MovementUnavailable;
        }
        return Status::Ok;
    }

    void CallProcessEvent(void* object, void* function, void* parameters)
    {
        g_originalProcessEvent(object, function, parameters);
    }

    bool SameFloat(float left, float right)
    {
        std::uint32_t leftBits = 0;
        std::uint32_t rightBits = 0;
        std::memcpy(&leftBits, &left, sizeof(leftBits));
        std::memcpy(&rightBits, &right, sizeof(rightBits));
        return leftBits == rightBits;
    }

    bool QueryFloat(void* object, int functionIndex, void* expectedOwnerClass, float& value)
    {
        void* function = nullptr;
        if (!ValidateFunction(functionIndex, expectedOwnerClass, function))
            return false;
        value = 0.0f;
        CallProcessEvent(object, function, &value);
        return std::isfinite(value) && value > 0.0f;
    }

    bool SetMultiplier(void* movement, int functionIndex, float value)
    {
        void* movementClass = GetObjectByIndex(PalMovementClassIndex);
        void* function = nullptr;
        void* keyFunction = GetObjectByIndex(StartFlyFunctionIndex);
        if (!ValidateFunction(functionIndex, movementClass, function) || !ValidateIndexedObject(keyFunction, StartFlyFunctionIndex))
            return false;

        SetMultiplierParams params{};
        params.FlagName = Read<std::uint64_t>(reinterpret_cast<std::uintptr_t>(keyFunction) + UObjectNameOffset);
        params.Value = value;
        CallProcessEvent(movement, function, &params);
        return true;
    }

    bool FillMovementResponse(const PlayerPointers& player, Response& response)
    {
        auto* movementClass = GetObjectByIndex(PalMovementClassIndex);
        if (!QueryFloat(player.Movement, GetJumpMultiplierFunctionIndex, movementClass, response.JumpMultiplier) ||
            !QueryFloat(player.Movement, GetWalkMultiplierFunctionIndex, movementClass, response.WalkMultiplier) ||
            !QueryFloat(player.Movement, GetSwimMultiplierFunctionIndex, movementClass, response.SwimMultiplier))
        {
            response.Result = Status::ReflectionMismatch;
            return false;
        }

        const auto movement = reinterpret_cast<std::uintptr_t>(player.Movement);
        response.World = reinterpret_cast<std::uint64_t>(player.World);
        response.PlayerController = reinterpret_cast<std::uint64_t>(player.Controller);
        response.PlayerCharacter = reinterpret_cast<std::uint64_t>(player.Character);
        response.MovementComponent = reinterpret_cast<std::uint64_t>(player.Movement);
        response.MovementMode = Read<std::uint8_t>(movement + MovementModeOffset);
        response.IsFlying = response.MovementMode == FlyingMode ? 1 : 0;
        response.JumpZVelocity = Read<float>(movement + JumpZVelocityOffset);
        response.MaxWalkSpeed = Read<float>(movement + MaxWalkSpeedOffset);
        response.MaxSwimSpeed = Read<float>(movement + MaxSwimSpeedOffset);
        response.MaxFlySpeed = Read<float>(movement + MaxFlySpeedOffset);
        return true;
    }

    bool ValidateClassInstance(void* object, int classIndex)
    {
        void* expectedClass = GetObjectByIndex(classIndex);
        return ValidateLiveObject(object) && ValidateIndexedObject(expectedClass, classIndex) &&
               IsClassOrSubclass(Read<void*>(reinterpret_cast<std::uintptr_t>(object) + UObjectClassOffset), expectedClass);
    }

    bool ResolveUtilityObjects(void*& utilityClass, void*& utilityDefault)
    {
        utilityClass = GetObjectByIndex(PalUtilityClassIndex);
        utilityDefault = GetObjectByIndex(PalUtilityDefaultObjectIndex);
        return ValidateIndexedObject(utilityClass, PalUtilityClassIndex) &&
               ValidateIndexedObject(utilityDefault, PalUtilityDefaultObjectIndex, true) &&
               Read<void*>(reinterpret_cast<std::uintptr_t>(utilityClass) + UClassDefaultObjectOffset) == utilityDefault &&
               Read<void*>(reinterpret_cast<std::uintptr_t>(utilityDefault) + UObjectClassOffset) == utilityClass;
    }

    bool ResolveGameplayStaticsObjects(void*& gameplayStaticsClass, void*& gameplayStaticsDefault)
    {
        gameplayStaticsClass = GetObjectByIndex(GameplayStaticsClassIndex);
        gameplayStaticsDefault = GetObjectByIndex(GameplayStaticsDefaultObjectIndex);
        return ValidateIndexedObject(gameplayStaticsClass, GameplayStaticsClassIndex) &&
               ValidateIndexedObject(gameplayStaticsDefault, GameplayStaticsDefaultObjectIndex, true) &&
               Read<void*>(reinterpret_cast<std::uintptr_t>(gameplayStaticsClass) + UClassDefaultObjectOffset) == gameplayStaticsDefault &&
               Read<void*>(reinterpret_cast<std::uintptr_t>(gameplayStaticsDefault) + UObjectClassOffset) == gameplayStaticsClass;
    }

    Status FillGlobalTimeDilationResponse(const PlayerPointers& player, Response& response, ExtendedPointers& pointers)
    {
        if (!ValidateClassInstance(player.World, WorldClassIndex))
            return Status::WorldUnavailable;

        void* worldClass = GetObjectByIndex(WorldClassIndex);
        void* function = nullptr;
        if (!ValidateFunction(GetWorldSettingsFunctionIndex, worldClass, function))
            return Status::ReflectionMismatch;

        GetWorldSettingsParams worldSettingsParams{};
        CallProcessEvent(player.World, function, &worldSettingsParams);
        if (!ValidateClassInstance(worldSettingsParams.ReturnValue, WorldSettingsClassIndex))
            return Status::WorldSettingsUnavailable;

        void* gameplayStaticsClass = nullptr;
        void* gameplayStaticsDefault = nullptr;
        if (!ResolveGameplayStaticsObjects(gameplayStaticsClass, gameplayStaticsDefault) ||
            !ValidateFunction(GetGlobalTimeDilationFunctionIndex, gameplayStaticsClass, function))
        {
            return Status::ReflectionMismatch;
        }

        GetGlobalTimeDilationParams timeParams{ player.World, 0.0f, 0 };
        CallProcessEvent(gameplayStaticsDefault, function, &timeParams);

        const auto worldSettings = reinterpret_cast<std::uintptr_t>(worldSettingsParams.ReturnValue);
        const float directTimeDilation = Read<float>(worldSettings + WorldSettingsTimeDilationOffset);
        const float minimum = Read<float>(worldSettings + WorldSettingsMinGlobalTimeDilationOffset);
        const float maximum = Read<float>(worldSettings + WorldSettingsMaxGlobalTimeDilationOffset);
        if (!std::isfinite(timeParams.ReturnValue) || timeParams.ReturnValue <= 0.0f ||
            !std::isfinite(directTimeDilation) || directTimeDilation <= 0.0f ||
            !std::isfinite(minimum) || minimum <= 0.0f ||
            !std::isfinite(maximum) || maximum < minimum ||
            directTimeDilation < minimum || directTimeDilation > maximum ||
            !SameFloat(timeParams.ReturnValue, directTimeDilation))
        {
            return Status::TimeDilationUnavailable;
        }

        pointers.WorldSettings = worldSettingsParams.ReturnValue;
        response.GlobalTimeDilation = timeParams.ReturnValue;
        response.MinGlobalTimeDilation = minimum;
        response.MaxGlobalTimeDilation = maximum;
        response.Availability |= palbridge::GlobalTimeDilationAvailable;
        return Status::Ok;
    }

    bool ApplyGlobalTimeDilation(const PlayerPointers& player, float target)
    {
        void* gameplayStaticsClass = nullptr;
        void* gameplayStaticsDefault = nullptr;
        void* function = nullptr;
        if (!ResolveGameplayStaticsObjects(gameplayStaticsClass, gameplayStaticsDefault) ||
            !ValidateFunction(SetGlobalTimeDilationFunctionIndex, gameplayStaticsClass, function))
        {
            return false;
        }

        SetGlobalTimeDilationParams params{ player.World, target, 0 };
        CallProcessEvent(gameplayStaticsDefault, function, &params);
        return true;
    }

    bool ValidateExtendedReflection()
    {
        void* utilityClass = nullptr;
        void* utilityDefault = nullptr;
        void* gameplayStaticsClass = nullptr;
        void* gameplayStaticsDefault = nullptr;
        void* ignored = nullptr;
        void* characterClass = GetObjectByIndex(PalCharacterClassIndex);
        void* captureJudgeClass = GetObjectByIndex(PalCaptureJudgeClassIndex);
        void* componentClass = GetObjectByIndex(PalCharacterParameterClassIndex);
        void* parameterClass = GetObjectByIndex(PalIndividualParameterClassIndex);
        void* cheatClass = GetObjectByIndex(PalCheatManagerClassIndex);
        void* debugClass = GetObjectByIndex(PalDebugSettingClassIndex);
        void* debugDefault = GetObjectByIndex(PalDebugSettingDefaultObjectIndex);
        void* gameSettingClass = GetObjectByIndex(PalGameSettingClassIndex);
        void* technologyClass = GetObjectByIndex(PalTechnologyDataClassIndex);
        void* worldClass = GetObjectByIndex(WorldClassIndex);
        void* worldSettingsClass = GetObjectByIndex(WorldSettingsClassIndex);

        return ResolveUtilityObjects(utilityClass, utilityDefault) &&
               ResolveGameplayStaticsObjects(gameplayStaticsClass, gameplayStaticsDefault) &&
               ValidateIndexedObject(characterClass, PalCharacterClassIndex) &&
               ValidateIndexedObject(captureJudgeClass, PalCaptureJudgeClassIndex) &&
               ValidateIndexedObject(componentClass, PalCharacterParameterClassIndex) &&
               ValidateIndexedObject(parameterClass, PalIndividualParameterClassIndex) &&
               ValidateIndexedObject(cheatClass, PalCheatManagerClassIndex) &&
               ValidateIndexedObject(debugClass, PalDebugSettingClassIndex) &&
               ValidateIndexedObject(debugDefault, PalDebugSettingDefaultObjectIndex, true) &&
               Read<void*>(reinterpret_cast<std::uintptr_t>(debugClass) + UClassDefaultObjectOffset) == debugDefault &&
               Read<void*>(reinterpret_cast<std::uintptr_t>(debugDefault) + UObjectClassOffset) == debugClass &&
               ValidateIndexedObject(gameSettingClass, PalGameSettingClassIndex) &&
               ValidateIndexedObject(technologyClass, PalTechnologyDataClassIndex) &&
               ValidateIndexedObject(worldClass, WorldClassIndex) &&
               ValidateIndexedObject(worldSettingsClass, WorldSettingsClassIndex) &&
               ValidateFunction(GetCharacterParameterComponentFunctionIndex, characterClass, ignored) &&
               ValidateFunction(GetIndividualParameterFunctionIndex, componentClass, ignored) &&
               ValidateFunction(GetUnusedStatusPointFunctionIndex, parameterClass, ignored) &&
               ValidateFunction(OnRepSaveParameterFunctionIndex, parameterClass, ignored) &&
               ValidateFunction(GetGameSettingFunctionIndex, utilityClass, ignored) &&
               ValidateFunction(GetLocalTechnologyDataFunctionIndex, utilityClass, ignored) &&
               ValidateFunction(GetPalCheatManagerFunctionIndex, utilityClass, ignored) &&
               ValidateFunction(GetPalDebugSettingFunctionIndex, utilityClass, ignored) &&
               ValidateFunction(GetBossTechnologyPointsFunctionIndex, technologyClass, ignored) &&
               ValidateFunction(GetTechnologyPointsFunctionIndex, technologyClass, ignored) &&
               ValidateFunction(OnRepTechnologyPointFunctionIndex, technologyClass, ignored) &&
               ValidateFunction(OnRepBossTechnologyPointFunctionIndex, technologyClass, ignored) &&
               ValidateFunction(AddBossTechnologyPointsFunctionIndex, cheatClass, ignored) &&
               ValidateFunction(AddExStatusPointFunctionIndex, cheatClass, ignored) &&
               ValidateFunction(AddTechnologyPointsFunctionIndex, cheatClass, ignored) &&
               ValidateFunction(CaptureSuccessAlwaysFunctionIndex, cheatClass, ignored) &&
               ValidateFunction(IsCaptureSuccessAlwaysFunctionIndex, cheatClass, ignored) &&
               ValidateFunction(CaptureResultToAllFunctionIndex, captureJudgeClass, ignored) &&
               ValidateFunction(GetGlobalTimeDilationFunctionIndex, gameplayStaticsClass, ignored) &&
               ValidateFunction(SetGlobalTimeDilationFunctionIndex, gameplayStaticsClass, ignored) &&
               ValidateFunction(GetWorldSettingsFunctionIndex, worldClass, ignored);
    }

    bool CaptureCheatFunctionsAreStubs()
    {
        static constexpr std::uint8_t setStub[] = { 0xC2, 0x00, 0x00 };
        static constexpr std::uint8_t queryStub[] = { 0xB0, 0x01, 0xC3 };
        return std::memcmp(reinterpret_cast<void*>(g_imageBase + CaptureSuccessAlwaysImplementationRva), setStub, sizeof(setStub)) == 0 &&
               std::memcmp(reinterpret_cast<void*>(g_imageBase + IsCaptureSuccessAlwaysImplementationRva), queryStub, sizeof(queryStub)) == 0;
    }

    bool QueryInt(void* object, int functionIndex, void* expectedOwnerClass, std::int32_t& value)
    {
        void* function = nullptr;
        if (!ValidateFunction(functionIndex, expectedOwnerClass, function))
            return false;
        IntReturnParams params{};
        CallProcessEvent(object, function, &params);
        value = params.ReturnValue;
        return true;
    }

    bool QueryCaptureAlways(void* cheatManager, bool& value)
    {
        void* cheatClass = GetObjectByIndex(PalCheatManagerClassIndex);
        void* function = nullptr;
        if (!ValidateClassInstance(cheatManager, PalCheatManagerClassIndex) ||
            !ValidateFunction(IsCaptureSuccessAlwaysFunctionIndex, cheatClass, function))
        {
            return false;
        }
        BoolReturnParams params{};
        CallProcessEvent(cheatManager, function, &params);
        value = params.ReturnValue != 0;
        return true;
    }

    Status FillExtendedResponse(const PlayerPointers& player, Response& response, ExtendedPointers* resolved = nullptr)
    {
        if (!ValidateExtendedReflection())
            return Status::ReflectionMismatch;

        void* utilityClass = nullptr;
        void* utilityDefault = nullptr;
        if (!ResolveUtilityObjects(utilityClass, utilityDefault))
            return Status::ReflectionMismatch;

        ExtendedPointers pointers{};
        response.Availability = palbridge::ProgressionFunctionsAvailable;
        if (g_captureResultFunction != nullptr)
            response.Availability |= palbridge::CaptureFunctionsAvailable;
        if (CaptureCheatFunctionsAreStubs())
            response.Availability |= palbridge::CaptureCheatFunctionsStubbed;

        const Status timeStatus = FillGlobalTimeDilationResponse(player, response, pointers);
        if (timeStatus != Status::Ok)
            return timeStatus;

        void* function = nullptr;
        if (!ValidateFunction(GetPalDebugSettingFunctionIndex, utilityClass, function))
            return Status::ReflectionMismatch;
        PointerReturnParams debugParams{};
        CallProcessEvent(utilityDefault, function, &debugParams);
        if (!ValidateClassInstance(debugParams.ReturnValue, PalDebugSettingClassIndex))
        {
            void* debugClass = GetObjectByIndex(PalDebugSettingClassIndex);
            void* debugDefault = GetObjectByIndex(PalDebugSettingDefaultObjectIndex);
            if (ValidateIndexedObject(debugDefault, PalDebugSettingDefaultObjectIndex, true) &&
                Read<void*>(reinterpret_cast<std::uintptr_t>(debugClass) + UClassDefaultObjectOffset) == debugDefault &&
                Read<void*>(reinterpret_cast<std::uintptr_t>(debugDefault) + UObjectClassOffset) == debugClass)
            {
                debugParams.ReturnValue = debugDefault;
            }
        }
        if (ValidateClassInstance(debugParams.ReturnValue, PalDebugSettingClassIndex))
        {
            pointers.DebugSetting = debugParams.ReturnValue;
            response.DebugSetting = reinterpret_cast<std::uint64_t>(pointers.DebugSetting);
            response.Availability |= palbridge::DebugSettingAvailable;
            const auto debug = reinterpret_cast<std::uintptr_t>(pointers.DebugSetting);
            response.FallDamageDisabled = Read<std::uint8_t>(debug + DebugDisableFallDamageOffset) != 0 ? 1 : 0;
        }

        UtilityObjectParams objectParams{ player.Controller, nullptr };
        if (!ValidateFunction(GetGameSettingFunctionIndex, utilityClass, function))
            return Status::ReflectionMismatch;
        CallProcessEvent(utilityDefault, function, &objectParams);
        if (ValidateClassInstance(objectParams.ReturnValue, PalGameSettingClassIndex))
        {
            pointers.GameSetting = objectParams.ReturnValue;
            response.GameSetting = reinterpret_cast<std::uint64_t>(pointers.GameSetting);
            response.Availability |= palbridge::GameSettingAvailable;
            response.StatusPointPerParameterLimit = Read<std::int32_t>(
                reinterpret_cast<std::uintptr_t>(pointers.GameSetting) + GameSettingStatusPointLimitOffset);
            response.StatusPointLimitRemoved = response.StatusPointPerParameterLimit == RemovedStatusPointLimit ? 1 : 0;
        }

        objectParams = { player.Controller, nullptr };
        if (!ValidateFunction(GetLocalTechnologyDataFunctionIndex, utilityClass, function))
            return Status::ReflectionMismatch;
        CallProcessEvent(utilityDefault, function, &objectParams);
        if (ValidateClassInstance(objectParams.ReturnValue, PalTechnologyDataClassIndex))
        {
            pointers.TechnologyData = objectParams.ReturnValue;
            response.TechnologyData = reinterpret_cast<std::uint64_t>(pointers.TechnologyData);
            response.Availability |= palbridge::TechnologyDataAvailable;
            void* technologyClass = GetObjectByIndex(PalTechnologyDataClassIndex);
            if (!QueryInt(pointers.TechnologyData, GetTechnologyPointsFunctionIndex, technologyClass, response.TechnologyPoints) ||
                !QueryInt(pointers.TechnologyData, GetBossTechnologyPointsFunctionIndex, technologyClass, response.BossTechnologyPoints))
            {
                return Status::ReflectionMismatch;
            }
            const auto technology = reinterpret_cast<std::uintptr_t>(pointers.TechnologyData);
            if (Read<std::int32_t>(technology + TechnologyPointOffset) != response.TechnologyPoints ||
                Read<std::int32_t>(technology + BossTechnologyPointOffset) != response.BossTechnologyPoints)
            {
                return Status::ReflectionMismatch;
            }
        }

        objectParams = { player.Controller, nullptr };
        if (!ValidateFunction(GetPalCheatManagerFunctionIndex, utilityClass, function))
            return Status::ReflectionMismatch;
        CallProcessEvent(utilityDefault, function, &objectParams);
        if (ValidateClassInstance(objectParams.ReturnValue, PalCheatManagerClassIndex))
        {
            pointers.CheatManager = objectParams.ReturnValue;
            response.CheatManager = reinterpret_cast<std::uint64_t>(pointers.CheatManager);
            response.Availability |= palbridge::CheatManagerAvailable;
            bool captureAlways = false;
            if (!QueryCaptureAlways(pointers.CheatManager, captureAlways))
                return Status::ReflectionMismatch;
            response.CaptureCheatQueryResult = captureAlways ? 1 : 0;
        }

        void* characterClass = GetObjectByIndex(PalCharacterClassIndex);
        if (!ValidateFunction(GetCharacterParameterComponentFunctionIndex, characterClass, function))
            return Status::ReflectionMismatch;
        PointerReturnParams componentParams{};
        CallProcessEvent(player.Character, function, &componentParams);
        if (ValidateClassInstance(componentParams.ReturnValue, PalCharacterParameterClassIndex))
        {
            void* componentClass = GetObjectByIndex(PalCharacterParameterClassIndex);
            if (!ValidateFunction(GetIndividualParameterFunctionIndex, componentClass, function))
                return Status::ReflectionMismatch;
            PointerReturnParams parameterParams{};
            CallProcessEvent(componentParams.ReturnValue, function, &parameterParams);
            if (ValidateClassInstance(parameterParams.ReturnValue, PalIndividualParameterClassIndex))
            {
                pointers.PlayerParameter = parameterParams.ReturnValue;
                response.PlayerParameter = reinterpret_cast<std::uint64_t>(pointers.PlayerParameter);
                response.Availability |= palbridge::LocalPlayerParameterAvailable;
                void* parameterClass = GetObjectByIndex(PalIndividualParameterClassIndex);
                if (!QueryInt(pointers.PlayerParameter, GetUnusedStatusPointFunctionIndex, parameterClass, response.UnusedStatusPoints) ||
                    response.UnusedStatusPoints < 0 || response.UnusedStatusPoints > MaximumUnusedStatusPoints)
                {
                    return Status::ReflectionMismatch;
                }
                const auto stored = Read<std::uint16_t>(
                    reinterpret_cast<std::uintptr_t>(pointers.PlayerParameter) + IndividualParameterUnusedStatusPointOffset);
                if (stored != static_cast<std::uint16_t>(response.UnusedStatusPoints))
                    return Status::ReflectionMismatch;
            }
        }

        if (resolved != nullptr)
            *resolved = pointers;
        response.CaptureAlways = g_captureGuaranteeEnabled.load(std::memory_order_acquire) ? 1 : 0;
        response.CaptureOverrideCount = g_captureOverrideCount.load(std::memory_order_acquire);
        return Status::Ok;
    }

    Status RestoreExtendedState(const PlayerPointers& player, Response& response)
    {
        if (!g_fallDamageTouched && !g_captureTouched && !g_statusPointLimitTouched && !g_timeDilationTouched)
            return FillExtendedResponse(player, response);

        ExtendedPointers pointers{};
        Status status = FillExtendedResponse(player, response, &pointers);
        if (status != Status::Ok)
            return status;

        if (g_fallDamageTouched)
        {
            if (pointers.DebugSetting == nullptr)
                return Status::DebugSettingUnavailable;
            *reinterpret_cast<std::uint8_t*>(reinterpret_cast<std::uintptr_t>(pointers.DebugSetting) + DebugDisableFallDamageOffset) =
                g_originalFallDamageDisabled ? 1 : 0;
        }

        if (g_statusPointLimitTouched)
        {
            if (pointers.GameSetting == nullptr)
                return Status::GameSettingUnavailable;
            *reinterpret_cast<std::int32_t*>(reinterpret_cast<std::uintptr_t>(pointers.GameSetting) + GameSettingStatusPointLimitOffset) =
                g_originalStatusPointLimit;
        }

        if (g_captureTouched)
            g_captureGuaranteeEnabled.store(g_originalCaptureAlways, std::memory_order_release);

        if (g_timeDilationTouched)
        {
            if (pointers.WorldSettings == nullptr)
                return Status::WorldSettingsUnavailable;
            if (!ApplyGlobalTimeDilation(player, g_originalGlobalTimeDilation))
                return Status::ReflectionMismatch;
        }

        status = FillExtendedResponse(player, response, &pointers);
        if (status != Status::Ok)
            return status;
        if ((g_fallDamageTouched && response.FallDamageDisabled != (g_originalFallDamageDisabled ? 1 : 0)) ||
            (g_captureTouched && response.CaptureAlways != (g_originalCaptureAlways ? 1 : 0)) ||
            (g_statusPointLimitTouched && response.StatusPointPerParameterLimit != g_originalStatusPointLimit) ||
            (g_timeDilationTouched && !SameFloat(response.GlobalTimeDilation, g_originalGlobalTimeDilation)))
        {
            return Status::WriteVerificationFailed;
        }

        g_fallDamageTouched = false;
        g_captureTouched = false;
        g_statusPointLimitTouched = false;
        g_timeDilationTouched = false;
        return Status::Ok;
    }

    Status ResolveSelectedPal(const PlayerPointers& player, Response& response)
    {
        void* utilityClass = GetObjectByIndex(PalUtilityClassIndex);
        void* utilityDefault = GetObjectByIndex(PalUtilityDefaultObjectIndex);
        void* holderFunction = nullptr;
        if (!ValidateIndexedObject(utilityClass, PalUtilityClassIndex) ||
            !ValidateIndexedObject(utilityDefault, PalUtilityDefaultObjectIndex, true) ||
            Read<void*>(reinterpret_cast<std::uintptr_t>(utilityClass) + UClassDefaultObjectOffset) != utilityDefault ||
            !ValidateFunction(GetOtomoHolderComponentFunctionIndex, utilityClass, holderFunction))
        {
            return Status::ReflectionMismatch;
        }

        UtilityGetHolderParams holderParams{ player.Controller, nullptr };
        CallProcessEvent(utilityDefault, holderFunction, &holderParams);
        void* holder = holderParams.ReturnValue;
        void* holderClass = GetObjectByIndex(PalOtomoHolderClassIndex);
        if (!ValidateLiveObject(holder) || !ValidateIndexedObject(holderClass, PalOtomoHolderClassIndex) ||
            !IsClassOrSubclass(Read<void*>(reinterpret_cast<std::uintptr_t>(holder) + UObjectClassOffset), holderClass))
        {
            return Status::OtomoHolderUnavailable;
        }
        response.OtomoHolder = reinterpret_cast<std::uint64_t>(holder);

        void* slotFunction = nullptr;
        if (!ValidateFunction(GetSelectedOtomoIdFunctionIndex, holderClass, slotFunction))
            return Status::ReflectionMismatch;
        GetSelectedSlotParams slotParams{ -1 };
        CallProcessEvent(holder, slotFunction, &slotParams);
        if (slotParams.ReturnValue < 0 || slotParams.ReturnValue > 31)
            return Status::SelectedSlotUnavailable;
        response.SelectedSlot = slotParams.ReturnValue;

        void* handleFunction = nullptr;
        if (!ValidateFunction(GetOtomoIndividualHandleFunctionIndex, holderClass, handleFunction))
            return Status::ReflectionMismatch;
        GetHandleParams handleParams{ slotParams.ReturnValue, 0, nullptr };
        CallProcessEvent(holder, handleFunction, &handleParams);
        void* handle = handleParams.ReturnValue;
        void* handleClass = GetObjectByIndex(PalHandleClassIndex);
        if (!ValidateLiveObject(handle) || !ValidateIndexedObject(handleClass, PalHandleClassIndex) ||
            !IsClassOrSubclass(Read<void*>(reinterpret_cast<std::uintptr_t>(handle) + UObjectClassOffset), handleClass))
        {
            return Status::SelectedHandleUnavailable;
        }
        response.SelectedHandle = reinterpret_cast<std::uint64_t>(handle);

        void* getParameterFunction = nullptr;
        if (!ValidateFunction(TryGetIndividualParameterFunctionIndex, handleClass, getParameterFunction))
            return Status::ReflectionMismatch;
        void* parameter = nullptr;
        CallProcessEvent(handle, getParameterFunction, &parameter);
        void* parameterClass = GetObjectByIndex(PalIndividualParameterClassIndex);
        if (!ValidateLiveObject(parameter) || !ValidateIndexedObject(parameterClass, PalIndividualParameterClassIndex) ||
            !IsClassOrSubclass(Read<void*>(reinterpret_cast<std::uintptr_t>(parameter) + UObjectClassOffset), parameterClass))
        {
            return Status::SelectedParameterUnavailable;
        }
        response.SelectedParameter = reinterpret_cast<std::uint64_t>(parameter);

        void* isDeadFunction = nullptr;
        if (!ValidateFunction(IndividualParameterIsDeadFunctionIndex, parameterClass, isDeadFunction))
            return Status::ReflectionMismatch;
        std::uint8_t isDead = 0;
        CallProcessEvent(parameter, isDeadFunction, &isDead);
        response.SelectedDead = isDead != 0 ? 1 : 0;

        void* getActorFunction = nullptr;
        if (ValidateFunction(TryGetIndividualActorFunctionIndex, handleClass, getActorFunction))
        {
            void* actor = nullptr;
            CallProcessEvent(handle, getActorFunction, &actor);
            if (ValidateLiveObject(actor))
                response.SelectedActor = reinterpret_cast<std::uint64_t>(actor);
        }
        return Status::Ok;
    }

    void InitializeResponse(const Request& request, Response& response)
    {
        std::memset(&response, 0, sizeof(response));
        response.Magic = palbridge::ProtocolMagic;
        response.Version = palbridge::ProtocolVersion;
        response.Op = request.Op;
        response.Size = sizeof(Response);
        response.Result = Status::Ok;
        response.SelectedSlot = -1;
        response.UnusedStatusPoints = -1;
        response.TechnologyPoints = -1;
        response.BossTechnologyPoints = -1;
        response.StatusPointPerParameterLimit = -1;
    }

    bool ValidateRequest(const Request& request)
    {
        return request.Magic == palbridge::ProtocolMagic && request.Version == palbridge::ProtocolVersion &&
               request.Size == sizeof(Request);
    }

    void RestoreBridgeState(std::uint64_t optionSubsystem, Response& response)
    {
        PlayerPointers player{};
        response.Result = ResolvePlayer(player);
        if (response.Result != Status::Ok)
            return;
        if (!IsSinglePlayer(optionSubsystem))
        {
            response.Result = Status::MultiplayerBlocked;
            return;
        }

        if (g_movementTouched)
        {
            const bool ok = SetMultiplier(player.Movement, SetJumpMultiplierFunctionIndex, 1.0f) &&
                            SetMultiplier(player.Movement, SetWalkMultiplierFunctionIndex, 1.0f) &&
                            SetMultiplier(player.Movement, SetSwimMultiplierFunctionIndex, 1.0f);
            if (!ok)
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }
            g_movementTouched = false;
        }

        if (g_flyingTouched)
        {
            void* controllerClass = GetObjectByIndex(PalPlayerControllerClassIndex);
            void* function = nullptr;
            const int index = g_originalFlying ? StartFlyFunctionIndex : EndFlyFunctionIndex;
            if (!ValidateFunction(index, controllerClass, function))
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }
            CallProcessEvent(player.Controller, function, nullptr);
            g_flyingTouched = false;
        }

        if (g_fallDamageTouched || g_captureTouched || g_statusPointLimitTouched || g_timeDilationTouched)
        {
            response.Result = RestoreExtendedState(player, response);
            if (response.Result != Status::Ok)
                return;
        }
        FillMovementResponse(player, response);
    }

    void ExecuteCommand(const Request& request, Response& response)
    {
        InitializeResponse(request, response);
        if (!ValidateRequest(request))
        {
            response.Result = Status::BadRequest;
            return;
        }

        // Shutdown must always reach the unhook path, even while the player is
        // respawning or a world transition temporarily breaks the local-player
        // chain. RestoreBridgeState is best-effort; HookProcessEvent removes the
        // hook after this command regardless of its reported restore status.
        if (request.Op == Operation::Shutdown)
        {
            if (g_lastOptionSubsystem != 0)
                RestoreBridgeState(g_lastOptionSubsystem, response);
            g_workerStopping.store(true, std::memory_order_release);
            return;
        }

        PlayerPointers player{};
        response.Result = ResolvePlayer(player);
        if (response.Result != Status::Ok)
            return;
        if (!FillMovementResponse(player, response))
            return;

        if (request.Op != Operation::Ping && request.Op != Operation::Shutdown && !IsSinglePlayer(request.OptionSubsystem))
        {
            response.Result = ValidateOptionSubsystem(request.OptionSubsystem) ? Status::MultiplayerBlocked : Status::InvalidBuild;
            return;
        }
        if (request.OptionSubsystem != 0)
            g_lastOptionSubsystem = request.OptionSubsystem;

        switch (request.Op)
        {
        case Operation::Ping:
            return;

        case Operation::ApplyMovementMultipliers:
        {
            if (((request.Flags & palbridge::ApplyJump) != 0 && (!std::isfinite(request.JumpMultiplier) || request.JumpMultiplier <= 0.0f)) ||
                ((request.Flags & palbridge::ApplyMove) != 0 && (!std::isfinite(request.MoveMultiplier) || request.MoveMultiplier <= 0.0f)))
            {
                response.Result = Status::BadRequest;
                return;
            }
            bool ok = true;
            if ((request.Flags & palbridge::ApplyJump) != 0)
                ok = SetMultiplier(player.Movement, SetJumpMultiplierFunctionIndex, request.JumpMultiplier);
            if (ok && (request.Flags & palbridge::ApplyMove) != 0)
                ok = SetMultiplier(player.Movement, SetWalkMultiplierFunctionIndex, request.MoveMultiplier) &&
                     SetMultiplier(player.Movement, SetSwimMultiplierFunctionIndex, request.MoveMultiplier);
            if (!ok)
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }
            g_movementTouched = true;
            FillMovementResponse(player, response);
            return;
        }

        case Operation::RestoreMovementMultipliers:
            if (!SetMultiplier(player.Movement, SetJumpMultiplierFunctionIndex, 1.0f) ||
                !SetMultiplier(player.Movement, SetWalkMultiplierFunctionIndex, 1.0f) ||
                !SetMultiplier(player.Movement, SetSwimMultiplierFunctionIndex, 1.0f))
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }
            g_movementTouched = false;
            FillMovementResponse(player, response);
            return;

        case Operation::SetFlying:
        {
            const bool enable = (request.Flags & palbridge::EnableFlying) != 0;
            if (!g_flyingTouched)
                g_originalFlying = response.IsFlying != 0;
            void* controllerClass = GetObjectByIndex(PalPlayerControllerClassIndex);
            void* function = nullptr;
            if (!ValidateFunction(enable ? StartFlyFunctionIndex : EndFlyFunctionIndex, controllerClass, function))
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }
            CallProcessEvent(player.Controller, function, nullptr);
            g_flyingTouched = enable != g_originalFlying;
            FillMovementResponse(player, response);
            return;
        }

        case Operation::RestoreOriginalFlying:
        {
            if (g_flyingTouched)
            {
                void* controllerClass = GetObjectByIndex(PalPlayerControllerClassIndex);
                void* function = nullptr;
                if (!ValidateFunction(g_originalFlying ? StartFlyFunctionIndex : EndFlyFunctionIndex, controllerClass, function))
                {
                    response.Result = Status::ReflectionMismatch;
                    return;
                }
                CallProcessEvent(player.Controller, function, nullptr);
                g_flyingTouched = false;
            }
            FillMovementResponse(player, response);
            return;
        }

        case Operation::QuerySelectedPal:
            response.Result = ResolveSelectedPal(player, response);
            return;

        case Operation::ReviveSelectedPal:
        {
            response.Result = ResolveSelectedPal(player, response);
            if (response.Result != Status::Ok)
                return;
            if (response.SelectedDead == 0)
            {
                response.Result = Status::SelectedPalNotDead;
                return;
            }

            void* parameter = reinterpret_cast<void*>(static_cast<std::uintptr_t>(response.SelectedParameter));
            void* parameterClass = GetObjectByIndex(PalIndividualParameterClassIndex);
            void* fullRecoveryFunction = nullptr;
            void* isDeadFunction = nullptr;
            if (!ValidateFunction(FullRecoveryHpFunctionIndex, parameterClass, fullRecoveryFunction) ||
                !ValidateFunction(IndividualParameterIsDeadFunctionIndex, parameterClass, isDeadFunction))
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }
            CallProcessEvent(parameter, fullRecoveryFunction, nullptr);

            std::uint8_t stillDead = 0;
            CallProcessEvent(parameter, isDeadFunction, &stillDead);
            if (stillDead != 0 && response.SelectedActor != 0)
            {
                void* actor = reinterpret_cast<void*>(static_cast<std::uintptr_t>(response.SelectedActor));
                void* characterClass = GetObjectByIndex(PalCharacterClassIndex);
                void* getComponentFunction = nullptr;
                if (ValidateFunction(GetCharacterParameterComponentFunctionIndex, characterClass, getComponentFunction))
                {
                    void* component = nullptr;
                    CallProcessEvent(actor, getComponentFunction, &component);
                    void* componentClass = GetObjectByIndex(PalCharacterParameterClassIndex);
                    void* reviveFunction = nullptr;
                    if (ValidateLiveObject(component) && IsClassOrSubclass(Read<void*>(reinterpret_cast<std::uintptr_t>(component) + UObjectClassOffset), componentClass) &&
                        ValidateFunction(ReviveFromDyingFunctionIndex, componentClass, reviveFunction))
                    {
                        CallProcessEvent(component, reviveFunction, nullptr);
                        CallProcessEvent(parameter, fullRecoveryFunction, nullptr);
                    }
                }
                stillDead = 0;
                CallProcessEvent(parameter, isDeadFunction, &stillDead);
            }

            response.SelectedDead = stillDead != 0 ? 1 : 0;
            response.Revived = stillDead == 0 ? 1 : 0;
            response.Result = stillDead == 0 ? Status::Ok : Status::ReviveDidNotComplete;
            return;
        }

        case Operation::QueryExtendedMechanics:
            response.Result = FillExtendedResponse(player, response);
            return;

        case Operation::SetFallDamageDisabled:
        {
            ExtendedPointers pointers{};
            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result != Status::Ok)
                return;
            if (pointers.DebugSetting == nullptr)
            {
                response.Result = Status::DebugSettingUnavailable;
                return;
            }

            const bool desired = (request.Flags & palbridge::EnableFallDamageDisabled) != 0;
            if (!g_fallDamageTouched)
                g_originalFallDamageDisabled = response.FallDamageDisabled != 0;
            *reinterpret_cast<std::uint8_t*>(reinterpret_cast<std::uintptr_t>(pointers.DebugSetting) + DebugDisableFallDamageOffset) =
                desired ? 1 : 0;

            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result != Status::Ok)
                return;
            g_fallDamageTouched = desired != g_originalFallDamageDisabled;
            if (response.FallDamageDisabled != (desired ? 1 : 0))
                response.Result = Status::WriteVerificationFailed;
            return;
        }

        case Operation::SetAvailableStatusPoints:
        {
            if (request.PrimaryValue < 0 || request.PrimaryValue > MaximumUnusedStatusPoints)
            {
                response.Result = Status::ValueOutOfRange;
                return;
            }

            ExtendedPointers pointers{};
            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result != Status::Ok)
                return;
            if (pointers.PlayerParameter == nullptr)
            {
                response.Result = Status::LocalPlayerParameterUnavailable;
                return;
            }
            void* parameterClass = GetObjectByIndex(PalIndividualParameterClassIndex);
            void* onRepFunction = nullptr;
            if (!ValidateFunction(OnRepSaveParameterFunctionIndex, parameterClass, onRepFunction))
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }
            if (response.UnusedStatusPoints != request.PrimaryValue)
            {
                *reinterpret_cast<std::uint16_t*>(
                    reinterpret_cast<std::uintptr_t>(pointers.PlayerParameter) + IndividualParameterUnusedStatusPointOffset) =
                    static_cast<std::uint16_t>(request.PrimaryValue);
                CallProcessEvent(pointers.PlayerParameter, onRepFunction, nullptr);
            }

            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result == Status::Ok && response.UnusedStatusPoints != request.PrimaryValue)
                response.Result = Status::WriteVerificationFailed;
            return;
        }

        case Operation::SetStatusPointLimitRemoved:
        {
            ExtendedPointers pointers{};
            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result != Status::Ok)
                return;
            if (pointers.GameSetting == nullptr)
            {
                response.Result = Status::GameSettingUnavailable;
                return;
            }

            const bool desired = (request.Flags & palbridge::EnableStatusPointLimitRemoved) != 0;
            if (!g_statusPointLimitTouched)
                g_originalStatusPointLimit = response.StatusPointPerParameterLimit;
            const std::int32_t target = desired ? RemovedStatusPointLimit : g_originalStatusPointLimit;
            *reinterpret_cast<std::int32_t*>(reinterpret_cast<std::uintptr_t>(pointers.GameSetting) + GameSettingStatusPointLimitOffset) = target;

            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result != Status::Ok)
                return;
            g_statusPointLimitTouched = response.StatusPointPerParameterLimit != g_originalStatusPointLimit;
            if (response.StatusPointPerParameterLimit != target)
                response.Result = Status::WriteVerificationFailed;
            return;
        }

        case Operation::SetTechnologyPoints:
        {
            const bool applyTechnology = (request.Flags & palbridge::ApplyTechnologyPoints) != 0;
            const bool applyBossTechnology = (request.Flags & palbridge::ApplyBossTechnologyPoints) != 0;
            if ((!applyTechnology && !applyBossTechnology) ||
                (applyTechnology && request.PrimaryValue < 0) ||
                (applyBossTechnology && request.SecondaryValue < 0))
            {
                response.Result = Status::ValueOutOfRange;
                return;
            }

            ExtendedPointers pointers{};
            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result != Status::Ok)
                return;
            if (pointers.TechnologyData == nullptr)
            {
                response.Result = Status::TechnologyDataUnavailable;
                return;
            }
            void* technologyClass = GetObjectByIndex(PalTechnologyDataClassIndex);
            void* onRepTechnology = nullptr;
            void* onRepBossTechnology = nullptr;
            if ((applyTechnology && !ValidateFunction(OnRepTechnologyPointFunctionIndex, technologyClass, onRepTechnology)) ||
                (applyBossTechnology && !ValidateFunction(OnRepBossTechnologyPointFunctionIndex, technologyClass, onRepBossTechnology)))
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }
            const auto technology = reinterpret_cast<std::uintptr_t>(pointers.TechnologyData);
            if (applyTechnology && response.TechnologyPoints != request.PrimaryValue)
            {
                *reinterpret_cast<std::int32_t*>(technology + TechnologyPointOffset) = request.PrimaryValue;
                CallProcessEvent(pointers.TechnologyData, onRepTechnology, nullptr);
            }
            if (applyBossTechnology && response.BossTechnologyPoints != request.SecondaryValue)
            {
                *reinterpret_cast<std::int32_t*>(technology + BossTechnologyPointOffset) = request.SecondaryValue;
                CallProcessEvent(pointers.TechnologyData, onRepBossTechnology, nullptr);
            }

            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result == Status::Ok &&
                ((applyTechnology && response.TechnologyPoints != request.PrimaryValue) ||
                 (applyBossTechnology && response.BossTechnologyPoints != request.SecondaryValue)))
            {
                response.Result = Status::WriteVerificationFailed;
            }
            return;
        }

        case Operation::SetCaptureAlways:
        {
            response.Result = FillExtendedResponse(player, response);
            if (response.Result != Status::Ok)
                return;
            if ((response.Availability & palbridge::CaptureFunctionsAvailable) == 0)
            {
                response.Result = Status::CaptureFunctionUnavailable;
                return;
            }

            const bool desired = (request.Flags & palbridge::EnableCaptureAlways) != 0;
            if (!g_captureTouched)
                g_originalCaptureAlways = response.CaptureAlways != 0;
            g_captureGuaranteeEnabled.store(desired, std::memory_order_release);

            response.Result = FillExtendedResponse(player, response);
            if (response.Result != Status::Ok)
                return;
            g_captureTouched = (response.CaptureAlways != 0) != g_originalCaptureAlways;
            if ((response.CaptureAlways != 0) != desired)
                response.Result = Status::WriteVerificationFailed;
            return;
        }

        case Operation::RestoreExtendedMechanics:
            response.Result = RestoreExtendedState(player, response);
            return;

        case Operation::SetGlobalTimeDilation:
        {
            if (!std::isfinite(request.TimeDilation) || request.TimeDilation <= 0.0f)
            {
                response.Result = Status::ValueOutOfRange;
                return;
            }

            ExtendedPointers pointers{};
            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result != Status::Ok)
                return;
            if ((response.Availability & palbridge::GlobalTimeDilationAvailable) == 0 || pointers.WorldSettings == nullptr)
            {
                response.Result = Status::TimeDilationUnavailable;
                return;
            }
            if (request.TimeDilation < response.MinGlobalTimeDilation ||
                request.TimeDilation > response.MaxGlobalTimeDilation)
            {
                response.Result = Status::ValueOutOfRange;
                return;
            }

            if (!g_timeDilationTouched)
                g_originalGlobalTimeDilation = response.GlobalTimeDilation;
            g_timeDilationTouched = true;
            if (!ApplyGlobalTimeDilation(player, request.TimeDilation))
            {
                response.Result = Status::ReflectionMismatch;
                return;
            }

            response.Result = FillExtendedResponse(player, response, &pointers);
            if (response.Result != Status::Ok)
                return;
            g_timeDilationTouched = !SameFloat(response.GlobalTimeDilation, g_originalGlobalTimeDilation);
            if (!SameFloat(response.GlobalTimeDilation, request.TimeDilation))
                response.Result = Status::WriteVerificationFailed;
            return;
        }

        case Operation::RestoreGlobalTimeDilation:
        {
            if (g_timeDilationTouched)
            {
                if (!ApplyGlobalTimeDilation(player, g_originalGlobalTimeDilation))
                {
                    response.Result = Status::ReflectionMismatch;
                    return;
                }
                response.Result = FillExtendedResponse(player, response);
                if (response.Result != Status::Ok)
                    return;
                if (!SameFloat(response.GlobalTimeDilation, g_originalGlobalTimeDilation))
                {
                    response.Result = Status::WriteVerificationFailed;
                    return;
                }
                g_timeDilationTouched = false;
                return;
            }
            response.Result = FillExtendedResponse(player, response);
            return;
        }

        default:
            response.Result = Status::BadRequest;
            return;
        }
    }

    void WriteAbsoluteJump(std::uint8_t* destination, const void* target)
    {
        destination[0] = 0xFF;
        destination[1] = 0x25;
        *reinterpret_cast<std::uint32_t*>(destination + 2) = 0;
        *reinterpret_cast<const void**>(destination + 6) = target;
    }

    int SuspendOtherThreads(HANDLE* handles, int capacity)
    {
        int count = 0;
        const DWORD currentProcess = GetCurrentProcessId();
        const DWORD currentThread = GetCurrentThreadId();
        HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
        if (snapshot == INVALID_HANDLE_VALUE)
            return 0;
        THREADENTRY32 entry{ sizeof(entry) };
        if (Thread32First(snapshot, &entry))
        {
            do
            {
                if (entry.th32OwnerProcessID != currentProcess || entry.th32ThreadID == currentThread || count >= capacity)
                    continue;
                HANDLE thread = OpenThread(THREAD_SUSPEND_RESUME, FALSE, entry.th32ThreadID);
                if (thread != nullptr && SuspendThread(thread) != static_cast<DWORD>(-1))
                    handles[count++] = thread;
                else if (thread != nullptr)
                    CloseHandle(thread);
            } while (Thread32Next(snapshot, &entry));
        }
        CloseHandle(snapshot);
        return count;
    }

    void ResumeThreads(HANDLE* handles, int count)
    {
        for (int i = count - 1; i >= 0; --i)
        {
            ResumeThread(handles[i]);
            CloseHandle(handles[i]);
        }
    }

    bool InstallHook()
    {
        static constexpr std::uint8_t expected[ProcessEventPatchSize] = {
            0x40, 0x55, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56,
            0x41, 0x57, 0x48, 0x81, 0xEC, 0x10, 0x01, 0x00, 0x00
        };
        g_processEventTarget = reinterpret_cast<void*>(g_imageBase + ProcessEventRva);
        if (std::memcmp(g_processEventTarget, expected, sizeof(expected)) != 0)
            return false;
        std::memcpy(g_originalProcessEventBytes, g_processEventTarget, ProcessEventPatchSize);

        auto* trampoline = static_cast<std::uint8_t*>(VirtualAlloc(nullptr, ProcessEventPatchSize + 14, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE));
        if (trampoline == nullptr)
            return false;
        std::memcpy(trampoline, g_originalProcessEventBytes, ProcessEventPatchSize);
        WriteAbsoluteJump(trampoline + ProcessEventPatchSize, static_cast<std::uint8_t*>(g_processEventTarget) + ProcessEventPatchSize);
        g_trampoline = trampoline;
        g_originalProcessEvent = reinterpret_cast<ProcessEventFn>(trampoline);

        HANDLE suspended[2048]{};
        const int suspendedCount = SuspendOtherThreads(suspended, 2048);
        DWORD oldProtect = 0;
        const bool protectedOk = VirtualProtect(g_processEventTarget, ProcessEventPatchSize, PAGE_EXECUTE_READWRITE, &oldProtect) != FALSE;
        if (protectedOk)
        {
            auto* patch = static_cast<std::uint8_t*>(g_processEventTarget);
            WriteAbsoluteJump(patch, reinterpret_cast<const void*>(&HookProcessEvent));
            std::memset(patch + 14, 0x90, ProcessEventPatchSize - 14);
            FlushInstructionCache(GetCurrentProcess(), g_processEventTarget, ProcessEventPatchSize);
            DWORD ignored = 0;
            VirtualProtect(g_processEventTarget, ProcessEventPatchSize, oldProtect, &ignored);
        }
        ResumeThreads(suspended, suspendedCount);
        if (!protectedOk)
        {
            VirtualFree(g_trampoline, 0, MEM_RELEASE);
            g_trampoline = nullptr;
            g_originalProcessEvent = nullptr;
            return false;
        }
        g_hookInstalled.store(true, std::memory_order_release);
        return true;
    }

    bool RemoveHook()
    {
        if (!g_hookInstalled.exchange(false, std::memory_order_acq_rel))
            return true;
        HANDLE suspended[2048]{};
        const int suspendedCount = SuspendOtherThreads(suspended, 2048);
        DWORD oldProtect = 0;
        const bool protectedOk = VirtualProtect(g_processEventTarget, ProcessEventPatchSize, PAGE_EXECUTE_READWRITE, &oldProtect) != FALSE;
        if (protectedOk)
        {
            std::memcpy(g_processEventTarget, g_originalProcessEventBytes, ProcessEventPatchSize);
            FlushInstructionCache(GetCurrentProcess(), g_processEventTarget, ProcessEventPatchSize);
            DWORD ignored = 0;
            VirtualProtect(g_processEventTarget, ProcessEventPatchSize, oldProtect, &ignored);
        }
        ResumeThreads(suspended, suspendedCount);
        return protectedOk;
    }

    void __fastcall HookProcessEvent(void* object, void* function, void* parameters)
    {
        if (g_captureGuaranteeEnabled.load(std::memory_order_acquire) &&
            function == g_captureResultFunction && parameters != nullptr)
        {
            __try
            {
                auto* capture = static_cast<CaptureResultToAllParams*>(parameters);
                capture->Result.IsSuccess = 1;
                capture->Result.TestSuccessCount = 3;
                capture->Result.FailedCaptureType = 0;
                g_captureOverrideCount.fetch_add(1, std::memory_order_acq_rel);
            }
            __except (EXCEPTION_EXECUTE_HANDLER)
            {
                // Never disrupt normal ProcessEvent dispatch if an unexpected
                // parameter layout reaches this exact reflected UFunction.
            }
        }
        g_originalProcessEvent(object, function, parameters);
        if (GetCurrentThreadId() != g_gameThreadId || g_executingBridgeCommand)
            return;

        long expected = 1;
        if (!g_requestState.compare_exchange_strong(expected, 2, std::memory_order_acq_rel))
            return;

        g_executingBridgeCommand = true;
        __try
        {
            ExecuteCommand(g_request, g_response);
        }
        __except (EXCEPTION_EXECUTE_HANDLER)
        {
            InitializeResponse(g_request, g_response);
            g_response.Result = Status::InternalException;
            g_response.Detail = GetExceptionCode();
        }
        g_executingBridgeCommand = false;

        if (g_request.Op == Operation::Shutdown)
            RemoveHook();
        g_requestState.store(3, std::memory_order_release);
        SetEvent(g_responseEvent);
    }

    BOOL CALLBACK FindWindowCallback(HWND window, LPARAM parameter)
    {
        DWORD processId = 0;
        const DWORD threadId = GetWindowThreadProcessId(window, &processId);
        if (processId == GetCurrentProcessId() && IsWindowVisible(window) && GetWindow(window, GW_OWNER) == nullptr)
        {
            *reinterpret_cast<DWORD*>(parameter) = threadId;
            return FALSE;
        }
        return TRUE;
    }

    DWORD FindGameThreadId()
    {
        DWORD threadId = 0;
        EnumWindows(FindWindowCallback, reinterpret_cast<LPARAM>(&threadId));
        return threadId;
    }

    bool SubmitRequest(const Request& request, Response& response, DWORD timeout)
    {
        if (g_requestState.load(std::memory_order_acquire) != 0)
            return false;
        ResetEvent(g_responseEvent);
        g_request = request;
        g_requestState.store(1, std::memory_order_release);
        if (WaitForSingleObject(g_responseEvent, timeout) != WAIT_OBJECT_0)
        {
            long pending = 1;
            g_requestState.compare_exchange_strong(pending, 0, std::memory_order_acq_rel);
            return false;
        }
        response = g_response;
        g_requestState.store(0, std::memory_order_release);
        return true;
    }

    DWORD WINAPI WorkerThread(void*)
    {
        g_imageBase = reinterpret_cast<std::uintptr_t>(GetModuleHandleW(nullptr));
        void* captureJudgeClass = GetObjectByIndex(PalCaptureJudgeClassIndex);
        void* captureResultFunction = nullptr;
        if (ValidateIndexedObject(captureJudgeClass, PalCaptureJudgeClassIndex) &&
            ValidateFunction(CaptureResultToAllFunctionIndex, captureJudgeClass, captureResultFunction))
        {
            g_captureResultFunction = captureResultFunction;
        }
        for (int attempt = 0; attempt < 100 && g_gameThreadId == 0; ++attempt)
        {
            g_gameThreadId = FindGameThreadId();
            if (g_gameThreadId == 0)
                Sleep(50);
        }
        if (g_gameThreadId == 0)
            return 2;

        g_responseEvent = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        if (g_responseEvent == nullptr || !InstallHook())
            return 3;

        wchar_t pipeName[128]{};
        wsprintfW(pipeName, L"\\\\.\\pipe\\PalworldMechanicsBridge_%lu", GetCurrentProcessId());
        HANDLE pipe = CreateNamedPipeW(
            pipeName,
            PIPE_ACCESS_DUPLEX,
            PIPE_TYPE_MESSAGE | PIPE_READMODE_MESSAGE | PIPE_WAIT,
            1,
            sizeof(Response),
            sizeof(Request),
            0,
            nullptr);
        if (pipe == INVALID_HANDLE_VALUE)
        {
            RemoveHook();
            return 4;
        }

        const BOOL connected = ConnectNamedPipe(pipe, nullptr) ? TRUE : (GetLastError() == ERROR_PIPE_CONNECTED);
        if (connected)
        {
            while (!g_workerStopping.load(std::memory_order_acquire))
            {
                Request request{};
                DWORD read = 0;
                if (!ReadFile(pipe, &request, sizeof(request), &read, nullptr) || read != sizeof(request))
                    break;
                Response response{};
                if (!SubmitRequest(request, response, 8'000))
                {
                    InitializeResponse(request, response);
                    response.Result = Status::GameThreadTimeout;
                }
                DWORD written = 0;
                if (!WriteFile(pipe, &response, sizeof(response), &written, nullptr) || written != sizeof(response))
                    break;
                FlushFileBuffers(pipe);
                if (request.Op == Operation::Shutdown)
                    break;
            }
        }

        if (g_hookInstalled.load(std::memory_order_acquire))
        {
            Request cleanup{};
            cleanup.Magic = palbridge::ProtocolMagic;
            cleanup.Version = palbridge::ProtocolVersion;
            cleanup.Op = Operation::Shutdown;
            cleanup.Size = sizeof(Request);
            cleanup.OptionSubsystem = g_lastOptionSubsystem;
            Response ignored{};
            if (!SubmitRequest(cleanup, ignored, 4'000))
                RemoveHook();
        }

        DisconnectNamedPipe(pipe);
        CloseHandle(pipe);
        if (g_responseEvent != nullptr)
        {
            CloseHandle(g_responseEvent);
            g_responseEvent = nullptr;
        }
        return 0;
    }
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, void*)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = instance;
        DisableThreadLibraryCalls(instance);
        HANDLE thread = CreateThread(nullptr, 0, WorkerThread, nullptr, 0, nullptr);
        if (thread != nullptr)
            CloseHandle(thread);
    }
    return TRUE;
}
