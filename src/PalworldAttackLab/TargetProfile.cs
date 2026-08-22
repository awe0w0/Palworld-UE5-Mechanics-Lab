namespace PalworldAttackLab;

internal static class TargetProfile
{
    public const string ProcessName = "Palworld-Win64-Shipping";
    public const string ExpectedExecutableFileName = "Palworld-Win64-Shipping.exe";
    public const string ExpectedSha256 = "FE3C15064524BAE1947852467C4F92BC22469ACC033A3D3C8031EAB4324E41E8";
    public const string EngineVersion = "5.1.1-0+++UE5+Release-5.1-Pal";
    public const string SteamBuildId = "24575825";

    // Runtime-reflection offsets generated from this exact executable build.
    public const ulong GObjectsRva = 0x094F8910;
    public const ulong GNamesRva = 0x093FDE78;
    public const ulong AppendStringRva = 0x034CF030;
    public const ulong GWorldRva = 0x09667260;
    public const ulong ProcessEventRva = 0x0364D960;
    public const int ProcessEventVtableIndex = 0x4C;

    public const int ElementsPerObjectChunk = 0x10000;
    public const int UObjectItemSize = 0x18;
    public const int UObjectFlagsOffset = 0x08;
    public const int UObjectIndexOffset = 0x0C;
    public const int UObjectClassOffset = 0x10;
    public const int UObjectNameOffset = 0x18;
    public const int UObjectOuterOffset = 0x20;
    public const uint ClassDefaultObjectFlag = 0x10;
    public const int UStructSuperStructOffset = 0x40;
    public const int UStructSizeOffset = 0x58;
    public const int UClassDefaultObjectOffset = 0x110;
    public const int UFunctionNativeFunctionOffset = 0xD8;

    public const int TargetClassObjectIndex = 0xD543;
    public const int TargetClassDefaultObjectIndex = 0x103D9;
    public const int SeedObjectIndex = 0x234F2;
    public const int TargetClassSize = 0xCA0;
    public const string TargetObjectName = "BP_PalOptionSubsystem_C";
    public const string RequiredOuterName = "PL_MainWorld5";

    public const int OptionWorldSettingsOffset = 0x360;
    public const int OptionWorldSettingsCacheOffset = 0x568;
    public const int PlayerDamageRateAttackOffset = 0x38;
    public const int IsMultiplayOffset = 0xB8;
    public const int IsPvpOffset = 0xB9;

    public const int AttackMultiplierObjectOffset = OptionWorldSettingsOffset + PlayerDamageRateAttackOffset; // 0x398
    public const int CachedAttackMultiplierObjectOffset = OptionWorldSettingsCacheOffset + PlayerDamageRateAttackOffset; // 0x5A0
    public const int IsMultiplayObjectOffset = OptionWorldSettingsOffset + IsMultiplayOffset; // 0x418
    public const int IsPvpObjectOffset = OptionWorldSettingsOffset + IsPvpOffset; // 0x419

    // Local-player chain and UE5/Pal movement layout for this exact build.
    public const int UWorldOwningGameInstanceOffset = 0x1B8;
    public const int UGameInstanceLocalPlayersOffset = 0x38;
    public const int UPlayerPlayerControllerOffset = 0x30;
    public const int AControllerPawnOffset = 0x2D0;
    public const int AControllerCharacterOffset = 0x2E0;
    public const int ACharacterMovementComponentOffset = 0x320;
    public const int CharacterMovementJumpZVelocityOffset = 0x17C;
    public const int CharacterMovementModeOffset = 0x1AC;
    public const int CharacterMovementMaxWalkSpeedOffset = 0x1F8;
    public const int CharacterMovementMaxSwimSpeedOffset = 0x200;
    public const int CharacterMovementMaxFlySpeedOffset = 0x204;
    public const byte MovementModeFlying = 5;

    // Reflected class and function objects from GObjects-Dump.txt. Each function
    // is also validated against its owning UClass before the bridge can load.
    public const int PalCharacterClassObjectIndex = 0x09BD;
    public const int PalCaptureJudgeObjectClassObjectIndex = 0x09BB;
    public const int PalCharacterMovementClassObjectIndex = 0x09C9;
    public const int PalCharacterParameterComponentClassObjectIndex = 0x09CB;
    public const int PalCheatManagerClassObjectIndex = 0x09D6;
    public const int PalDebugSettingClassObjectIndex = 0x0A1D;
    public const int PalGameSettingClassObjectIndex = 0x0AC9;
    public const int PalIndividualCharacterHandleClassObjectIndex = 0x0AE1;
    public const int PalIndividualCharacterParameterClassObjectIndex = 0x0B42;
    public const int PalPlayerControllerClassObjectIndex = 0x0DCE;
    public const int PalOtomoHolderClassObjectIndex = 0x0DB2;
    public const int PalUtilityClassObjectIndex = 0x0FC7;
    public const int PalTechnologyDataClassObjectIndex = 0x0EFF;
    public const int PalUtilityDefaultObjectIndex = 0xA11E;
    public const int PalDebugSettingDefaultObjectIndex = 0x9A7F;
    public const int GameplayStaticsClassObjectIndex = 0x160E;
    public const int GameplayStaticsDefaultObjectIndex = 0x8CFD;
    public const int WorldClassObjectIndex = 0x0633;
    public const int WorldSettingsClassObjectIndex = 0x0597;

