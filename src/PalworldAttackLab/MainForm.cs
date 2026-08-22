using System.Drawing;
using System.Globalization;

namespace PalworldAttackLab;

internal sealed class MainForm : Form
{
    private readonly Label _statusValue = ValueLabel();
    private readonly Label _targetValue = ValueLabel();
    private readonly Label _reflectionValue = ValueLabel();
    private readonly Label _bridgeValue = ValueLabel();

    private readonly Label _attackObjectValue = ValueLabel();
    private readonly Label _attackAddressValue = ValueLabel();
    private readonly Label _attackCurrentValue = ValueLabel();
    private readonly Label _attackOriginalValue = ValueLabel();

    private readonly Label _playerValue = ValueLabel();
    private readonly Label _movementRawValue = ValueLabel();
    private readonly Label _movementMultiplierValue = ValueLabel();

    private readonly Label _flyingValue = ValueLabel();
    private readonly Label _palValue = ValueLabel();
    private readonly Label _extendedObjectsValue = ValueLabel();
    private readonly Label _fallDamageValue = ValueLabel();
    private readonly Label _statusPointsValue = ValueLabel();
    private readonly Label _statusPointLimitValue = ValueLabel();
    private readonly Label _technologyValue = ValueLabel();
    private readonly Label _captureValue = ValueLabel();
    private readonly Label _timeDilationValue = ValueLabel();

    private readonly TextBox _attackInput = MultiplierBox("1");
    private readonly TextBox _jumpInput = MultiplierBox("1");
    private readonly TextBox _moveInput = MultiplierBox("1");
    private readonly TextBox _statusPointsInput = IntegerBox("0");
    private readonly TextBox _technologyInput = IntegerBox("0");
    private readonly TextBox _bossTechnologyInput = IntegerBox("0");
    private readonly TextBox _timeDilationInput = MultiplierBox("1");

    private readonly CheckBox _enableWrites = new()
    {
        AutoSize = true,
        Text = "我确认目标是当前单机测试进程，并允许本次机制/点数写入及加载游戏线程桥接 DLL",
        ForeColor = Color.FromArgb(165, 65, 35)
    };

    private readonly CheckBox _restoreOnExit = new()
    {
        AutoSize = true,
        Text = "关闭程序时恢复本次修改（包括点数与全局时间倍率；桥接开关在卸载时始终清理）",
        Checked = true
    };

    private readonly Button _attachButton = new() { Text = "扫描并连接", AutoSize = true };
    private readonly Button _refreshButton = new() { Text = "只读刷新", AutoSize = true, Enabled = false };
    private readonly Button _restoreAllButton = new() { Text = "恢复全部", AutoSize = true, Enabled = false };
    private readonly Button _applyAttackButton = new() { Text = "应用攻击倍率", AutoSize = true, Enabled = false };
    private readonly Button _applyMovementButton = new() { Text = "应用跳跃 / 移动倍率", AutoSize = true, Enabled = false };
    private readonly Button _flyOnButton = new() { Text = "开启飞行", AutoSize = true, Enabled = false };
    private readonly Button _flyOffButton = new() { Text = "关闭飞行", AutoSize = true, Enabled = false };
    private readonly Button _queryPalButton = new() { Text = "检查当前选中帕鲁", AutoSize = true, Enabled = false };
    private readonly Button _revivePalButton = new() { Text = "复活当前选中帕鲁", AutoSize = true, Enabled = false };
    private readonly Button _queryExtendedButton = new() { Text = "检查扩展机制状态", AutoSize = true, Enabled = false };
    private readonly Button _fallDamageOffButton = new() { Text = "取消摔落伤害", AutoSize = true, Enabled = false };
    private readonly Button _fallDamageOnButton = new() { Text = "恢复摔落伤害", AutoSize = true, Enabled = false };
    private readonly Button _applyStatusPointsButton = new() { Text = "写入可用属性点", AutoSize = true, Enabled = false };
    private readonly Button _removeStatusLimitButton = new() { Text = "取消属性加点上限", AutoSize = true, Enabled = false };
    private readonly Button _restoreStatusLimitButton = new() { Text = "恢复属性加点上限", AutoSize = true, Enabled = false };
    private readonly Button _applyTechnologyButton = new() { Text = "写入科技点", AutoSize = true, Enabled = false };
    private readonly Button _captureOnButton = new() { Text = "开启帕鲁球必中", AutoSize = true, Enabled = false };
    private readonly Button _captureOffButton = new() { Text = "关闭帕鲁球必中", AutoSize = true, Enabled = false };
    private readonly Button _queryTimeDilationButton = new() { Text = "查询当前倍率", AutoSize = true, Enabled = false };
    private readonly Button _applyTimeDilationButton = new() { Text = "应用全局时间倍率", AutoSize = true, Enabled = false };
    private readonly Button _restoreTimeDilationButton = new() { Text = "恢复连接时倍率", AutoSize = true, Enabled = false };

