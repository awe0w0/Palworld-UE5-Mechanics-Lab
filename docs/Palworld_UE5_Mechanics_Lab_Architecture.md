# Palworld UE5 单机机制测试器：设计层级、内存架构与运行原理

> 文档版本：1.0
>
> 整理日期：2026-08-23
>
> 对应程序：PalworldAttackLab v4 / 桥协议 v3
>
> 对应目标：Steam build `24575825`，UE `5.1.1-0+++UE5+Release-5.1-Pal`
>
> 适用边界：仅适用于本文固定的 `Palworld-Win64-Shipping.exe`；不适用于其他版本、联机世界或带反作弊环境。

## 1. 文档目的与结论摘要

本文从 UE5 的对象模型出发，说明 PalworldAttackLab 如何在不修改游戏资源文件的前提下，对固定单机测试构建进行运行时扫描、反射函数调用、有限字段修改和可逆恢复。

核心结论如下：

1. Palworld 保留了标准 UE5.1 的核心反射骨架：`FUObjectArray / GObjects`、`FName`、`UObject`、`UClass`、`UStruct`、`UFunction`、`UWorld` 和 `UObject::ProcessEvent` 的关系均与生成的 UE5 SDK 布局吻合。
2. Palworld 的主要差异不是替换 UE 对象系统，而是在其上增加 `UPalOptionSubsystem`、`UPalCharacterMovementComponent`、`UPalIndividualCharacterParameter`、`UPalTechnologyData`、`UPalDebugSetting`、`UPalCheatManager` 等业务对象。
3. 程序采用“两条写入路径”：攻击倍率是经过多重指纹校验后的单次外部内存写；其余需要 UE 线程语义的机制由临时桥 DLL 在游戏线程调用反射函数。
4. 外部程序与桥 DLL 通过固定大小的命名管道协议通信。桥把请求排队到 `ProcessEvent` 钩子，在游戏主窗口所属线程的下一次反射分发后执行。
5. `UPalCheatManager` 在 Shipping 包中真实存在，且大量命令仍被反射；但当前构建的 `CaptureSuccessAlways()` 与 `IsCaptureSuccessAlways()` 原生实现分别是空返回和恒真返回桩，不能据此实现真实捕获必中。
6. 实际捕获必中路径是在精确匹配 `APalCaptureJudgeObject::CaptureResult_ToALL` 时，于原始 `ProcessEvent` 分发前修改其 `FCaptureResult` 参数。
7. 所有地址均由“模块基址 + 固定构建 RVA”或 GObjects 对象索引动态解析。dump 中的绝对地址只是一次进程快照，不能跨进程复用。

### 1.1 证据状态说明

本文使用三种状态标签：

- **运行时已验证**：在 2026-08-22 的目标单机进程中完成写入、回读和恢复闭环。
- **反射/静态已验证**：类、函数归属、参数布局或原生字节已校验，但未触发完整游戏行为。
- **未验证**：实现存在，但当时游戏状态不具备触发条件，不能宣称行为成功。

本次 2026-08-23 文档整理期间重新执行只读探测时，系统中没有目标进程，因此没有新增运行时结论。

## 2. 固定构建与安全边界

| 项目 | 固定值 |
|---|---|
| 进程名 | `Palworld-Win64-Shipping` |
| 可执行文件 | `Palworld-Win64-Shipping.exe`；安装目录不固定 |
| SHA-256 | `FE3C15064524BAE1947852467C4F92BC22469ACC033A3D3C8031EAB4324E41E8` |
| Steam build ID | `24575825` |
| UE 版本 | `5.1.1-0+++UE5+Release-5.1-Pal` |
| 进程架构 | Windows x64 |
| UI 运行时 | .NET 8 Windows Forms |
| 原生桥 | x64 C++ DLL |
| 反射来源 | Dumper-7 生成的 GObjects、CppSDK、usmap 与 IDA 映射 |

程序采用失败即关闭（fail closed）的约束：

- 只接受唯一一个目标进程实例；
- 进程文件名和 SHA-256 必须完全匹配；
- 进程启动时间、PID、主模块基址必须保持一致，避免 PID 复用；
- `GObjects`、`GWorld`、关键 UClass、CDO、活动对象和 40 个 UFunction 必须重新通过运行时校验；
- `bIsMultiplay == false` 且 `bIsPvP == false` 才允许修改；
- 每次修改前重新解析活动世界与本地玩家链；
- 外部扫描句柄默认只有 `QueryLimitedInformation | VmRead`；
- 攻击倍率写入时才短暂申请 `VmWrite | VmOperation`；
- DLL 注入仅用于当前程序目录中的固定文件名 `PalworldMechanicsBridge.dll`；
- 没有网络访问、反作弊绕过、驱动、持久化服务或游戏资源文件修改。

> 注意：主程序会计算桥 DLL 的 SHA-256 供会话记录，但当前代码没有把桥 DLL 哈希与编译期白名单比较。它会验证 DLL 文件名、程序目录路径，并拒绝目标进程中已存在的同名异路径模块。

## 3. 程序设计层级

### 3.1 分层视图

```mermaid
flowchart TB
    UI["表示层<br/>MainForm / CLI"]
    SESSION["会话与恢复层<br/>AttackSession"]
    SCAN["只读反射扫描层<br/>UnrealReflectionScanner + ProcessMemory"]
    IPC["进程通信层<br/>BridgeClient + protocol v3"]
    BRIDGE["游戏进程内桥接层<br/>PalworldMechanicsBridge.dll"]
    UE["UE5 运行时层<br/>GObjects / GWorld / UObject / UFunction / ProcessEvent"]
    PAL["Palworld 业务层<br/>Pal 子系统、组件、参数、科技、捕获、作弊管理器"]

    UI --> SESSION
    SESSION --> SCAN
    SESSION -->|"仅攻击倍率：临时外部写"| PAL
    SESSION --> IPC
    IPC -->|"LoadLibraryW + 命名管道"| BRIDGE
    BRIDGE -->|"游戏线程反射调用 / 精确事件拦截"| UE
    UE --> PAL
    SCAN -->|"只读校验"| UE
```

### 3.2 各层职责

| 层级 | 主要文件 | 责任 |
|---|---|---|
| 表示层 | `MainForm.cs` | 五个功能页签、输入校验、单机写入确认、状态展示、退出恢复提示 |
| CLI 验证层 | `Program.cs` | 只读探测、协议尺寸检查、可逆写入/回读/恢复测试 |
| 会话层 | `AttackSession.cs` | 绑定唯一进程、保存连接时原值、控制桥生命周期、聚合恢复、交叉验证桥返回指针 |
| 目标配置层 | `TargetProfile.cs` | 固定文件名、哈希、RVA、对象索引、字段偏移、协议版本和数值边界 |
| 外部内存层 | `ProcessMemory.cs` | 分离只读句柄与短期写句柄，封装精确长度的 RPM/WPM |
| 反射扫描层 | `UnrealReflectionScanner.cs` | 解析分块 GObjects，验证 UObject/UClass/CDO/UFunction/GWorld/玩家链 |
| IPC 与加载层 | `BridgeClient.cs`、`BridgeProtocol.cs` | 注入/卸载 DLL、命名管道收发、协议头检查、错误码映射 |
| 进程内执行层 | `bridge.cpp`、`protocol.h` | 安装临时 `ProcessEvent` 钩子、在游戏线程执行命令、捕获事件覆写、恢复和卸钩 |
| 本地生成证据层 | 不纳入公开仓库 | 类/字段/参数布局、对象索引、全局 RVA、usmap 与 IDA 映射 |