    public const int GetCharacterParameterComponentFunctionIndex = 0x23DC;
    public const int EndFlyToServerFunctionIndex = 0x2690;
    public const int StartFlyToServerFunctionIndex = 0x2781;
    public const int GetJumpMultiplierFunctionIndex = 0x2DAE;
    public const int GetSwimMultiplierFunctionIndex = 0x2DB5;
    public const int GetWalkMultiplierFunctionIndex = 0x2DB8;
    public const int SetJumpMultiplierFunctionIndex = 0x2E0F;
    public const int SetSwimMultiplierFunctionIndex = 0x2E20;
    public const int SetWalkMultiplierFunctionIndex = 0x2E26;
    public const int ReviveFromDyingFunctionIndex = 0x2E86;
    public const int GetIndividualParameterFunctionIndex = 0x2E3F;
    public const int TryGetIndividualActorFunctionIndex = 0x311A;
    public const int TryGetIndividualParameterFunctionIndex = 0x311B;
    public const int FullRecoveryHpFunctionIndex = 0x3134;
    public const int IndividualParameterIsDeadFunctionIndex = 0x31A5;
    public const int GetUnusedStatusPointFunctionIndex = 0x3193;
    public const int OnRepSaveParameterFunctionIndex = 0x31CF;
    public const int GetOtomoIndividualHandleFunctionIndex = 0x3678;
    public const int GetSelectedOtomoIdFunctionIndex = 0x367C;
    public const int IsDeadSelectedOtomoFunctionIndex = 0x368F;
    public const int GetBossTechnologyPointsFunctionIndex = 0x3BBE;
    public const int GetTechnologyPointsFunctionIndex = 0x3BC6;
    public const int OnRepBossTechnologyPointFunctionIndex = 0x3BD4;
    public const int OnRepTechnologyPointFunctionIndex = 0x3BD5;
    public const int GetGameSettingFunctionIndex = 0x3E7C;
    public const int GetLocalTechnologyDataFunctionIndex = 0x3EA3;
    public const int GetPalCheatManagerFunctionIndex = 0x3ED0;
    public const int GetPalDebugSettingFunctionIndex = 0x3ED1;
    public const int GetOtomoHolderComponentFunctionIndex = 0x3EC9;
    public const int AddBossTechnologyPointsFunctionIndex = 0x68A2;
    public const int AddExStatusPointFunctionIndex = 0x68A4;
    public const int AddTechnologyPointsFunctionIndex = 0x68B3;
    public const int CaptureSuccessAlwaysFunctionIndex = 0x68C8;
    public const int IsCaptureSuccessAlwaysFunctionIndex = 0x69A3;
    public const int CaptureResultToAllFunctionIndex = 0x6822;
    public const int ChallengeCaptureFunctionIndex = 0x6823;
    public const int ChallengeCaptureToServerFunctionIndex = 0x6824;
    public const int GetGlobalTimeDilationFunctionIndex = 0x81B9;
    public const int SetGlobalTimeDilationFunctionIndex = 0x81F6;
    public const int GetWorldSettingsFunctionIndex = 0x877C;

    public const int PalDebugCaptureSuccessAlwaysOffset = 0x171;
    public const int PalDebugDisableFallDamageOffset = 0x17C;
    public const int PalGameSettingStatusPointLimitOffset = 0x1CCC;
    public const int PalIndividualParameterUnusedStatusPointOffset = 0x544;
    public const int PalTechnologyPointOffset = 0x150;
    public const int PalBossTechnologyPointOffset = 0x154;
    public const int WorldSettingsTimeDilationOffset = 0x3C8;
    public const int WorldSettingsMinGlobalTimeDilationOffset = 0x3D4;
    public const int WorldSettingsMaxGlobalTimeDilationOffset = 0x3D8;
    public const int RemovedStatusPointLimitValue = int.MaxValue;
    public const int MaximumUnusedStatusPoints = ushort.MaxValue;

    public const string BridgeFileName = "PalworldMechanicsBridge.dll";
    public const uint BridgeProtocolMagic = 0x424D4C50; // "PLMB" little-endian
    public const ushort BridgeProtocolVersion = 3;

    // No artificial maximum: values are accepted while they remain positive,
    // finite IEEE-754 Single values. The old UI ceiling of 20 has been removed.
    public const float MinimumPositiveMultiplier = float.Epsilon;
}
