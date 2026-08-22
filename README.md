# Palworld UE5 Mechanics Lab

面向 Palworld Windows x64 单机测试环境的 UE5 运行时反射与机制实验工具。项目由一个 .NET 8 WinForms 控制端和一个轻量原生桥组成，可在严格固定的游戏构建上检查对象、调用反射函数，并对若干单机机制执行可回读、可恢复的测试修改。

> [!IMPORTANT]
> 本仓库只包含源码和原创技术文档，不包含游戏文件、游戏资源、反射 dump、生成 SDK、第三方 Dumper、EXE、DLL 或调试符号。它不实现反作弊绕过，只允许对明确支持的单机、非 PvP 进程执行写入。

## 功能

| 类别 | 能力 |
|---|---|
| 玩家数值 | 修改攻击倍率，取消旧 UI 的 20 倍人为上限 |
| 移动 | 修改跳跃、步行和游泳倍率 |
| 飞行 | 检查、开启和关闭玩家飞行模式 |
| 队伍帕鲁 | 查询并尝试复活当前选中的队伍帕鲁 |
| 伤害规则 | 开关玩家摔落伤害 |
| 属性成长 | 修改可用属性点并提升单项属性加点上限 |
| 科技 | 修改科技点和古代科技点 |
| 捕获 | 在捕获结果反射调用处覆盖成功结果并统计命中次数 |
| 世界时间 | 修改 UE5 `GlobalTimeDilation`，即世界级 Tick/游戏速度倍率 |
| 恢复 | 保存连接原值，一键恢复并在退出时清理临时状态 |

## 支持的目标构建

当前 profile 只支持以下固定构建：

| 项目 | 值 |
|---|---|
| 进程 | `Palworld-Win64-Shipping.exe` |
| SHA-256 | `FE3C15064524BAE1947852467C4F92BC22469ACC033A3D3C8031EAB4324E41E8` |
| Steam build ID | `24575825` |
| Unreal Engine | `5.1.1-0+++UE5+Release-5.1-Pal` |
| 平台 | Windows x64 |

安装目录不写死。程序从目标进程读取实际可执行文件路径，再校验文件名和 SHA-256。游戏更新造成哈希、RVA、对象索引或字段布局变化时，程序会拒绝连接，必须重新生成和审查 profile。

## 安全边界

连接和每次写入前都会执行多层校验：

- 目标进程必须恰好有一个实例；
- 可执行文件名和 SHA-256 必须与固定 profile 一致；
- `GObjects`、`GWorld`、关键 UClass/CDO、活动对象和本地玩家链必须通过结构校验；
- 40 个关键 UFunction 必须属于预期 Owner/UClass；
- 活动世界中的 `bIsMultiplay` 与 `bIsPvP` 必须同时为 `false`；
- UI 默认只读，用户必须主动勾选单机测试写入确认；
- 临时机制保存原值并提供显式恢复；桥卸载前恢复 Hook 原字节。

此工具会读取目标进程内存、短暂加载本仓库构建的桥 DLL，并临时挂接 `UObject::ProcessEvent`。请只在你拥有并控制的离线测试环境和可备份存档上使用。

## 架构

```text
WinForms / CLI
      |
      v
AttackSession + UnrealReflectionScanner
      |  只读扫描 / 有限直接写入
      +-------------------------------> Palworld 进程内存
      |
      v
BridgeClient -- named pipe v3 --> PalworldMechanicsBridge.dll
                                      |
                                      v
                           游戏线程上的 ProcessEvent
                                      |
                                      v
                    UE5 UFunction / Palworld 业务对象
```

- C# 控制端负责进程识别、哈希校验、`GObjects`/`GWorld` 扫描、UI、协议和恢复状态；
- 原生桥负责把需要反射的请求切换到游戏线程，并调用经过 Owner 校验的 UFunction；
- 攻击倍率是活动 `UPalOptionSubsystem` 上的受限直接字段写入；
- 移动、飞行、复活、OnRep、捕获和时间倍率通过 `ProcessEvent` 执行；
- 命名管道协议使用固定 magic、版本、PID、模块基址和 nonce 防止串接错误会话。

完整的对象布局、GObjects 分块算法、ProcessEvent 调用方式、作弊管理器分析和 40 个关键函数索引见：

- [Palworld UE5 单机机制测试器：设计层级、内存架构与运行原理](docs/Palworld_UE5_Mechanics_Lab_Architecture.md)

## 仓库结构

```text
.
├─ src/PalworldAttackLab/          # .NET 8 WinForms 控制端
├─ native/PalworldMechanicsBridge/ # C++20 进程内桥和共享协议
├─ docs/                            # 架构与逆向分析文档
├─ .gitignore                       # 排除 dump、依赖和所有构建产物
└─ README.md
```