### 3.3 UI 功能层级

UI 分为五个页签：

1. **攻击倍率**：直接修改活动 `BP_PalOptionSubsystem_C` 中的玩家攻击倍率。
2. **跳跃与移动**：调用 Pal 移动组件的倍率 Setter/Getter。
3. **飞行与队伍帕鲁**：检测/切换飞行模式，查询和复活当前选中帕鲁。
4. **角色点数与捕获**：摔落伤害、可用属性点、属性加点上限、科技点、古代科技点和捕获必中。
5. **游戏时间**：查询、设置和恢复 UE5 `GlobalTimeDilation`。

写入按钮只有在以下条件同时满足时才启用：已连接、程序不忙、用户勾选单机测试写入确认。定时刷新只执行外部只读扫描；即使是“桥内查询”，因为需要加载 DLL 和挂钩代码，也归入需明确确认的操作。

## 4. UE5 原生内存与反射骨架

### 4.1 核心对象关系

```mermaid
flowchart LR
    GO["FUObjectArray / GObjects"] --> O["UObject"]
    O -->|"Class +0x10"| C["UClass"]
    O -->|"Name +0x18"| N["FName"]
    O -->|"Outer +0x20"| OUT["Outer UObject"]
    C -->|"SuperStruct +0x40"| BASE["父类 UStruct"]
    C -->|"ClassDefaultObject +0x110"| CDO["CDO"]
    C -->|"Outer of UFunction"| F["UFunction"]
    F -->|"ExecFunction +0xD8"| CODE["Shipping 模块原生代码"]
    O -->|"ProcessEvent(UFunction, Params)"| F
```

当前 dump 中的基础布局：

| 类型 | 大小/字段 | 当前构建布局 |
|---|---|---|
| `FUObjectItem` | 大小 | `0x18` |
| `FUObjectItem::Object` | 偏移 | `+0x00` |
| `FName` | 大小 | `0x08` |
| `FName::ComparisonIndex` | 偏移 | `+0x00`，`int32` |
| `FName::Number` | 偏移 | `+0x04`，`uint32` |
| `UObject` | 大小 | `0x28` |
| `UObject::VTable` | 偏移 | `+0x00` |
| `UObject::Flags` | 偏移 | `+0x08` |
| `UObject::Index` | 偏移 | `+0x0C` |
| `UObject::Class` | 偏移 | `+0x10` |
| `UObject::Name` | 偏移 | `+0x18` |
| `UObject::Outer` | 偏移 | `+0x20` |
| `UStruct::SuperStruct` | 偏移 | `+0x40` |
| `UStruct::Size` | 偏移 | `+0x58` |
| `UClass::ClassDefaultObject` | 偏移 | `+0x110` |
| `UFunction::ExecFunction` | 偏移 | `+0xD8` |

这说明程序不是把对象地址当作无类型字节块直接使用，而是沿 UE 的元对象关系逐级证明“这个地址仍然是预期对象”。

### 4.2 UObject 的运行时身份

程序对一个活动 UObject 至少验证：

1. 地址非空且高于最小用户态地址阈值；
2. 首个虚表指针位于目标主模块地址范围内；
3. `UObject::Index` 位于 `GObjects.NumElements` 范围；
4. `GObjects[Index].Object` 必须反向解析到同一地址；
5. `UObject::Class` 非空，并与预期 UClass 相等或沿 `SuperStruct` 链继承于预期类；
6. 对 CDO 额外验证 `RF_ClassDefaultObject` 标志 `0x10`；
7. 对 UFunction 验证 `Outer` 精确等于预期拥有者 UClass；
8. 外部扫描器还要求 `UFunction::ExecFunction` 落在目标主模块范围。

### 4.3 CDO 与静态 Blueprint 函数库

UE 的静态 Blueprint 函数仍通过一个 UObject 实例进入 `ProcessEvent`。本程序使用对应 UClass 的 Class Default Object：

- `UPalUtility`：UClass `GObjects[0x0FC7]`，CDO `GObjects[0xA11E]`；
- `UGameplayStatics`：UClass `GObjects[0x160E]`，CDO `GObjects[0x8CFD]`；
- `UPalDebugSetting`：UClass `GObjects[0x0A1D]`，CDO `GObjects[0x9A7F]`，用于 Shipping 返回空对象时的受校验回退。

CDO 校验是双向的：

```text
UClass + 0x110 == CDO
CDO.UObject::Class == UClass
CDO.Flags 包含 RF_ClassDefaultObject
```

## 5. Palworld 相对原版 UE5 的扩展内存架构

### 5.1 不是替换 UE，而是业务对象叠加

| UE5 原生层 | Palworld 扩展层 | 当前程序用途 |
|---|---|---|
| `UWorld` / World Subsystem | `UPalWorldSubsystem` → `UPalOptionSubsystem` → `BP_PalOptionSubsystem_C` | 世界配置、攻击倍率、单机/PvP 守卫 |
| `APlayerController` | `APalPlayerController` | 飞行 RPC、世界上下文、队伍/科技/作弊管理器查询 |
| `ACharacter` | `APalCharacter` | 获取 Pal 参数组件和当前玩家角色 |
| `UCharacterMovementComponent` | `UPalCharacterMovementComponent` | 跳跃、步行、游泳倍率；飞行状态回读 |
| `UObject` | `UPalIndividualCharacterParameter` | 玩家/帕鲁存档参数、死亡状态、HP、属性点 |
| `UObject` | `UPalTechnologyData` | 科技点和古代科技点及 OnRep |
| `UObject` | `UPalDebugSetting` | 摔落伤害等调试开关 |
| `UBlueprintFunctionLibrary` | `UPalUtility`、`UPalGameSetting` | 取得世界相关 Pal 对象 |
| `UCheatManager` | `UPalCheatManager` | Pal 自带调试/作弊命令面 |
| `AActor` | `APalCaptureJudgeObject` | 捕获挑战和结果广播 |

几个能直观看出“继承扩展”的尺寸例子：

- `UPalCharacterMovementComponent`：继承自大小约 `0x1060` 的 `UCharacterMovementComponent`，总大小 `0x24F0`；Pal 在后半段增加多组 `TMap<FName, float>` 倍率容器与状态标志。
- `UPalCheatManager`：继承自大小 `0x88` 的 `UCheatManager`，总大小 `0x840`；Pal 增加大量调试命令及少量运行时引用。
- `APalCaptureJudgeObject`：继承自大小 `0x290` 的 `AActor`，总大小 `0x2B8`。
- `UPalIndividualCharacterParameter`：直接继承 `UObject`，总大小 `0xD80`，在 `+0x3D0` 嵌入 `FPalIndividualCharacterSaveParameter`。
- `UPalTechnologyData`：直接继承 `UObject`，总大小 `0x198`。
- `UPalOptionSubsystem`：继承 `UPalWorldSubsystem`，总大小 `0xCA0`，在对象内部直接嵌入两份 `FPalOptionWorldSettings`，而不是保存独立 UObject 指针。

