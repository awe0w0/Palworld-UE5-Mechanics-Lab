using System.Runtime.InteropServices;

namespace PalworldAttackLab;

internal enum BridgeOperation : ushort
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
}

internal enum BridgeStatus : int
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
}

[Flags]
internal enum BridgeRequestFlags : uint
{
    None = 0,
    ApplyJump = 1 << 0,
    ApplyMove = 1 << 1,
    EnableFlying = 1 << 2,
    EnableFallDamageDisabled = 1 << 3,
    EnableStatusPointLimitRemoved = 1 << 4,
    ApplyTechnologyPoints = 1 << 5,
    ApplyBossTechnologyPoints = 1 << 6,
    EnableCaptureAlways = 1 << 7,
}

[Flags]
internal enum BridgeAvailability : uint
{
    None = 0,
    DebugSetting = 1 << 0,
    GameSetting = 1 << 1,
    LocalPlayerParameter = 1 << 2,
    TechnologyData = 1 << 3,
    CheatManager = 1 << 4,
    CaptureFunctions = 1 << 5,
    ProgressionFunctions = 1 << 6,
    CaptureCheatFunctionsStubbed = 1 << 7,
    GlobalTimeDilation = 1 << 8,
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct BridgeRequest
{
    public uint Magic;
    public ushort Version;
    public BridgeOperation Operation;
    public uint Size;
    public BridgeRequestFlags Flags;
    public ulong OptionSubsystem;
    public float JumpMultiplier;
    public float MoveMultiplier;
    public float TimeDilation;
    public int PrimaryValue;
    public int SecondaryValue;

    public static BridgeRequest Create(BridgeOperation operation, ulong optionSubsystem = 0) => new()
    {
        Magic = TargetProfile.BridgeProtocolMagic,
        Version = TargetProfile.BridgeProtocolVersion,
        Operation = operation,
        Size = checked((uint)Marshal.SizeOf<BridgeRequest>()),
        OptionSubsystem = optionSubsystem,
    };
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct BridgeResponse
{
    public uint Magic;
    public ushort Version;
    public BridgeOperation Operation;
    public uint Size;
    public BridgeStatus Status;
    public uint Detail;
    public ulong World;
    public ulong PlayerController;
    public ulong PlayerCharacter;
    public ulong MovementComponent;
    public ulong OtomoHolder;
    public ulong SelectedHandle;
    public ulong SelectedParameter;
    public ulong SelectedActor;
    public int SelectedSlot;
    public byte MovementMode;
    public byte IsFlying;
    public byte SelectedDead;
    public byte Revived;
    public float JumpMultiplier;
    public float WalkMultiplier;
    public float SwimMultiplier;
    public float JumpZVelocity;
    public float MaxWalkSpeed;
    public float MaxSwimSpeed;
    public float MaxFlySpeed;
    public ulong PlayerParameter;
    public ulong CheatManager;
    public ulong DebugSetting;
    public ulong GameSetting;
    public ulong TechnologyData;
    public BridgeAvailability Availability;
    public int UnusedStatusPoints;
    public int TechnologyPoints;
    public int BossTechnologyPoints;
    public int StatusPointPerParameterLimit;
    public byte FallDamageDisabled;
    public byte CaptureAlways;
    public byte StatusPointLimitRemoved;
    public byte CaptureCheatQueryResult;
    public uint CaptureOverrideCount;
    public float GlobalTimeDilation;
    public float MinGlobalTimeDilation;
    public float MaxGlobalTimeDilation;

    public bool Flying => IsFlying != 0;
    public bool Dead => SelectedDead != 0;
    public bool WasRevived => Revived != 0;
    public bool IsFallDamageDisabled => FallDamageDisabled != 0;
    public bool IsCaptureAlways => CaptureAlways != 0;
    public bool IsStatusPointLimitRemoved => StatusPointLimitRemoved != 0;
    public bool Has(BridgeAvailability feature) => (Availability & feature) == feature;
}

internal sealed class BridgeCommandException : InvalidOperationException
{
    public BridgeCommandException(BridgeResponse response)
        : base(BridgeClient.DescribeStatus(response.Status, response.Detail))
    {
        Response = response;
    }

    public BridgeResponse Response { get; }
}
