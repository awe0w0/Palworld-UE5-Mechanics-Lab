#pragma once

#include <cstdint>

namespace palbridge
{
    constexpr std::uint32_t ProtocolMagic = 0x424D4C50; // "PLMB" little-endian
    constexpr std::uint16_t ProtocolVersion = 3;

    enum class Operation : std::uint16_t
    {
        Ping = 1,
        ApplyMovementMultipliers = 2,
        SetFlying = 3,
        QuerySelectedPal = 4,
        ReviveSelectedPal = 5,
        RestoreMovementMultipliers = 6,
        RestoreOriginalFlying = 7,
        QueryExtendedMechanics = 8,
        SetFallDamageDisabled = 9,
        SetAvailableStatusPoints = 10,
        SetStatusPointLimitRemoved = 11,
        SetTechnologyPoints = 12,
        SetCaptureAlways = 13,
        RestoreExtendedMechanics = 14,
        SetGlobalTimeDilation = 15,
        RestoreGlobalTimeDilation = 16,
        Shutdown = 0xFFFF,
    };

    enum class Status : std::int32_t
    {
        Ok = 0,
        BadRequest = 1,
        InvalidBuild = 2,
        MultiplayerBlocked = 3,
        WorldUnavailable = 4,
        PlayerUnavailable = 5,
        MovementUnavailable = 6,
        ReflectionMismatch = 7,
        OtomoHolderUnavailable = 8,
        SelectedSlotUnavailable = 9,
        SelectedHandleUnavailable = 10,
        SelectedParameterUnavailable = 11,
        SelectedPalNotDead = 12,
        ReviveDidNotComplete = 13,
        GameThreadTimeout = 14,
        InternalException = 15,
        DebugSettingUnavailable = 16,
        GameSettingUnavailable = 17,
        LocalPlayerParameterUnavailable = 18,
        TechnologyDataUnavailable = 19,
        CheatManagerUnavailable = 20,
        ValueOutOfRange = 21,
        WriteVerificationFailed = 22,
        CaptureFunctionUnavailable = 23,
        WorldSettingsUnavailable = 24,
        TimeDilationUnavailable = 25,
    };

    enum RequestFlags : std::uint32_t
    {
        ApplyJump = 1u << 0,
        ApplyMove = 1u << 1,
        EnableFlying = 1u << 2,
        EnableFallDamageDisabled = 1u << 3,
        EnableStatusPointLimitRemoved = 1u << 4,
        ApplyTechnologyPoints = 1u << 5,
        ApplyBossTechnologyPoints = 1u << 6,
        EnableCaptureAlways = 1u << 7,
    };

    enum AvailabilityFlags : std::uint32_t
    {
        DebugSettingAvailable = 1u << 0,
        GameSettingAvailable = 1u << 1,
        LocalPlayerParameterAvailable = 1u << 2,
        TechnologyDataAvailable = 1u << 3,
        CheatManagerAvailable = 1u << 4,
        CaptureFunctionsAvailable = 1u << 5,
        ProgressionFunctionsAvailable = 1u << 6,
        CaptureCheatFunctionsStubbed = 1u << 7,
        GlobalTimeDilationAvailable = 1u << 8,
    };

#pragma pack(push, 1)
    struct Request
    {
        std::uint32_t Magic;
        std::uint16_t Version;
        Operation Op;
        std::uint32_t Size;
        std::uint32_t Flags;
        std::uint64_t OptionSubsystem;
        float JumpMultiplier;
        float MoveMultiplier;
        float TimeDilation;
        std::int32_t PrimaryValue;
        std::int32_t SecondaryValue;
    };

    struct Response
    {
        std::uint32_t Magic;
        std::uint16_t Version;
        Operation Op;
        std::uint32_t Size;
        Status Result;
        std::uint32_t Detail;
        std::uint64_t World;
        std::uint64_t PlayerController;
        std::uint64_t PlayerCharacter;
        std::uint64_t MovementComponent;
        std::uint64_t OtomoHolder;
        std::uint64_t SelectedHandle;
        std::uint64_t SelectedParameter;
        std::uint64_t SelectedActor;
        std::int32_t SelectedSlot;
        std::uint8_t MovementMode;
        std::uint8_t IsFlying;
        std::uint8_t SelectedDead;
        std::uint8_t Revived;
        float JumpMultiplier;
        float WalkMultiplier;
        float SwimMultiplier;
        float JumpZVelocity;
        float MaxWalkSpeed;
        float MaxSwimSpeed;
        float MaxFlySpeed;
        std::uint64_t PlayerParameter;
        std::uint64_t CheatManager;
        std::uint64_t DebugSetting;
        std::uint64_t GameSetting;
        std::uint64_t TechnologyData;
        std::uint32_t Availability;
        std::int32_t UnusedStatusPoints;
        std::int32_t TechnologyPoints;
        std::int32_t BossTechnologyPoints;
        std::int32_t StatusPointPerParameterLimit;
        std::uint8_t FallDamageDisabled;
        std::uint8_t CaptureAlways;
        std::uint8_t StatusPointLimitRemoved;
        std::uint8_t CaptureCheatQueryResult;
        std::uint32_t CaptureOverrideCount;
        float GlobalTimeDilation;
        float MinGlobalTimeDilation;
        float MaxGlobalTimeDilation;
    };
#pragma pack(pop)

    static_assert(sizeof(Request) == 44);
    static_assert(sizeof(Response) == 200);
}