### 5.2 Pal 业务对象图

```mermaid
flowchart TB
    WORLD["GWorld / UWorld"] --> GI["UGameInstance"]
    GI --> LP["ULocalPlayer"]
    LP --> PC["APalPlayerController"]
    PC --> CHAR["APalCharacter"]
    CHAR --> MOVE["UPalCharacterMovementComponent"]
    CHAR --> PARAMCOMP["UPalCharacterParameterComponent"]
    PARAMCOMP --> IPARAM["UPalIndividualCharacterParameter"]
    PC -->|"UPalUtility 静态查询"| HOLDER["UPalOtomoHolderComponentBase"]
    HOLDER --> HANDLE["UPalIndividualCharacterHandle"]
    HANDLE --> PALPARAM["选中帕鲁参数"]
    PC -->|"UPalUtility 静态查询"| TECH["UPalTechnologyData"]
    PC -->|"UPalUtility 静态查询"| CHEAT["UPalCheatManager"]
    WORLD --> OPTION["BP_PalOptionSubsystem_C"]
    WORLD --> WS["AWorldSettings"]
```

## 6. 全局入口的定位与 ASLR

所有 RVA 均以主模块 `Palworld-Win64-Shipping.exe` 的运行时基址为基准：

```text
绝对地址 = MainModule.BaseAddress + RVA
```

| 入口 | RVA | 含义 | 当前程序是否使用 |
|---|---:|---|---|
| `GObjects` | `0x094F8910` | `TUObjectArray/FUObjectArray` 头 | 主路径使用 |
| `GNames` | `0x093FDE78` | FName 池备用入口 | 已定位；当前主路径不直接遍历 |
| `FName::AppendString` | `0x034CF030` | 将 FName 追加为字符串的原生函数 | dump SDK 使用；当前主程序不调用 |
| `GWorld` | `0x09667260` | 当前 UWorld 指针槽 | 主路径使用 |
| `UObject::ProcessEvent` | `0x0364D960` | 反射分发原生入口 | 桥调用与临时钩子使用 |
| `ProcessEvent` 虚表索引 | `0x4C` | 标准 SDK 虚调用位置 | 反射证据；桥使用 RVA 入口 |

ASLR 会改变每次启动的模块基址，因此本文不把任何 `0x000002...` 形式的运行时绝对地址当作稳定配置。GObjects dump 行中的绝对地址只说明生成 dump 时的内存快照。

## 7. GObjects 表的分布、定位与索引算法

### 7.1 表头布局

当前构建的 `GObjects` 是分块对象数组：

| `TUObjectArray` 偏移 | 字段 | 大小 |
|---:|---|---:|
| `+0x00` | `FUObjectItem** Objects`，块指针数组 | 8 |
| `+0x08` | padding | 8 |
| `+0x10` | `MaxElements` | 4 |
| `+0x14` | `NumElements` | 4 |
| `+0x18` | `MaxChunks` | 4 |
| `+0x1C` | `NumChunks` | 4 |

每块最多 `0x10000` 个 `FUObjectItem`，每项 `0x18` 字节。索引解析公式：

```text
chunkIndex = objectIndex / 0x10000
inChunk    = objectIndex % 0x10000
chunk      = Objects[chunkIndex]
item       = chunk + inChunk * 0x18
uobject    = *(void**)(item + 0x00)
```

例如活动 Option 子系统的 dump 种子索引 `0x234F2`：

```text
chunkIndex = 2
inChunk    = 0x34F2
item       = Objects[2] + 0x34F2 * 0x18
```

### 7.2 关键对象索引

| 索引 | 对象 | 角色 |
|---:|---|---|
| `0xD543` | `BlueprintGeneratedClass BP_PalOptionSubsystem_C` | 目标 Blueprint UClass |
| `0x103D9` | `Default__BP_PalOptionSubsystem_C` | 目标 CDO |
| `0x234F2` | `PL_MainWorld5...BP_PalOptionSubsystem_C_*` | dump 时活动实例种子 |
| `0x09BB` | `Class Pal.PalCaptureJudgeObject` | 捕获判定 Actor 类 |
| `0x09BD` | `Class Pal.PalCharacter` | Pal 角色基类 |
| `0x09C9` | `Class Pal.PalCharacterMovementComponent` | Pal 移动组件类 |
| `0x09CB` | `Class Pal.PalCharacterParameterComponent` | Pal 参数组件类 |
| `0x09D6` | `Class Pal.PalCheatManager` | Pal 作弊管理器类 |
| `0x0A1D` | `Class Pal.PalDebugSetting` | 调试设置类 |
| `0x0AC9` | `Class Pal.PalGameSetting` | 游戏设置类 |
| `0x0AE1` | `Class Pal.PalIndividualCharacterHandle` | 个体句柄类 |
| `0x0B42` | `Class Pal.PalIndividualCharacterParameter` | 个体参数类 |
| `0x0DB2` | `Class Pal.PalOtomoHolderComponentBase` | 队伍帕鲁 Holder 类 |
| `0x0DCE` | `Class Pal.PalPlayerController` | Pal 玩家控制器类 |
| `0x0EFF` | `Class Pal.PalTechnologyData` | 科技数据类 |
| `0x0FC7` | `Class Pal.PalUtility` | Pal 静态函数库类 |
| `0x0597` | `Class Engine.WorldSettings` | UE 世界设置类 |
| `0x0633` | `Class Engine.World` | UE 世界类 |
| `0x160E` | `Class Engine.GameplayStatics` | UE GameplayStatics 类 |

对象索引是“固定构建反射指纹”的一部分，不是跨版本 ABI。游戏更新后必须重新 dump 并复核。

### 7.3 活动 Option 子系统的定位

扫描器采用“种子优先、全表回退”：

1. 先检查 dump 时的活动索引 `0x234F2`；
2. 再在其上下各 `4096` 个索引内交错搜索；
3. 如果加载顺序变化，按块遍历整个 GObjects，寻找 `Class == BP_PalOptionSubsystem_C UClass` 的实例；
4. 拒绝 CDO；
5. 要求 Outer 链在最多 8 层内包含当前 `GWorld`；
6. 要求嵌入的世界设置浮点字段整体处于合理范围；
7. 读取攻击倍率、缓存倍率、多人和 PvP 标志。

这种策略避免把某个会话中的实例地址永久硬编码，同时保留精确构建的类指纹。

## 8. GNames、FName 与当前程序的实际用法

`FName` 在当前构建中是 8 字节值：`ComparisonIndex + Number`。Dumper-7 SDK 标明：`GNames` 只是回退入口，默认通过 `FName::AppendString` 获取字符串。

当前程序的主路径有意减少对名字池的依赖：

- 类和函数主要通过已 dump 的 GObjects 索引定位；
- 通过 `UFunction::Outer` 验证函数归属，而不是只比对字符串；
- 活动 Option 对象通过精确 UClass 指针、CDO 关系、Outer 世界链和字段合理性确认；
- 外部扫描器读取对象的 `FName.ComparisonIndex` 作为类/对象指纹的一部分，但不会遍历 `GNames` 转字符串；
- 移动倍率 Setter 需要一个 `FName flagName`。桥从已验证的 `StartFlyToServer` UFunction 对象中复制其完整 8 字节 FName，作为该桥自己的稳定键，避免在游戏线程中动态构造名字。