以下内容有意不进入仓库：

- `reflection-dump/`、CppSDK、GObjects dump、`.usmap`、`.idmap`；
- `third_party/`、`tools/` 和本地 Dumper 加载辅助程序；
- `bin/`、`obj/`、`build/`、`dist/`、`artifacts/`；
- DLL、EXE、PDB、LIB、OBJ、日志、存档和游戏资源。

## 构建要求

- Windows 10/11 x64；
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)；
- Visual Studio 2022 或 Build Tools，安装“使用 C++ 的桌面开发”；
- CMake 3.20 或更高版本。

项目不依赖 NuGet 第三方包。原生桥只使用 Windows SDK 和 C++ 标准库。

## 从源码构建

在仓库根目录运行：

```powershell
cmake -S .\native\PalworldMechanicsBridge `
      -B .\native\PalworldMechanicsBridge\build `
      -A x64

cmake --build .\native\PalworldMechanicsBridge\build `
      --config Release

dotnet build .\src\PalworldAttackLab\PalworldAttackLab.csproj `
      -c Release
```

原生桥会生成到 `native/PalworldMechanicsBridge/bin/Release/`。C# 项目检测到该文件后会把它复制到输出目录。

生成框架依赖的单文件发布目录：

```powershell
dotnet publish .\src\PalworldAttackLab\PalworldAttackLab.csproj `
      -c Release `
      -r win-x64 `
      --self-contained false `
      -p:PublishSingleFile=true `
      -o .\dist\PalworldAttackLab-win-x64
```

所有生成目录都已被 `.gitignore` 排除。

## 使用

1. 启动受支持构建并进入已加载完成的本地单机世界；
2. 运行构建出的 `PalworldAttackLab.exe`；
3. 等待只读扫描和反射校验完成；
4. 需要修改时，勾选“单机测试写入确认”；
5. 使用对应页签执行操作；
6. 结束测试前点击“恢复全部”，再正常关闭程序。

诊断命令示例：

```powershell
PalworldAttackLab.exe --probe
PalworldAttackLab.exe --protocol-size
PalworldAttackLab.exe --probe-bridge --single-player-test-confirmed
PalworldAttackLab.exe --verify-write-restore --single-player-test-confirmed
PalworldAttackLab.exe --verify-movement-write-restore --single-player-test-confirmed
PalworldAttackLab.exe --verify-fly-toggle-restore --single-player-test-confirmed
PalworldAttackLab.exe --verify-fall-toggle-restore --single-player-test-confirmed
PalworldAttackLab.exe --verify-status-points-write-restore --single-player-test-confirmed
PalworldAttackLab.exe --verify-status-limit-toggle-restore --single-player-test-confirmed
PalworldAttackLab.exe --verify-technology-write-restore --single-player-test-confirmed
PalworldAttackLab.exe --verify-capture-toggle-restore --single-player-test-confirmed
PalworldAttackLab.exe --verify-time-dilation-write-restore --single-player-test-confirmed
```

只有 `--probe` 和 `--protocol-size` 是纯只读/本地结构检查。带 `--single-player-test-confirmed` 的验证命令会执行小幅写入、回读和恢复。

## 已验证范围

在上述固定构建上完成过以下检查：

- C# 与原生项目编译成功，协议 v3 ABI 为 Request `44` / Response `200` 字节；
- GObjects、玩家链和 40 个 UFunction 的运行时归属校验通过；
- 攻击、跳跃、移动、飞行、摔落伤害、属性点、属性上限、科技点和全局时间均完成写入、回读、恢复；
- 官方 `CaptureSuccessAlways`/`IsCaptureSuccessAlways` 在该 Shipping 构建中分别为空操作和恒真返回桩；
- 捕获结果拦截开关已验证，但尚未在真实投球事件中完成端到端命中测试；
- 队伍帕鲁对象链已验证，但当时没有死亡且已选中的帕鲁，因此真实复活仍未端到端验证。

## 版本迁移

不要把当前偏移套用到其他构建。迁移时至少需要重新确认：

1. 游戏 EXE SHA-256；
2. `GObjects`、`GNames`、`GWorld`、`ProcessEvent` RVA；
3. UObject、UStruct、UClass、UFunction 和 TUObjectArray 布局；
4. Palworld 业务类、CDO、UFunction 索引与参数结构；
5. ProcessEvent 原始 prologue；
6. C# `TargetProfile.cs` 与 C++ `bridge.cpp` 中的固定常量。

任何校验不一致都应阻止写入，不应猜测偏移。

## 声明

本项目是非官方、非商业的本地单机研究工具，与 Pocketpair、Epic Games 或 Valve 无关联。Palworld、Unreal Engine、Steam 及相关名称和商标归各自权利人所有。请遵守适用的软件许可、平台规则和当地法律。