    private readonly TextBox _log = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        Font = new Font("Consolas", 9F),
        BackColor = Color.FromArgb(249, 249, 249)
    };

    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1_500 };
    private AttackSession? _session;
    private bool _busy;
    private bool _closing;

    public MainForm()
    {
        Text = "Palworld UE5 单机机制测试器 v4";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(980, 760);
        Size = new Size(1120, 860);
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Controls.Add(BuildLayout());

        _attachButton.Click += async (_, _) => await AttachAsync();
        _refreshButton.Click += async (_, _) => await RefreshAsync(showSuccess: true);
        _restoreAllButton.Click += async (_, _) => await RestoreAllAsync();
        _applyAttackButton.Click += async (_, _) => await ApplyAttackAsync();
        _applyMovementButton.Click += async (_, _) => await ApplyMovementAsync();
        _flyOnButton.Click += async (_, _) => await SetFlyingAsync(true);
        _flyOffButton.Click += async (_, _) => await SetFlyingAsync(false);
        _queryPalButton.Click += async (_, _) => await QuerySelectedPalAsync();
        _revivePalButton.Click += async (_, _) => await ReviveSelectedPalAsync();
        _queryExtendedButton.Click += async (_, _) => await QueryExtendedMechanicsAsync();
        _fallDamageOffButton.Click += async (_, _) => await SetFallDamageDisabledAsync(true);
        _fallDamageOnButton.Click += async (_, _) => await SetFallDamageDisabledAsync(false);
        _applyStatusPointsButton.Click += async (_, _) => await ApplyStatusPointsAsync();
        _removeStatusLimitButton.Click += async (_, _) => await SetStatusPointLimitRemovedAsync(true);
        _restoreStatusLimitButton.Click += async (_, _) => await SetStatusPointLimitRemovedAsync(false);
        _applyTechnologyButton.Click += async (_, _) => await ApplyTechnologyPointsAsync();
        _captureOnButton.Click += async (_, _) => await SetCaptureAlwaysAsync(true);
        _captureOffButton.Click += async (_, _) => await SetCaptureAlwaysAsync(false);
        _queryTimeDilationButton.Click += async (_, _) => await QueryTimeDilationAsync();
        _applyTimeDilationButton.Click += async (_, _) => await ApplyTimeDilationAsync();
        _restoreTimeDilationButton.Click += async (_, _) => await RestoreTimeDilationAsync();
        _enableWrites.CheckedChanged += (_, _) => UpdateButtons();
        _pollTimer.Tick += async (_, _) => await RefreshAsync(showSuccess: false);
        Shown += async (_, _) => await AttachAsync();
        FormClosing += OnFormClosing;
    }

    private Control BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 1,
            RowCount = 6
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 75F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new Panel { Dock = DockStyle.Top, Height = 64 };
        header.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "UE5 反射机制测试 · 单机限定",
            Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold),
            Location = new Point(0, 0)
        });
        header.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "固定校验进程路径、SHA-256、GObjects、GWorld、UClass/UFunction；多人或 PvP 状态拒绝操作。",
            ForeColor = Color.DimGray,
            Location = new Point(2, 38)
        });
        root.Controls.Add(header, 0, 0);

        var identityGroup = new GroupBox
        {
            Text = "目标与反射状态",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10)
        };
        TableLayoutPanel identity = MakeInfoGrid(112F);
        AddInfo(identity, 0, "状态", _statusValue);
        AddInfo(identity, 1, "目标", _targetValue);
        AddInfo(identity, 2, "反射入口", _reflectionValue);
        AddInfo(identity, 3, "线程桥接", _bridgeValue);
        identityGroup.Controls.Add(identity);
        root.Controls.Add(identityGroup, 0, 1);

        var authorizationGroup = new GroupBox
        {
            Text = "写入授权",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10)
        };
        var authorization = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };
        authorization.Controls.Add(_enableWrites);
        authorization.Controls.Add(_restoreOnExit);
        authorization.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "倍率没有 20 倍或其他人为上限；属性单项加点上限可改为 int32 技术上限。极端倍率或点数仍可能破坏游戏稳定性。",
            ForeColor = Color.DimGray,
            Margin = new Padding(3, 4, 3, 0)
        });
        authorizationGroup.Controls.Add(authorization);
        root.Controls.Add(authorizationGroup, 0, 2);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildAttackPage());
        tabs.TabPages.Add(BuildMovementPage());
        tabs.TabPages.Add(BuildFlyAndPalPage());
        tabs.TabPages.Add(BuildExtendedMechanicsPage());
        tabs.TabPages.Add(BuildTimeDilationPage());
        root.Controls.Add(tabs, 0, 3);

        var logGroup = new GroupBox { Text = "运行记录", Dock = DockStyle.Fill, Padding = new Padding(10) };
        logGroup.Controls.Add(_log);
        root.Controls.Add(logGroup, 0, 4);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(0, 8, 0, 0)
        };
        footer.Controls.AddRange([_attachButton, _refreshButton, _restoreAllButton]);
        root.Controls.Add(footer, 0, 5);
        return root;
    }

    private TabPage BuildAttackPage()
    {
        var page = new TabPage("攻击倍率") { Padding = new Padding(10), AutoScroll = true };
        var root = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        TableLayoutPanel info = MakeInfoGrid(112F);
        AddInfo(info, 0, "活动实例", _attackObjectValue);
        AddInfo(info, 1, "字段地址", _attackAddressValue);
        AddInfo(info, 2, "当前 / 缓存", _attackCurrentValue);
        AddInfo(info, 3, "连接原值", _attackOriginalValue);
        root.Controls.Add(info);
        root.Controls.Add(MakeInputRow("攻击倍率", _attackInput, "支持普通小数与科学计数法，例如 50、1e3、3.4e20。"));
        var buttons = ButtonRow();
        buttons.Controls.Add(_applyAttackButton);
        root.Controls.Add(buttons);
        page.Controls.Add(root);
        return page;
    }

    private TabPage BuildMovementPage()
    {
        var page = new TabPage("跳跃与移动") { Padding = new Padding(10), AutoScroll = true };
        var root = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        TableLayoutPanel info = MakeInfoGrid(112F);
        AddInfo(info, 0, "玩家链", _playerValue);
        AddInfo(info, 1, "原始字段", _movementRawValue);
        AddInfo(info, 2, "反射倍率", _movementMultiplierValue);
        root.Controls.Add(info);
        root.Controls.Add(MakeInputRow("跳跃高度倍率", _jumpInput, "调用 SetJumpZVelocityMultiplier(FName, float)。"));
        root.Controls.Add(MakeInputRow("移动速度倍率", _moveInput, "同时调用步行与游泳速度倍率函数。"));
        var buttons = ButtonRow();
        buttons.Controls.Add(_applyMovementButton);
        root.Controls.Add(buttons);
        page.Controls.Add(root);
        return page;
    }

    private TabPage BuildFlyAndPalPage()
    {
        var page = new TabPage("飞行与队伍帕鲁") { Padding = new Padding(10), AutoScroll = true };
        var root = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        TableLayoutPanel info = MakeInfoGrid(112F);
        AddInfo(info, 0, "飞行状态", _flyingValue);
        AddInfo(info, 1, "选中帕鲁", _palValue);
        root.Controls.Add(info);

        var flyButtons = ButtonRow();
        flyButtons.Controls.Add(_flyOnButton);
        flyButtons.Controls.Add(_flyOffButton);
        root.Controls.Add(flyButtons);

        var palButtons = ButtonRow();
        palButtons.Controls.Add(_queryPalButton);
        palButtons.Controls.Add(_revivePalButton);
        root.Controls.Add(palButtons);
        root.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(900, 0),
            Text = "复活只作用于队伍中当前选中的槽位；程序会先查询死亡状态，未死亡时不会调用恢复函数。",
            ForeColor = Color.DimGray,
            Margin = new Padding(3, 8, 3, 0)
        });
        page.Controls.Add(root);
        return page;
    }

    private TabPage BuildExtendedMechanicsPage()
    {
        var page = new TabPage("角色点数与捕获") { Padding = new Padding(10), AutoScroll = true };
        var root = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        TableLayoutPanel info = MakeInfoGrid(136F);
        AddInfo(info, 0, "活动对象", _extendedObjectsValue);
        AddInfo(info, 1, "摔落伤害", _fallDamageValue);
        AddInfo(info, 2, "可用属性点", _statusPointsValue);
        AddInfo(info, 3, "单项加点上限", _statusPointLimitValue);
        AddInfo(info, 4, "科技点", _technologyValue);
        AddInfo(info, 5, "帕鲁球捕获必中", _captureValue);
        root.Controls.Add(info);

        var queryButtons = ButtonRow();
        queryButtons.Controls.Add(_queryExtendedButton);
        queryButtons.Controls.Add(_fallDamageOffButton);
        queryButtons.Controls.Add(_fallDamageOnButton);
        root.Controls.Add(queryButtons);

        root.Controls.Add(MakeInputRow(
            "当前可用属性点",
            _statusPointsInput,
            $"目标值 0..{TargetProfile.MaximumUnusedStatusPoints}；底层保存字段为 uint16。"));
        var statusButtons = ButtonRow();
        statusButtons.Controls.Add(_applyStatusPointsButton);
        statusButtons.Controls.Add(_removeStatusLimitButton);
        statusButtons.Controls.Add(_restoreStatusLimitButton);
        root.Controls.Add(statusButtons);

        root.Controls.Add(MakeInputRow("当前科技点", _technologyInput, "目标值 0..2147483647。"));
        root.Controls.Add(MakeInputRow("当前古代科技点", _bossTechnologyInput, "SDK 字段名为 BossTechnologyPoint。"));
        var technologyButtons = ButtonRow();
        technologyButtons.Controls.Add(_applyTechnologyButton);
        root.Controls.Add(technologyButtons);

        var captureButtons = ButtonRow();
        captureButtons.Controls.Add(_captureOnButton);
        captureButtons.Controls.Add(_captureOffButton);
        root.Controls.Add(captureButtons);
        root.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(900, 0),
            Text = "属性点与科技点按目标值写入并立即回读；取消单项上限使用 int32 最大值 2147483647。当前 Shipping 构建的 CaptureSuccessAlways / IsCaptureSuccessAlways 是桩函数；必中改由 CaptureResult_ToALL 分发前的精确结果覆盖实现，关闭或卸载桥即失效。",
            ForeColor = Color.DimGray,
            Margin = new Padding(3, 8, 3, 0)
        });
        page.Controls.Add(root);
        return page;
    }

    private TabPage BuildTimeDilationPage()
    {
        var page = new TabPage("游戏时间") { Padding = new Padding(10), AutoScroll = true };
        var root = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        TableLayoutPanel info = MakeInfoGrid(136F);
        AddInfo(info, 0, "全局时间倍率", _timeDilationValue);
        root.Controls.Add(info);
        root.Controls.Add(MakeInputRow(
            "Tick / 游戏速度倍率",
            _timeDilationInput,
            "写入值必须位于当前 AWorldSettings 的 MinGlobalTimeDilation 与 MaxGlobalTimeDilation 范围内。"));

        var buttons = ButtonRow();
        buttons.Controls.Add(_queryTimeDilationButton);
        buttons.Controls.Add(_applyTimeDilationButton);
        buttons.Controls.Add(_restoreTimeDilationButton);
        root.Controls.Add(buttons);
        root.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(900, 0),
            Text = "这是 UE5 全局 Time Dilation：会同时影响 Tick、AI、动画、物理、技能冷却和昼夜推进，不是仅修改昼夜流速。建议先用 0.5～2.0 的温和倍率测试；写入后会立即反射回读，恢复全部或卸载桥接时会恢复连接时原值。",
            ForeColor = Color.DimGray,
            Margin = new Padding(3, 8, 3, 0)
        });
        page.Controls.Add(root);
        return page;
    }

    private async Task AttachAsync()
    {
        if (_busy || _closing)
            return;

        if (_session?.IsModified == true)
        {
            DialogResult answer = MessageBox.Show(
                this,
                "当前连接仍有修改。是否先恢复全部，再重新扫描？",
                "保护提示",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
                return;
            await RestoreAllAsync();
            if (_session?.IsModified == true)
                return;
        }

        SetBusy(true, "正在校验目标并扫描 UE5 反射对象…");
        AttackSession? candidate = null;
        try
        {
            candidate = await Task.Run(AttackSession.Attach);
            AttackSnapshot snapshot = await Task.Run(candidate.Refresh);

            if (_session is not null)
            {
                await Task.Run(_session.ShutdownBridge);
                _session.Dispose();
            }
            _session = candidate;
            candidate = null;

            _attackInput.Text = FormatFloat(snapshot.ReflectedObject.AttackMultiplier);
            UpdateSnapshot(snapshot);
            Log($"只读连接成功：PID {snapshot.ProcessId}，OptionSubsystem 0x{snapshot.ReflectedObject.Address:X}，验证 {snapshot.MechanicReflection.FunctionObjects.Count} 个机制函数。");
            _pollTimer.Start();
        }
        catch (Exception ex)
        {
            candidate?.Dispose();
            _pollTimer.Stop();
            SetDisconnected(ex.Message);
            Log($"连接失败：{ex.Message}");
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task RefreshAsync(bool showSuccess)
    {
        if (_busy || _closing || _session is null)
            return;

        SetBusy(true, "正在只读刷新…");
        try
        {
            AttackSnapshot snapshot = await Task.Run(_session.Refresh);
            UpdateSnapshot(snapshot);
            if (showSuccess)
                Log($"只读刷新：攻击 {FormatFloat(snapshot.ReflectedObject.AttackMultiplier)}，MovementMode {snapshot.Player.MovementMode}，飞行={snapshot.Player.IsFlying}。");
        }
        catch (Exception ex)
        {
            _pollTimer.Stop();
            _statusValue.Text = "连接失效";
            _statusValue.ForeColor = Color.Firebrick;
            Log($"刷新失败：{ex.Message}");
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task ApplyAttackAsync()
    {
        if (!CanWrite())
            return;
        float requested;
        try
        {
            requested = ParseMultiplier(_attackInput.Text, "攻击倍率");
        }
        catch (Exception ex)
        {
            ShowInputError(ex.Message);
            return;
        }

        SetBusy(true, "正在写入并回读攻击倍率…");
        try
        {
            AttackSnapshot snapshot = await Task.Run(() => _session!.WriteMultiplier(requested));
            UpdateSnapshot(snapshot);
            Log($"攻击倍率写入并回读成功：0x{snapshot.ReflectedObject.Address + TargetProfile.AttackMultiplierObjectOffset:X} = {FormatFloat(snapshot.ReflectedObject.AttackMultiplier)}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("攻击倍率未修改", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task ApplyMovementAsync()
    {
        if (!CanWrite())
            return;
        float jump;
        float move;
        try
        {
            jump = ParseMultiplier(_jumpInput.Text, "跳跃高度倍率");
            move = ParseMultiplier(_moveInput.Text, "移动速度倍率");
        }
        catch (Exception ex)
        {
            ShowInputError(ex.Message);
            return;
        }

        SetBusy(true, "正在游戏线程应用跳跃与移动倍率…");
        try
        {
            AttackSnapshot snapshot = await Task.Run(() => _session!.ApplyMovementMultipliers(jump, move));
            UpdateSnapshot(snapshot);
            BridgeResponse? response = snapshot.LastBridgeResponse;
            Log(response is null
                ? "跳跃与移动倍率命令执行成功。"
                : $"倍率函数调用成功：Jump={FormatFloat(response.Value.JumpMultiplier)}，Walk={FormatFloat(response.Value.WalkMultiplier)}，Swim={FormatFloat(response.Value.SwimMultiplier)}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("跳跃 / 移动倍率未修改", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task SetFlyingAsync(bool enabled)
    {
        if (!CanWrite())
            return;

        SetBusy(true, enabled ? "正在开启玩家飞行模式…" : "正在关闭玩家飞行模式…");
        try
        {
            AttackSnapshot snapshot = await Task.Run(() => _session!.SetFlying(enabled));
            UpdateSnapshot(snapshot);
            Log($"飞行命令执行并回读成功：MovementMode={snapshot.Player.MovementMode}，飞行={snapshot.Player.IsFlying}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("飞行状态未达到预期", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task QuerySelectedPalAsync()
    {
        if (!CanWrite())
            return;

        SetBusy(true, "正在游戏线程查询当前选中的队伍帕鲁…");
        try
        {
            BridgeResponse response = await Task.Run(_session!.QuerySelectedPal);
            UpdateSelectedPal(response);
            AttackSnapshot snapshot = await Task.Run(_session.Refresh);
            UpdateSnapshot(snapshot);
            Log($"选中帕鲁：槽位 {response.SelectedSlot}，死亡={response.Dead}，Handle=0x{response.SelectedHandle:X}，Actor=0x{response.SelectedActor:X}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("未能查询当前选中帕鲁", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task ReviveSelectedPalAsync()
    {
        if (!CanWrite())
            return;

        SetBusy(true, "正在检查当前选中帕鲁…");
        try
        {
            BridgeResponse before = await Task.Run(_session!.QuerySelectedPal);
            UpdateSelectedPal(before);
            if (!before.Dead)
            {
                Log($"槽位 {before.SelectedSlot} 的当前选中帕鲁未死亡，未调用复活函数。");
                MessageBox.Show(this, "当前选中的队伍帕鲁未死亡，不需要复活。", "无需操作", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult answer = MessageBox.Show(
                this,
                $"确认复活队伍槽位 {before.SelectedSlot} 当前选中的帕鲁？",
                "确认复活",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
                return;

            BridgeResponse after = await Task.Run(_session.ReviveSelectedPal);
            UpdateSelectedPal(after);
            Log($"复活链执行完成：槽位 {after.SelectedSlot}，死亡={after.Dead}，Revived={after.WasRevived}。");
            MessageBox.Show(this, "当前选中的队伍帕鲁已完成复活与 HP 恢复。", "复活完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowOperationError("复活操作未完成", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task QueryExtendedMechanicsAsync()
    {
        if (!CanWrite())
            return;

        SetBusy(true, "正在游戏线程解析角色点数、科技数据与捕获函数…");
        try
        {
            BridgeResponse response = await Task.Run(_session!.QueryExtendedMechanics);
            UpdateExtendedResponse(response, updateInputs: true);
            AttackSnapshot snapshot = await Task.Run(_session.Refresh);
            UpdateSnapshot(snapshot);
            Log($"扩展机制查询成功：属性点={response.UnusedStatusPoints}，科技={response.TechnologyPoints}，古代科技={response.BossTechnologyPoints}，全局时间={FormatFloat(response.GlobalTimeDilation)}，CheatManager=0x{response.CheatManager:X}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("扩展机制查询失败", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task SetFallDamageDisabledAsync(bool disabled)
    {
        if (!CanWrite())
            return;
        SetBusy(true, disabled ? "正在取消玩家摔落伤害…" : "正在恢复玩家摔落伤害…");
        try
        {
            BridgeResponse response = await Task.Run(() => _session!.SetFallDamageDisabled(disabled));
            UpdateExtendedResponse(response, updateInputs: false);
            UpdateSnapshot(await Task.Run(_session!.Refresh));
            Log($"摔落伤害开关写入并回读成功：禁用={response.IsFallDamageDisabled}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("摔落伤害状态未修改", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task ApplyStatusPointsAsync()
    {
        if (!CanWrite())
            return;
        int target;
        try
        {
            target = ParseNonNegativeInt(_statusPointsInput.Text, "当前可用属性点", TargetProfile.MaximumUnusedStatusPoints);
        }
        catch (Exception ex)
        {
            ShowInputError(ex.Message);
            return;
        }

        SetBusy(true, "正在游戏线程写入属性点保存字段并调用 OnRep_SaveParameter…");
        try
        {
            BridgeResponse response = await Task.Run(() => _session!.SetAvailableStatusPoints(target));
            UpdateExtendedResponse(response, updateInputs: true);
            UpdateSnapshot(await Task.Run(_session!.Refresh));
            Log($"可用属性点字段写入、OnRep_SaveParameter 调用并回读成功：{response.UnusedStatusPoints}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("可用属性点未达到目标值", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task SetStatusPointLimitRemovedAsync(bool removed)
    {
        if (!CanWrite())
            return;
        SetBusy(true, removed ? "正在取消属性单项加点上限…" : "正在恢复属性单项加点上限…");
        try
        {
            BridgeResponse response = await Task.Run(() => _session!.SetStatusPointLimitRemoved(removed));
            UpdateExtendedResponse(response, updateInputs: false);
            UpdateSnapshot(await Task.Run(_session!.Refresh));
            Log($"属性单项加点上限写入并回读成功：{response.StatusPointPerParameterLimit}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("属性加点上限未修改", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task ApplyTechnologyPointsAsync()
    {
        if (!CanWrite())
            return;
        int technology;
        int bossTechnology;
        try
        {
            technology = ParseNonNegativeInt(_technologyInput.Text, "当前科技点", int.MaxValue);
            bossTechnology = ParseNonNegativeInt(_bossTechnologyInput.Text, "当前古代科技点", int.MaxValue);
        }
        catch (Exception ex)
        {
            ShowInputError(ex.Message);
            return;
        }

        SetBusy(true, "正在写入科技点字段并调用两个 OnRep UFunction…");
        try
        {
            BridgeResponse response = await Task.Run(() => _session!.SetTechnologyPoints(technology, bossTechnology));
            UpdateExtendedResponse(response, updateInputs: true);
            UpdateSnapshot(await Task.Run(_session!.Refresh));
            Log($"科技点字段写入、OnRep 调用并回读成功：科技={response.TechnologyPoints}，古代科技={response.BossTechnologyPoints}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("科技点未达到目标值", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task SetCaptureAlwaysAsync(bool enabled)
    {
        if (!CanWrite())
            return;
        SetBusy(true, enabled ? "正在调用捕获必中函数…" : "正在关闭捕获必中…");
        try
        {
            BridgeResponse response = await Task.Run(() => _session!.SetCaptureAlways(enabled));
            UpdateExtendedResponse(response, updateInputs: false);
            UpdateSnapshot(await Task.Run(_session!.Refresh));
            Log($"CaptureResult_ToALL 结果覆盖已{(enabled ? "开启" : "关闭")}并回读：必中={response.IsCaptureAlways}，累计命中={response.CaptureOverrideCount}。官方 Cheat UFunction 已识别为 Shipping 桩函数。");
        }
        catch (Exception ex)
        {
            ShowOperationError("捕获必中函数未完成", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task QueryTimeDilationAsync()
    {
        if (!CanWrite())
            return;
        SetBusy(true, "正在游戏线程查询 UE5 全局时间倍率与引擎范围…");
        try
        {
            BridgeResponse response = await Task.Run(_session!.QueryExtendedMechanics);
            UpdateExtendedResponse(response, updateInputs: true);
            UpdateSnapshot(await Task.Run(_session!.Refresh));
            Log($"全局时间倍率查询成功：当前={FormatFloat(response.GlobalTimeDilation)}，范围={FormatDisplayFloat(response.MinGlobalTimeDilation)}..{FormatDisplayFloat(response.MaxGlobalTimeDilation)}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("全局时间倍率查询失败", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task ApplyTimeDilationAsync()
    {
        if (!CanWrite())
            return;
        float target;
        try
        {
            target = ParsePositiveFloat(_timeDilationInput.Text, "Tick / 游戏速度倍率");
        }
        catch (Exception ex)
        {
            ShowInputError(ex.Message);
            return;
        }

        SetBusy(true, "正在通过 SetGlobalTimeDilation 应用并回读…");
        try
        {
            BridgeResponse response = await Task.Run(() => _session!.SetGlobalTimeDilation(target));
            UpdateExtendedResponse(response, updateInputs: true);
            UpdateSnapshot(await Task.Run(_session!.Refresh));
            Log($"全局时间倍率 UFunction 写入并回读成功：{FormatFloat(response.GlobalTimeDilation)}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("全局时间倍率未修改", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task RestoreTimeDilationAsync()
    {
        if (!CanWrite())
            return;
        SetBusy(true, "正在恢复本次连接记录的全局时间倍率…");
        try
        {
            BridgeResponse response = await Task.Run(_session!.RestoreGlobalTimeDilation);
            UpdateExtendedResponse(response, updateInputs: true);
            UpdateSnapshot(await Task.Run(_session!.Refresh));
            Log($"全局时间倍率已恢复并回读：{FormatFloat(response.GlobalTimeDilation)}。");
        }
        catch (Exception ex)
        {
            ShowOperationError("全局时间倍率恢复失败", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task RestoreAllAsync()
    {
        if (_busy || _closing || _session is null)
            return;

        SetBusy(true, "正在恢复本次连接记录的倍率、飞行、全局时间、角色机制与点数原值…");
        try
        {
            AttackSnapshot snapshot = await Task.Run(_session.RestoreAll);
            _attackInput.Text = FormatFloat(snapshot.OriginalMultiplier);
            _jumpInput.Text = "1";
            _moveInput.Text = "1";
            UpdateSnapshot(snapshot);
            if (snapshot.LastExtendedResponse is BridgeResponse extended)
                UpdateExtendedResponse(extended, updateInputs: true);
            Log("本次连接记录的修改（含角色点数、科技点、全局时间与扩展开关）已恢复并回读。游戏线程桥接保持连接，可继续测试。");
        }
        catch (Exception ex)
        {
            ShowOperationError("恢复未全部完成", ex);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private void UpdateSnapshot(AttackSnapshot snapshot)
    {
        ReflectedObject target = snapshot.ReflectedObject;
        PlayerRuntime player = snapshot.Player;

        _statusValue.Text = snapshot.IsModified ? "已连接 · 已修改（可恢复）" : "已连接 · 原值 / 只读";
        _statusValue.ForeColor = snapshot.IsModified ? Color.DarkOrange : Color.DarkGreen;
        _targetValue.Text = $"PID {snapshot.ProcessId} · {snapshot.ExecutablePath} · SHA-256 {snapshot.Sha256}";
        _reflectionValue.Text = $"UE {TargetProfile.EngineVersion} · Steam {TargetProfile.SteamBuildId} · GObjects 0x{snapshot.ModuleBase + TargetProfile.GObjectsRva:X} · GWorld 0x{snapshot.WorldAddress:X} · {snapshot.MechanicReflection.FunctionObjects.Count} UFunction";
        _bridgeValue.Text = snapshot.BridgeLoaded
            ? $"已加载 · {TargetProfile.BridgeFileName} · 协议 v{TargetProfile.BridgeProtocolVersion}"
            : "未加载（首次使用需要游戏线程的功能时加载）";
        _bridgeValue.ForeColor = snapshot.BridgeLoaded ? Color.DarkGreen : Color.DimGray;

        _attackObjectValue.Text = $"[{target.ObjectIndex:X8}] 0x{target.Address:X} · {target.ObjectName} · outer: {string.Join(" → ", target.OuterNames)}";
        _attackAddressValue.Text = $"0x{target.Address + TargetProfile.AttackMultiplierObjectOffset:X} (instance + 0x{TargetProfile.AttackMultiplierObjectOffset:X})";
        _attackCurrentValue.Text = $"live={FormatFloat(target.AttackMultiplier)} · cache={FormatFloat(target.CachedAttackMultiplier)}";
        _attackOriginalValue.Text = FormatFloat(snapshot.OriginalMultiplier);

        _playerValue.Text = $"Controller 0x{player.PlayerControllerAddress:X} · Character 0x{player.PlayerCharacterAddress:X} · Movement 0x{player.MovementComponentAddress:X}";
        _movementRawValue.Text = $"JumpZ={FormatFloat(player.JumpZVelocity)} · Walk={FormatFloat(player.MaxWalkSpeed)} · Swim={FormatFloat(player.MaxSwimSpeed)} · Fly={FormatFloat(player.MaxFlySpeed)}";
        _flyingValue.Text = $"{(player.IsFlying ? "已开启" : "未开启")} · MovementMode={player.MovementMode} · 反射命令可用";
        _flyingValue.ForeColor = player.IsFlying ? Color.DarkOrange : Color.DarkGreen;

        if (snapshot.LastBridgeResponse is BridgeResponse response)
        {
            _movementMultiplierValue.Text = $"Jump={FormatFloat(response.JumpMultiplier)} · Walk={FormatFloat(response.WalkMultiplier)} · Swim={FormatFloat(response.SwimMultiplier)}";
            if (response.OtomoHolder != 0)
                UpdateSelectedPal(response);
        }
        else
        {
            _movementMultiplierValue.Text = "尚未加载桥接；原始移动字段已只读显示";
        }

        if (snapshot.LastExtendedResponse is BridgeResponse extendedResponse)
            UpdateExtendedResponse(extendedResponse, updateInputs: false);
        else if (_extendedObjectsValue.Text == "—")
        {
            _extendedObjectsValue.Text = "反射函数已验证；点击“检查扩展机制状态”解析本局活动对象";
            _fallDamageValue.Text = "尚未查询";
            _statusPointsValue.Text = "尚未查询";
            _statusPointLimitValue.Text = "尚未查询";
            _technologyValue.Text = "尚未查询";
            _captureValue.Text = $"CaptureSuccessAlways UFunction 已反射（0x{TargetProfile.CaptureSuccessAlwaysFunctionIndex:X}），活动实例尚未查询";
            _timeDilationValue.Text = $"Get/SetGlobalTimeDilation UFunction 已反射（0x{TargetProfile.GetGlobalTimeDilationFunctionIndex:X} / 0x{TargetProfile.SetGlobalTimeDilationFunctionIndex:X}），活动 WorldSettings 尚未查询";
        }

        _palValue.Text = string.IsNullOrWhiteSpace(_palValue.Text) || _palValue.Text == "—"
            ? "尚未查询"
            : _palValue.Text;
        UpdateButtons();
    }

    private void UpdateExtendedResponse(BridgeResponse response, bool updateInputs)
    {
        bool hasCaptureFunctions = response.Has(BridgeAvailability.CaptureFunctions);
        bool cheatFunctionsStubbed = response.Has(BridgeAvailability.CaptureCheatFunctionsStubbed);
        bool hasTimeDilation = response.Has(BridgeAvailability.GlobalTimeDilation);
        _extendedObjectsValue.Text =
            $"Parameter 0x{response.PlayerParameter:X} · CheatManager 0x{response.CheatManager:X} · Debug 0x{response.DebugSetting:X} · GameSetting 0x{response.GameSetting:X} · Technology 0x{response.TechnologyData:X}";
        _fallDamageValue.Text = response.Has(BridgeAvailability.DebugSetting)
            ? (response.IsFallDamageDisabled ? "已取消（禁用摔落伤害）" : "正常启用")
            : "PalDebugSetting 不可用";
        _fallDamageValue.ForeColor = response.IsFallDamageDisabled ? Color.DarkOrange : Color.DarkGreen;
        _statusPointsValue.Text = response.Has(BridgeAvailability.LocalPlayerParameter)
            ? $"{response.UnusedStatusPoints} · PlayerParameter + 0x{TargetProfile.PalIndividualParameterUnusedStatusPointOffset:X}"
            : "玩家参数对象不可用";
        _statusPointLimitValue.Text = response.Has(BridgeAvailability.GameSetting)
            ? $"{response.StatusPointPerParameterLimit} · {(response.IsStatusPointLimitRemoved ? "已取消（int32 技术上限）" : "原有限制")}"
            : "PalGameSetting 不可用";
        _statusPointLimitValue.ForeColor = response.IsStatusPointLimitRemoved ? Color.DarkOrange : Color.DarkGreen;
        _technologyValue.Text = response.Has(BridgeAvailability.TechnologyData)
            ? $"科技 {response.TechnologyPoints} · 古代科技 {response.BossTechnologyPoints}"
            : "本地科技数据不可用";
        _captureValue.Text = hasCaptureFunctions
            ? $"结果覆盖{(response.IsCaptureAlways ? "已开启" : "未开启")} · 命中 {response.CaptureOverrideCount} 次 · Cheat UFunction {(cheatFunctionsStubbed ? "已找到但为 Shipping 桩" : "状态未知")}"
            : "CaptureResult_ToALL 未通过反射验证";
        _captureValue.ForeColor = response.IsCaptureAlways ? Color.DarkOrange : hasCaptureFunctions ? Color.DarkGreen : Color.Firebrick;
        _timeDilationValue.Text = hasTimeDilation
            ? $"当前 {FormatFloat(response.GlobalTimeDilation)} · 引擎有效范围 {FormatDisplayFloat(response.MinGlobalTimeDilation)}..{FormatDisplayFloat(response.MaxGlobalTimeDilation)}"
            : "全局时间倍率不可用";
        _timeDilationValue.ForeColor = hasTimeDilation && !SameFloat(response.GlobalTimeDilation, 1.0f)
            ? Color.DarkOrange
            : hasTimeDilation ? Color.DarkGreen : Color.Firebrick;

        if (updateInputs)
        {
            if (response.UnusedStatusPoints >= 0)
                _statusPointsInput.Text = response.UnusedStatusPoints.ToString(CultureInfo.InvariantCulture);
            if (response.TechnologyPoints >= 0)
                _technologyInput.Text = response.TechnologyPoints.ToString(CultureInfo.InvariantCulture);
            if (response.BossTechnologyPoints >= 0)
                _bossTechnologyInput.Text = response.BossTechnologyPoints.ToString(CultureInfo.InvariantCulture);
            if (hasTimeDilation)
                _timeDilationInput.Text = FormatFloat(response.GlobalTimeDilation);
        }
    }

    private void UpdateSelectedPal(BridgeResponse response)
    {
        _palValue.Text = $"槽位 {response.SelectedSlot} · {(response.Dead ? "已死亡" : "存活")} · Handle 0x{response.SelectedHandle:X} · Parameter 0x{response.SelectedParameter:X} · Actor 0x{response.SelectedActor:X}";
        _palValue.ForeColor = response.Dead ? Color.Firebrick : Color.DarkGreen;
    }

    private bool CanWrite()
    {
        if (_busy || _closing || _session is null)
            return false;
        if (_enableWrites.Checked)
            return true;
        MessageBox.Show(this, "请先勾选单机测试写入确认。", "尚未授权写入", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return false;
    }

    private void SetDisconnected(string reason)
    {
        _statusValue.Text = "未连接";
        _statusValue.ForeColor = Color.Firebrick;
        _targetValue.Text = $"{TargetProfile.ExpectedExecutableFileName} · 等待受支持构建";
        _reflectionValue.Text = reason;
        _bridgeValue.Text = "未加载";
        _attackObjectValue.Text = "—";
        _attackAddressValue.Text = "—";
        _attackCurrentValue.Text = "—";
        _attackOriginalValue.Text = "—";
        _playerValue.Text = "—";
        _movementRawValue.Text = "—";
        _movementMultiplierValue.Text = "—";
        _flyingValue.Text = "—";
        _palValue.Text = "—";
        _extendedObjectsValue.Text = "—";
        _fallDamageValue.Text = "—";
        _statusPointsValue.Text = "—";
        _statusPointLimitValue.Text = "—";
        _technologyValue.Text = "—";
        _captureValue.Text = "—";
        _timeDilationValue.Text = "—";
        UpdateButtons();
    }

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        if (!string.IsNullOrWhiteSpace(status))
            _statusValue.Text = status;
        UseWaitCursor = busy;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool connected = _session is not null;
        bool writable = connected && _enableWrites.Checked;
        bool available = !_busy && !_closing;
        _attachButton.Enabled = available;
        _refreshButton.Enabled = available && connected;
        _restoreAllButton.Enabled = available && connected && _session!.IsModified;
        _applyAttackButton.Enabled = available && writable;
        _applyMovementButton.Enabled = available && writable;
        _flyOnButton.Enabled = available && writable;
        _flyOffButton.Enabled = available && writable;
        _queryPalButton.Enabled = available && writable;
        _revivePalButton.Enabled = available && writable;
        _queryExtendedButton.Enabled = available && writable;
        _fallDamageOffButton.Enabled = available && writable;
        _fallDamageOnButton.Enabled = available && writable;
        _applyStatusPointsButton.Enabled = available && writable;
        _removeStatusLimitButton.Enabled = available && writable;
        _restoreStatusLimitButton.Enabled = available && writable;
        _applyTechnologyButton.Enabled = available && writable;
        _captureOnButton.Enabled = available && writable;
        _captureOffButton.Enabled = available && writable;
        _queryTimeDilationButton.Enabled = available && writable;
        _applyTimeDilationButton.Enabled = available && writable;
        _restoreTimeDilationButton.Enabled = available && writable;
    }

    private void ShowInputError(string message)
    {
        Log($"输入被拒绝：{message}");
        MessageBox.Show(this, message, "倍率输入无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void ShowOperationError(string title, Exception exception)
    {
        Log($"{title}：{exception.Message}");
        MessageBox.Show(this, exception.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private void Log(string message)
    {
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_closing)
            return;

        _closing = true;
        _pollTimer.Stop();
        if (_session is null)
            return;

        if (_session.IsModified && !_restoreOnExit.Checked)
        {
            DialogResult answer = MessageBox.Show(
                this,
                "攻击倍率、可用属性点或科技点可能保持修改；全局时间倍率、摔落伤害、属性上限、捕获必中及其他桥接开关仍会在 DLL 安全卸载时恢复。是否继续退出？",
                "存在未恢复修改",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                e.Cancel = true;
                _closing = false;
                _pollTimer.Start();
                UpdateButtons();
                return;
            }
        }

        try
        {
            if (_restoreOnExit.Checked && _session.IsModified)
            {
                AttackSnapshot snapshot = _session.RestoreAll();
                Log($"退出前已恢复：攻击={FormatFloat(snapshot.ReflectedObject.AttackMultiplier)}，飞行={snapshot.Player.IsFlying}。");
            }
            _session.ShutdownBridge();
        }
        catch (Exception ex)
        {
            DialogResult answer = MessageBox.Show(
                this,
                $"退出清理失败：{ex.Message}\n\n是否仍然退出？",
                "清理失败",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                e.Cancel = true;
                _closing = false;
                _pollTimer.Start();
                UpdateButtons();
                return;
            }
        }
        finally
        {
            if (!e.Cancel)
            {
                _session.Dispose();
                _session = null;
            }
        }
    }

    private static float ParseMultiplier(string text, string fieldName)
    {
        const NumberStyles style = NumberStyles.Float;
        bool parsed = float.TryParse(text.Trim(), style, CultureInfo.CurrentCulture, out float value) ||
                      float.TryParse(text.Trim(), style, CultureInfo.InvariantCulture, out value);
        if (!parsed || !float.IsFinite(value) || value <= 0.0f)
            throw new FormatException($"{fieldName}必须是大于 0 的有限 float；程序不设置最大倍率上限。示例：50、1e3、3.4e20。 ");
        return value;
    }

    private static float ParsePositiveFloat(string text, string fieldName)
    {
        const NumberStyles style = NumberStyles.Float;
        bool parsed = float.TryParse(text.Trim(), style, CultureInfo.CurrentCulture, out float value) ||
                      float.TryParse(text.Trim(), style, CultureInfo.InvariantCulture, out value);
        if (!parsed || !float.IsFinite(value) || value <= 0.0f)
            throw new FormatException($"{fieldName}必须是大于 0 的有限 float；实际可用上下限由当前 WorldSettings 决定。");
        return value;
    }

    private static int ParseNonNegativeInt(string text, string fieldName, int maximum)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ||
            value < 0 || value > maximum)
        {
            throw new FormatException($"{fieldName}必须是 0 到 {maximum} 之间的整数。");
        }
        return value;
    }

    private static string FormatFloat(float value) => value.ToString("G9", CultureInfo.InvariantCulture);

    private static string FormatDisplayFloat(float value) => value.ToString("G7", CultureInfo.InvariantCulture);

    private static bool SameFloat(float left, float right) =>
        BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right);

    private static FlowLayoutPanel MakeInputRow(string label, Control input, string hint)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 6, 0, 0)
        };
        row.Controls.Add(new Label { AutoSize = true, Text = $"{label}：", Padding = new Padding(0, 6, 2, 0) });
        row.Controls.Add(input);
        row.Controls.Add(new Label
        {
            AutoSize = true,
            Text = hint,
            ForeColor = Color.DimGray,
            Padding = new Padding(6, 6, 0, 0)
        });
        return row;
    }

    private static FlowLayoutPanel ButtonRow() => new()
    {
        AutoSize = true,
        Dock = DockStyle.Top,
        Padding = new Padding(0, 6, 0, 0)
    };

    private static TableLayoutPanel MakeInfoGrid(float labelWidth)
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        return table;
    }

    private static void AddInfo(TableLayoutPanel table, int row, string label, Control value)
    {
        table.RowCount = Math.Max(table.RowCount, row + 1);
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label
        {
            AutoSize = true,
            Text = label,
            ForeColor = Color.DimGray,
            Padding = new Padding(0, 3, 8, 3)
        }, 0, row);
        value.Margin = new Padding(0, 3, 0, 3);
        table.Controls.Add(value, 1, row);
    }

    private static TextBox MultiplierBox(string value) => new()
    {
        Text = value,
        Width = 170,
        Font = new Font("Consolas", 11F, FontStyle.Bold)
    };

    private static TextBox IntegerBox(string value) => new()
    {
        Text = value,
        Width = 170,
        Font = new Font("Consolas", 11F, FontStyle.Bold)
    };

    private static Label ValueLabel() => new()
    {
        AutoSize = true,
        MaximumSize = new Size(920, 0),
        Font = new Font("Consolas", 9F),
        Text = "—"
    };
}