因此，`GNamesRva` 与 `AppendStringRva` 是完整 dump 资料和未来调试的重要入口，但不是当前修改链的关键依赖。

## 9. GWorld 与本地玩家链

`GWorld` 位置保存当前 `UWorld*`。扫描器先要求该对象的内部索引能反向解析到同一 GObjects 项，再沿标准 UE5 链找到本地玩家：

```text
*(ModuleBase + GWorldRva)                         -> UWorld
UWorld + 0x1B8                                   -> OwningGameInstance
UGameInstance + 0x38                             -> TArray<ULocalPlayer*>
LocalPlayers.Data[0]                             -> ULocalPlayer
ULocalPlayer/UPlayer + 0x30                      -> PlayerController
AController + 0x2E0                              -> Character
  若为空，则 AController + 0x2D0                 -> Pawn
ACharacter + 0x320                               -> CharacterMovement
```

随后验证：

- Controller 是 `APalPlayerController` 或其子类；
- Character 是 `APalCharacter` 或其子类；
- Movement 是 `UPalCharacterMovementComponent` 或其子类；
- `MovementMode` 和基础速度/跳跃字段处于合理范围。

用于状态回读的 UE 字段：

| 字段 | 偏移 |
|---|---:|
| `JumpZVelocity` | `+0x17C` |
| `MovementMode` | `+0x1AC` |
| `MaxWalkSpeed` | `+0x1F8` |
| `MaxSwimSpeed` | `+0x200` |
| `MaxFlySpeed` | `+0x204` |

`MovementMode == 5` 按 UE 的 `MOVE_Flying` 解释为飞行状态。

## 10. UE5 反射函数调用方式

### 10.1 三个必需对象

一次反射调用由三个部分组成：

```cpp
ProcessEvent(TargetObject, UFunctionObject, ParametersBuffer)
```

- `TargetObject`：成员函数使用真实实例；静态 Blueprint 函数使用所属类 CDO；
- `UFunctionObject`：从 GObjects 固定索引取得，并确认 `Outer == ExpectedUClass`；
- `ParametersBuffer`：按 dump 中生成的参数结构精确布局，包含输入、输出、返回值和 padding。

### 10.2 参数结构示例

移动倍率 Setter 的 dump 参数大小为 `0x0C`：

```cpp
struct SetMultiplierParams {
    uint64_t FlagName; // FName: ComparisonIndex + Number
    float    Value;
};
```

全局时间 Getter/Setter 均为 `0x10`：

```cpp
struct GetGlobalTimeDilationParams {
    void* WorldContextObject;
    float ReturnValue;
    uint32_t Padding;
};

struct SetGlobalTimeDilationParams {
    void* WorldContextObject;
    float TimeDilation;
    uint32_t Padding;
};
```

捕获结果广播参数为 `0x18`：

```cpp
struct FCaptureResult {       // 0x0C
    bool    IsSuccess;        // +0x00
    uint8_t Padding1[3];
    int32_t TestSuccessCount; // +0x04
    uint8_t FailedCaptureType;// +0x08
    uint8_t Padding9[3];
};

struct CaptureResultToAllParams { // 0x18
    void* Character;              // +0x00
    FCaptureResult Result;        // +0x08
    uint32_t Padding14;
};
```

### 10.3 为什么必须在游戏线程执行

很多 UObject 操作、RPC 包装、OnRep 通知、容器修改和 World Context 解析默认依赖 UE 游戏线程。外部进程直接调用函数地址无法自然满足线程上下文和调用约定，因此桥采用如下方式：

1. 工作线程从命名管道收到请求；
2. 把请求写入共享结构并将原子状态设为 `pending`；
3. 已挂钩的 `ProcessEvent` 先正常调用原实现；
4. 当调用发生在目标游戏线程且请求为 `pending` 时，桥执行命令；
5. 命令内部再通过原始 trampoline 调用目标 UFunction；
6. `thread_local g_executingBridgeCommand` 防止桥自己的反射调用递归消费新请求；
7. 执行结果写入 Response，触发事件唤醒管道工作线程。

桥通过枚举当前进程的可见顶层窗口，将窗口所属线程作为游戏线程。该假设已在固定构建中通过实际命令验证，但仍是版本迁移时必须重新确认的实现假设。

## 11. 程序与游戏的通信路径

### 11.1 完整时序

```mermaid
sequenceDiagram
    participant UI as WinForms / CLI
    participant S as AttackSession
    participant M as 只读扫描器
    participant C as BridgeClient
    participant D as 进程内 Bridge DLL
    participant PE as 游戏线程 ProcessEvent
    participant P as Pal/UE 对象

    UI->>S: 扫描并连接
    S->>M: 校验路径、SHA、GObjects、GWorld、类/函数
    M-->>S: 活动 Option、玩家链、40 个 UFunction
    UI->>S: 用户确认后的机制命令
    S->>C: 确保桥已加载
    C->>D: CreateRemoteThread(LoadLibraryW)
    C->>D: 连接 PalworldMechanicsBridge_PID 管道
    C->>D: 发送 44 字节 Request
    D->>D: requestState = pending
    PE->>D: 下一次游戏线程反射分发
    D->>P: 调用原始 ProcessEvent 执行命令
    P-->>D: 返回值 / 直接字段回读
    D-->>C: 200 字节 Response
    C-->>S: 校验协议头、状态和指针
    S->>M: 外部只读交叉验证
    S-->>UI: 更新状态
    UI->>S: 恢复 / 退出
    S->>D: Shutdown
    D->>D: 恢复临时状态并还原 19 字节入口
    C->>D: CreateRemoteThread(FreeLibrary)
```

### 11.2 DLL 加载

外部侧流程：

1. 验证目标进程名、路径和目标 EXE SHA-256；
2. 检查是否存在同名桥模块；若路径不同则拒绝；
3. 在目标进程中 `VirtualAllocEx` 分配 DLL 路径缓冲；
4. `WriteProcessMemory` 写入 UTF-16 路径；
5. 用远端 `kernel32!LoadLibraryW` RVA 创建远程线程；
6. 等待模块出现；
7. 连接 `\\.\pipe\PalworldMechanicsBridge_<PID>`；
8. 发送 `Ping`，要求桥返回有效本地 Controller 和 Movement 指针。

### 11.3 ProcessEvent 临时钩子

桥在安装前要求 `ModuleBase + 0x0364D960` 的前 19 字节精确等于固定 prologue：

```text
40 55 56 57 41 54 41 55 41 56 41 57 48 81 EC 10 01 00 00
```

安装过程：

- 保存这 19 字节；
- 分配可执行 trampoline，复制原字节并在末尾绝对跳回 `ProcessEvent + 19`；
- 暂停进程中的其他线程；
- 将入口改为 14 字节 RIP 间接绝对跳转，其余 5 字节填 NOP；
- 刷新指令缓存并恢复页面保护；
- 恢复其他线程。

卸载过程执行相反操作：恢复原始 19 字节、刷新指令缓存、释放 trampoline。只有钩子已经解除后，外部侧才调用 `FreeLibrary`。

### 11.4 请求执行状态机

```text
0 idle -> 1 pending -> 2 processing -> 3 complete -> 0 idle
```

请求等待上限为 8 秒。超时响应为 `GameThreadTimeout`；若请求仍停留在 pending，工作线程会尝试撤销 pending 状态。桥对执行体使用 SEH，意外访问异常被转换为 `InternalException + exception code`，避免异常直接跨 DLL 边界传播。

## 12. 命名管道协议 v3

### 12.1 协议头与尺寸

| 项目 | 值 |
|---|---:|
| Magic | `0x424D4C50`，小端文本 `PLMB` |
| Version | `3` |
| Request | `44` 字节，`Pack=1` |
| Response | `200` 字节，`Pack=1` |

Request 精确布局：

| 偏移 | 字段 | 大小 |
|---:|---|---:|
| `0x00` | Magic | 4 |
| `0x04` | Version | 2 |
| `0x06` | Operation | 2 |
| `0x08` | Size | 4 |
| `0x0C` | Flags | 4 |
| `0x10` | OptionSubsystem | 8 |
| `0x18` | JumpMultiplier | 4 |
| `0x1C` | MoveMultiplier | 4 |
| `0x20` | TimeDilation | 4 |
| `0x24` | PrimaryValue | 4 |
| `0x28` | SecondaryValue | 4 |

Response 除协议头和状态外，返回 World、Controller、Character、Movement、队伍 Holder、选中 Handle/Parameter/Actor、扩展对象指针、倍率、点数、可用性标志、捕获覆写计数和时间倍率范围。外部会话要求桥返回的 `World / PlayerController / MovementComponent` 与独立只读扫描结果一致。

### 12.2 操作码

| 值 | 操作 |
|---:|---|
| `1` | `Ping` |
| `2` | `ApplyMovementMultipliers` |
| `3` | `SetFlying` |
| `4` | `QuerySelectedPal` |
| `5` | `ReviveSelectedPal` |
| `6` | `RestoreMovementMultipliers` |
| `7` | `RestoreOriginalFlying` |
| `8` | `QueryExtendedMechanics` |
| `9` | `SetFallDamageDisabled` |
| `10` | `SetAvailableStatusPoints` |
| `11` | `SetStatusPointLimitRemoved` |
| `12` | `SetTechnologyPoints` |
| `13` | `SetCaptureAlways` |
| `14` | `RestoreExtendedMechanics` |
| `15` | `SetGlobalTimeDilation` |
| `16` | `RestoreGlobalTimeDilation` |
| `0xFFFF` | `Shutdown` |

## 13. 游戏自带作弊管理器分析

### 13.1 UE 原生与 Pal 扩展

UE5 的 `UCheatManager` 是一个 `UObject`，当前 dump 大小为 `0x88`。`APlayerController` 内有：

```text
APlayerController + 0x3F8 -> UCheatManager* CheatManager
APlayerController + 0x400 -> TSubclassOf<UCheatManager> CheatClass
```

Palworld 的 `UPalCheatManager : UCheatManager` 总大小为 `0x840`，保留了大量测试、传送、生成、属性、时间、捕获和服务器调试命令。当前程序不直接读取 Controller 的 `+0x3F8`，而是调用：

```text
UPalUtility::GetPalCheatManager(PlayerController as WorldContextObject)
```

返回对象必须是 `UPalCheatManager` 或其子类，才设置 `CheatManagerAvailable`。

### 13.2 与本工具相关的反射命令

| UFunction | 索引 | 参数 | 当前处理 |
|---|---:|---|---|
| `AddBossTechnologyPoints` | `0x68A2` | `int32 AddPoints` | 仅验证归属，未调用 |
| `AddExStatusPoint` | `0x68A4` | `int32 Point` | 仅验证归属，未调用 |
| `AddTechnologyPoints` | `0x68B3` | `int32 AddPoints` | 仅验证归属，未调用 |
| `CaptureSuccessAlways` | `0x68C8` | 无 | 确认为 Shipping 空桩，未作为功能路径 |
| `IsCaptureSuccessAlways` | `0x69A3` | 返回 `bool` | 作为诊断调用，但原生实现恒真 |

点数功能没有调用这些增量命令，原因是当前 UI 需要“写入绝对目标值”和“恢复连接时原值”。程序改写已知字段，再调用对应 `OnRep` 并使用 Getter 回读，行为更可控且可逆。

### 13.3 捕获作弊函数的 Shipping 桩

当前 EXE 中两个原生实现经过精确字节检查：

| 函数 | 实现 RVA | 字节 | 含义 |
|---|---:|---|---|
| `CaptureSuccessAlways` | `0x00B81380` | `C2 00 00` | 立即返回，不改变状态 |
| `IsCaptureSuccessAlways` | `0x00B81520` | `B0 01 C3` | `AL=1` 后返回，即恒真 |

因此“函数存在于 dump”不等于“Shipping 中仍有完整逻辑”。`UPalDebugSetting::bIsCaptureSuccessAlways` 也确实位于 `+0x171`，但当前工具的有效捕获实现不依赖这个字段或上述 Cheat UFunction。

### 13.4 Pal 自带时间命令与 UE 全局时间倍率的区别

`UPalCheatManager` 还反射出 `SetPalWorldTimeScale(float)`、`AddGameTime_Hours`、`AddGameTime_Minutes`、`TimeStopForBP` 等命令；`UPalDebugSetting` 也有 `DebugRate_PalWorldTime (+0x15C)`。

这些更接近 Pal 的昼夜/世界时钟调试层。当前工具实现的是 UE5 原生 `GlobalTimeDilation`，影响整个世界的 Delta Time 消费者，不应与“只加快昼夜时钟”混为一谈。Pal 专用世界时钟倍率尚未作为本工具功能验证。

## 14. 各机制的具体内存与调用链

### 14.1 玩家攻击倍率

状态：**运行时已验证**。

```text
BP_PalOptionSubsystem_C instance
  + 0x360  FPalOptionWorldSettings OptionWorldSettings
  + 0x038  float PlayerDamageRateAttack
  = 0x398  live attack multiplier
```

相关字段：

| 字段 | 对象内偏移 | 用途 |
|---|---:|---|
| `OptionWorldSettings` | `0x360` | 当前世界设置 |
| `OptionWorldSettingsCache` | `0x568` | 缓存副本，仅用于合理性/状态观察 |
| `PlayerDamageRateAttack` | 结构内 `0x38` | 玩家攻击倍率 |
| 活动攻击倍率 | `0x398` | 实际写入位置 |
| 缓存攻击倍率 | `0x5A0` | 不写入 |
| `bIsMultiplay` | `0x418` | 单机守卫 |
| `bIsPvP` | `0x419` | PvP 守卫 |

写入流程：只读重验证 → 打开临时写句柄 → 写 4 字节 float → 关闭写句柄 → 只读重验证与逐位回读。旧 UI 的倍率上限 `20` 已取消；输入只要求是大于 0 的有限 IEEE-754 `float`。极端数值仍可能导致游戏物理或计算不稳定。

### 14.2 跳跃与移动倍率

状态：**运行时已验证**。

反射链：

```text
UPalCharacterMovementComponent
  SetJumpZVelocityMultiplier(FName, float)
  SetWalkSpeedMultiplier(FName, float)
  SetSwimSpeedMultiplier(FName, float)
  GetJumpZVelocityMultiplier() -> float
  GetWalkSpeedMultiplier()     -> float
  GetSwimSpeedMultiplier()     -> float
```

Pal 组件内部存在：

- `WalkSpeedMultiplierMap`：`+0x17B0`；
- `JumpZVelocityMultiplierMap`：`+0x1800`；
- `SwimSpeedMultiplierMap`：`+0x1860`。

程序不直接改写这些 `TMap`，而是调用官方 Setter。这样由游戏自身处理容器和最终派生速度。桥使用独立 FName 键，恢复时把该键对应倍率设回 `1.0`；它不会清除游戏其他系统已经写入的倍率键。

### 14.3 玩家飞行模式

状态：**运行时已验证**。

```text
APalPlayerController::StartFlyToServer()
APalPlayerController::EndFlyToServer()
```

调用后外部和桥都会回读 `UCharacterMovementComponent::MovementMode`。值 `5` 表示 Flying。桥首次切换时记录连接状态，恢复时选择 Start 或 End 回到原状态。

### 14.4 当前选中队伍帕鲁与复活

状态：函数链 **反射/静态已验证**；当时没有有效选中槽位，真实复活行为 **未验证**。

查询链：

```text
UPalUtility::GetOtomoHolderComponent(PlayerController)
  -> UPalOtomoHolderComponentBase
     -> GetSelectedOtomoID()                         // 要求 0..31
     -> GetOtomoIndividualHandle(slot)
        -> UPalIndividualCharacterHandle
           -> TryGetIndividualParameter()
           -> TryGetIndividualActor()                // 可为空
              -> UPalIndividualCharacterParameter::IsDead()
```

复活链：

```text
SelectedParameter::FullRecoveryHP()
SelectedParameter::IsDead() 回读
若仍死亡且 SelectedActor 有效：
  APalCharacter::GetCharacterParameterComponent()
    -> UPalCharacterParameterComponent::ReviveFromDying()
  再次 FullRecoveryHP()
  再次 IsDead() 回读
```

只有最终 `IsDead == false` 才返回 `Revived=true`；否则返回 `ReviveDidNotComplete`。

### 14.5 取消角色摔落伤害

状态：**运行时已验证**。

```text
UPalUtility::GetPalDebugSetting()
  -> UPalDebugSetting instance
  -> 若 Shipping 返回空，则验证并使用 Default__PalDebugSetting CDO
UPalDebugSetting + 0x17C -> bool bIsDisableFallDamage
```

桥记录首次修改前的字节值，写后重新执行完整扩展状态查询并核对。

### 14.6 当前可用属性点

状态：**运行时已验证**。

```text
APalCharacter::GetCharacterParameterComponent()
  -> UPalCharacterParameterComponent::GetIndividualParameter()
     -> UPalIndividualCharacterParameter
        + 0x3D0 SaveParameter
        + 0x174 UnusedStatusPoint
        = 0x544 uint16
```

写入后调用：

```text
UPalIndividualCharacterParameter::OnRep_SaveParameter()
UPalIndividualCharacterParameter::GetUnusedStatusPoint()
```

输入范围为 `0..65535`，由真实底层 `uint16` 决定，不是 UI 人工限制。

### 14.7 取消属性加点最大值限制

状态：**运行时已验证**。

```text
UPalUtility::GetGameSetting(PlayerController)
  -> UPalGameSetting
  + 0x1CCC int32 MaxUseablePoint_SumStatusPointAndExStatusPoint_PerParameter
```

“取消限制”把值设为 `2147483647`，即 `int32` 技术上限，而不是不存在任何底层类型上限。桥保存并可恢复连接时原值。

### 14.8 科技点与古代科技点

状态：**运行时已验证**。

```text
UPalUtility::GetLocalTechnologyData(PlayerController)
  -> UPalTechnologyData
     + 0x150 int32 TechnologyPoint
     + 0x154 int32 bossTechnologyPoint
```

写入后分别调用：

```text
OnRep_TechnologyPoint()
OnRep_BossTechnologyPoint()
GetTechnologyPoints()
GetBossTechnologyPoints()
```

输入范围为非负 `int32`。主程序保存连接时原值，默认在退出前恢复。

### 14.9 帕鲁球捕获必中

状态：开关和参数拦截路径 **反射/运行时结构已验证**；验证期间未实际投球，真实捕获事件命中 **未验证**。

桥在启动时验证并缓存：

```text
GObjects[0x6822]
  -> Function Pal.PalCaptureJudgeObject.CaptureResult_ToALL
  -> Outer == GObjects[0x09BB] PalCaptureJudgeObject UClass
```

当捕获开关启用且 `ProcessEvent` 的 UFunction 指针精确等于该对象时，在原分发前执行：

```text
Result.IsSuccess         = true
Result.TestSuccessCount  = 3
Result.FailedCaptureType = 0
CaptureOverrideCount++
```

匹配依据是经过验证的 UFunction 指针，不是函数名字符串或任意参数扫描。SEH 保护保证参数布局异常时仍继续原始 `ProcessEvent`。

### 14.10 UE5 全局 Tick / 游戏速度倍率

状态：**运行时已验证**。

调用链：

```text
UWorld::K2_GetWorldSettings()
UGameplayStatics::GetGlobalTimeDilation(World)
UGameplayStatics::SetGlobalTimeDilation(World, Target)
```

直接校验字段：

| `AWorldSettings` 字段 | 偏移 |
|---|---:|
| `TimeDilation` | `0x3C8` |
| `MinGlobalTimeDilation` | `0x3D4` |
| `MaxGlobalTimeDilation` | `0x3D8` |

设置前要求目标在当前世界的引擎范围内；设置后要求 GameplayStatics Getter 与 `AWorldSettings.TimeDilation` 位级一致。已验证机器上的范围为 `0.0001..20`。这个 `20` 是当前 `AWorldSettings` 的引擎有效上限，不是已取消的攻击倍率 UI 上限。

## 15. 40 个关键 UFunction 索引与使用状态

| 索引 | Owner | UFunction | 状态/用途 |
|---:|---|---|---|
| `0x23DC` | `PalCharacter` | `GetCharacterParameterComponent` | 执行：玩家参数、复活链 |
| `0x2690` | `PalPlayerController` | `EndFlyToServer` | 执行：关闭/恢复飞行 |
| `0x2781` | `PalPlayerController` | `StartFlyToServer` | 执行：开启/恢复飞行；其 FName 也作为倍率键 |
| `0x2DAE` | `PalCharacterMovementComponent` | `GetJumpZVelocityMultiplier` | 执行：回读 |
| `0x2DB5` | `PalCharacterMovementComponent` | `GetSwimSpeedMultiplier` | 执行：回读 |
| `0x2DB8` | `PalCharacterMovementComponent` | `GetWalkSpeedMultiplier` | 执行：回读 |
| `0x2E0F` | `PalCharacterMovementComponent` | `SetJumpZVelocityMultiplier` | 执行 |
| `0x2E20` | `PalCharacterMovementComponent` | `SetSwimSpeedMultiplier` | 执行 |
| `0x2E26` | `PalCharacterMovementComponent` | `SetWalkSpeedMultiplier` | 执行 |
| `0x2E3F` | `PalCharacterParameterComponent` | `GetIndividualParameter` | 执行 |
| `0x2E86` | `PalCharacterParameterComponent` | `ReviveFromDying` | 已实现，真实复活未触发验证 |
| `0x311A` | `PalIndividualCharacterHandle` | `TryGetIndividualActor` | 执行：可选 Actor |
| `0x311B` | `PalIndividualCharacterHandle` | `TryGetIndividualParameter` | 执行 |
| `0x3134` | `PalIndividualCharacterParameter` | `FullRecoveryHP` | 已实现，真实复活未触发验证 |
| `0x3193` | `PalIndividualCharacterParameter` | `GetUnusedStatusPoint` | 执行：回读 |
| `0x31A5` | `PalIndividualCharacterParameter` | `IsDead` | 执行：复活判定 |
| `0x31CF` | `PalIndividualCharacterParameter` | `OnRep_SaveParameter` | 执行：属性点通知 |
| `0x3678` | `PalOtomoHolderComponentBase` | `GetOtomoIndividualHandle` | 执行 |
| `0x367C` | `PalOtomoHolderComponentBase` | `GetSelectedOtomoID` | 执行 |
| `0x368F` | `PalOtomoHolderComponentBase` | `IsDeadSelectedOtomo` | 归属已验证，当前主链未调用 |
| `0x3BBE` | `PalTechnologyData` | `GetBossTechnologyPoints` | 执行：回读 |
| `0x3BC6` | `PalTechnologyData` | `GetTechnologyPoints` | 执行：回读 |
| `0x3BD4` | `PalTechnologyData` | `OnRep_BossTechnologyPoint` | 执行 |
| `0x3BD5` | `PalTechnologyData` | `OnRep_TechnologyPoint` | 执行 |
| `0x3E7C` | `PalUtility` | `GetGameSetting` | 执行 |
| `0x3EA3` | `PalUtility` | `GetLocalTechnologyData` | 执行 |
| `0x3EC9` | `PalUtility` | `GetOtomoHolderComponent` | 执行 |
| `0x3ED0` | `PalUtility` | `GetPalCheatManager` | 执行：可用性/诊断 |
| `0x3ED1` | `PalUtility` | `GetPalDebugSetting` | 执行 |
| `0x6822` | `PalCaptureJudgeObject` | `CaptureResult_ToALL` | 精确 `ProcessEvent` 拦截 |
| `0x6823` | `PalCaptureJudgeObject` | `ChallengeCapture` | 归属已验证，未调用 |
| `0x6824` | `PalCaptureJudgeObject` | `ChallengeCapture_ToServer` | 归属已验证，未调用 |
| `0x68A2` | `PalCheatManager` | `AddBossTechnologyPoints` | 归属已验证，未调用 |
| `0x68A4` | `PalCheatManager` | `AddExStatusPoint` | 归属已验证，未调用 |
| `0x68B3` | `PalCheatManager` | `AddTechnologyPoints` | 归属已验证，未调用 |
| `0x68C8` | `PalCheatManager` | `CaptureSuccessAlways` | Shipping 空桩 |
| `0x69A3` | `PalCheatManager` | `IsCaptureSuccessAlways` | 诊断调用；Shipping 恒真桩 |
| `0x81B9` | `GameplayStatics` | `GetGlobalTimeDilation` | 执行：回读 |
| `0x81F6` | `GameplayStatics` | `SetGlobalTimeDilation` | 执行 |
| `0x877C` | `World` | `K2_GetWorldSettings` | 执行 |

每个函数在桥加载前或命令执行前至少校验 GObjects 索引与 Owner；外部扫描阶段还读取 `UFunction + 0xD8` 并确认其原生入口位于主模块。

## 16. 恢复模型与生命周期

### 16.1 原值的捕获位置

| 类别 | 原值来源 | 恢复方式 |
|---|---|---|
| 攻击倍率 | 外部连接时活动 Option 字段 | 外部临时写句柄写回并回读 |
| 飞行 | 连接时 `MovementMode == 5` | Start/End UFunction 回到原状态 |
| 移动倍率 | 桥自己的 FName 键视为中性 `1.0` | 三个 Setter 设回 `1.0` |
| 摔落伤害 | 桥首次修改前读取 DebugSetting | 写回字节并完整回读 |
| 属性加点上限 | 桥首次修改前读取 GameSetting | 写回原 `int32` |
| 捕获必中 | 桥首次修改前读取内部原子开关 | 恢复原开关；DLL 卸载后拦截自然失效 |
| 全局时间倍率 | 桥首次修改前 GameplayStatics Getter | Setter 写回并双路径回读 |
| 可用属性点 | 会话首次扩展查询 | 主程序退出前写回字段、OnRep、Getter 回读 |
| 科技/古代科技点 | 会话首次扩展查询 | 主程序退出前写回字段、OnRep、Getter 回读 |

### 16.2 为什么分为“临时机制”和“进度数据”

- 临时机制由 DLL 自己持有原值，即使 UI 只要求卸载桥，也会尝试恢复或因卸钩而失效。
- 属性点和科技点可能参与存档。它们的原值保存在外部 `AttackSession`，默认在关闭程序前恢复；只有用户明确取消“关闭程序时恢复本次修改”才会保留目标值。

如果游戏在恢复前保存或进程异常退出，进度数据可能出现与预期不同的持久化结果。因此它们不能被视为和纯临时倍率完全相同的风险等级。

### 16.3 Shutdown 与异常清理

`Shutdown` 的设计优先级是“必须到达卸钩路径”：

1. 若保存了最后一个 Option 子系统地址，先尽力恢复桥状态；
2. 即使玩家正重生或世界切换使恢复失败，Hook 在命令返回后仍会移除；
3. 若管道意外断开，工作线程会尝试自行提交清理请求；
4. 如果清理请求无法进入游戏线程，则直接恢复 `ProcessEvent` 原字节；
5. 外部客户端确认卸钩后执行远程 `FreeLibrary`。

直接卸钩能保护代码完整性，但在世界链不可用时不保证所有临时字段都已恢复；这也是 UI 尽量在稳定世界状态下主动“恢复全部”的原因。

## 17. 运行时验证记录与边界

### 17.1 2026-08-22 固定构建验证

| 检查项 | 结果 |
|---|---|
| C# 与原生构建 | 成功，0 警告、0 错误 |
| 协议 ABI | Request `44`，Response `200` |
| 只读扫描 | 唯一目标进程，GObjects 数量 `578184` |
| 反射函数 | 40 个 UFunction 通过 Owner/UClass 校验 |
| 单机守卫 | `bIsMultiplay=false`，`bIsPvP=false` |
| 攻击倍率限制 | 旧 UI 最大值 20 已移除；读到既有值 `2000`，未被本轮测试改写 |
| 跳跃/移动 | 倍率 `1 -> 1.01 -> 1`；`JumpZVelocity 700 -> 707 -> 700` |
| 飞行 | `MovementMode 1 -> 5 -> 1`；`false -> true -> false` |
| 摔落伤害 | `false -> true -> false` |
| 可用属性点 | `1 -> 2 -> 1`，字段、OnRep 和 Getter 一致 |
| 属性单项上限 | `50 -> 2147483647 -> 50` |
| 科技点 | `123 -> 124 -> 123` |
| 古代科技点 | `14 -> 15 -> 14` |
| 捕获开关 | `false -> true -> false`；Cheat 函数确认是 Shipping 桩 |
| 捕获实际事件 | 未投球，`CaptureOverrideCount=0`；不能宣称真实命中已验证 |
| 全局时间倍率 | `1 -> 1.01 -> 1`；引擎范围 `0.0001..20`，Getter 与字段一致 |
| 队伍帕鲁 | Holder 可达，但没有有效选中槽位；真实复活未执行 |
| 清理 | 每次验证后桥 DLL 已卸载，游戏进程保持响应 |

### 17.2 2026-08-23 文档复核

- 协议尺寸命令再次通过：Request `44`，Response `200`；
- 只读 `--probe` 返回目标进程数为 `0`；
- 因此本文没有把任何功能标记为“2026-08-23 再次运行时验证”。

### 17.3 不能从当前证据推出的结论

- 不能证明其他 Steam build 的索引、RVA、字段偏移相同；
- 不能证明联机、专用服务器或 PvP 下这些调用安全或有效；程序会主动拒绝这些环境；
- 不能证明当前复活链已对真实死亡且选中的队伍帕鲁完成行为验证；
- 不能证明捕获拦截已在真实投球事件中命中；目前只验证了开关、函数指针和参数布局；
- 不能把 `UPalCheatManager` 中所有反射命令都视为 Shipping 可用；两个捕获函数已经证明是桩，其他未调用命令也需要逐个验证；
- 不能把 `GlobalTimeDilation` 等同于 Pal 专用昼夜倍率；它是 UE 世界级 Delta Time 缩放。

## 18. 版本升级时的重新定位流程

游戏更新后应把旧配置视为无效，按以下顺序重建证据：

1. 记录新 EXE 路径、版本和 SHA-256；
2. 对新构建重新生成 GObjects、带属性 dump、CppSDK、usmap 和 IDA 映射；
3. 重新定位 `GObjects`、`GNames`、`AppendString`、`GWorld`、`ProcessEvent` 与虚表索引；
4. 比较 `UObject / UStruct / UClass / UFunction / TUObjectArray` 基础布局；
5. 重找所有 Pal 类、CDO 和 UFunction 索引；
6. 重新确认每个 UFunction 的 Owner 和参数结构大小；
7. 重新确认活动 `BP_PalOptionSubsystem_C` 大小、设置字段和 Outer 世界链；
8. 重新检查 `ProcessEvent` prologue，禁止沿用旧补丁字节；
9. 重新反汇编 Cheat UFunction，不能根据函数名假设实现存在；
10. 同步修改 C# `TargetProfile.cs` 与 C++ `bridge.cpp` 中重复的固定常量；
11. 先跑只读 probe，再跑最小幅度的可逆写入/回读/恢复测试；
12. 最后检查原始 `ProcessEvent` 字节、桥模块卸载状态和游戏响应性。

任何一步不一致都应阻止写入，而不是尝试“容错猜测”新偏移。

## 19. 关键实现限制与改进方向

### 19.1 当前限制

- 固定构建常量在 C# 和 C++ 两处重复维护，升级时存在同步风险；
- 游戏线程通过主窗口线程识别，是当前构建验证过的实现假设，不是 UE 的通用保证；
- 移动倍率恢复的是桥专用键的中性值 `1.0`，不是捕获并重放全部倍率 Map；
- 桥 DLL 哈希被计算但未与固定白名单比较；
- 捕获行为与真实帕鲁复活仍缺少特定游戏状态下的端到端验证；
- 进度字段在游戏保存时可能持久化，异常退出前无法保证外部会话完成恢复；
- `GNames` 已定位但当前扫描器没有实现名字池回退搜索，主要依赖固定索引和结构指纹。

### 19.2 可选改进

- 从一份机器可读 profile 生成 C# 与 C++ 常量，消除双份偏移；
- 给桥 DLL 增加编译期 SHA-256 白名单或签名验证；
- 增加由 UE Tick/TaskGraph 明确调度的游戏线程执行器，替代窗口线程推断；
- 对每个修改项维护独立事务日志与恢复结果；
- 在可控测试存档中补齐“死亡选中帕鲁复活”和“真实投球捕获”的端到端测试；
- 增加仅诊断的名字池解析器，用于版本迁移时按完整名称重新发现索引，但仍保留 Owner/CDO/布局校验。

## 20. 证据文件索引

本文结论可从以下公开项目文件复核：

- [`TargetProfile.cs`](../src/PalworldAttackLab/TargetProfile.cs)：固定构建、RVA、对象索引、字段偏移和协议版本；
- [`UnrealReflectionScanner.cs`](../src/PalworldAttackLab/UnrealReflectionScanner.cs)：GObjects 解析、对象/类/函数/世界/玩家链校验；
- [`ProcessMemory.cs`](../src/PalworldAttackLab/ProcessMemory.cs)：只读与临时写句柄边界；
- [`AttackSession.cs`](../src/PalworldAttackLab/AttackSession.cs)：会话状态、修改和恢复语义；
- [`BridgeClient.cs`](../src/PalworldAttackLab/BridgeClient.cs)：DLL 加载、命名管道、协议验证和卸载；
- [`BridgeProtocol.cs`](../src/PalworldAttackLab/BridgeProtocol.cs)：C# 协议定义；
- [`protocol.h`](../native/PalworldMechanicsBridge/protocol.h)：原生协议定义和 ABI 静态断言；
- [`bridge.cpp`](../native/PalworldMechanicsBridge/bridge.cpp)：游戏线程执行、反射调用、捕获拦截、恢复和 Hook 生命周期；

初始分析还使用了本地生成的 `OffsetsInfo.json`、GObjects dump、CppSDK、usmap 和 IDA 映射。它们包含大量游戏派生数据，因此被 `.gitignore` 明确排除，不随公开源码发布。文中保留的是经源码实现和运行时校验归纳后的必要布局、索引与 RVA。

## 21. 术语速查

| 术语 | 本文含义 |
|---|---|
| RVA | 相对虚拟地址；需加当前模块基址得到绝对地址 |
| GObjects | UE 全局 UObject 注册表，当前为分块 `TUObjectArray` |
| GNames | UE 名字池相关全局入口；当前程序不以它作为主定位路径 |
| FName | 8 字节名字句柄：ComparisonIndex + Number |
| CDO | Class Default Object，类默认对象；静态 Blueprint 函数调用载体之一 |
| Outer | UObject 所属/包含关系指针；UFunction 的 Outer 通常是拥有者 UClass |
| UFunction | UE 反射函数描述对象，包含参数元数据和原生执行入口 |
| ProcessEvent | UObject 的统一反射分发入口 |
| OnRep | 复制字段变化后的通知函数；本工具在直接改字段后显式调用相关 OnRep |
| Shipping 桩 | 反射声明仍在，但发布构建的原生实现已被替换为空操作或常量返回 |
| 回读 | 修改后通过独立 Getter 或直接字段再次读取，确认实际状态 |
| 恢复 | 写回连接时原值，或将桥自己的中性倍率键恢复为 `1.0` |
