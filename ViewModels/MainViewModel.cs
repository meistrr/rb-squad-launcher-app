using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RbSquadLauncher.Models;
using RbSquadLauncher.Services;

namespace RbSquadLauncher.ViewModels;

public enum ServerStatusKind { Unknown, Offline, Seeding, LowPop, Live }

public partial class MainViewModel : ViewModelBase
{
    private readonly BridgeClient _bridge = new();
    private AppSettings _settings;
    private bool _loading;

    private readonly DispatcherTimer _timer;
    private CancellationTokenSource? _joinCts;

    // Scheduler state
    private DateOnly? _lastFiredDate;
    private bool _pendingJoin;
    private DateTime _pendingSince;
    private static readonly TimeSpan CatchUpWindow = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MaxPendingWait = TimeSpan.FromMinutes(90);

    public MainViewModel()
    {
        _settings = SettingsStore.Load();
        LoadFromSettings(_settings);

        PropertyChanged += OnAnyPropertyChanged;

        RefreshSquad();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _timer.Tick += async (_, _) => await TickAsync();
        _timer.Start();

        // Kick off an immediate status refresh.
        _ = RefreshServerAsync();
    }

    // ---- Settings-backed properties -------------------------------------------------

    [ObservableProperty] public partial string BridgeUrl { get; set; } = "http://127.0.0.1:3000";
    [ObservableProperty] public partial string ApiKey { get; set; } = "";
    [ObservableProperty] public partial TimeSpan JoinTime { get; set; } = new(17, 0, 0);
    [ObservableProperty] public partial int LiveThreshold { get; set; } = 50;
    [ObservableProperty] public partial bool OverrideSeedAndJoin { get; set; } = true;
    [ObservableProperty] public partial bool StartOnBoot { get; set; }
    [ObservableProperty] public partial bool CloseToTray { get; set; } = true;
    [ObservableProperty] public partial bool AutoStartSquad { get; set; } = true;

    [ObservableProperty] public partial bool Monday { get; set; }
    [ObservableProperty] public partial bool Tuesday { get; set; }
    [ObservableProperty] public partial bool Wednesday { get; set; }
    [ObservableProperty] public partial bool Thursday { get; set; }
    [ObservableProperty] public partial bool Friday { get; set; }
    [ObservableProperty] public partial bool Saturday { get; set; }
    [ObservableProperty] public partial bool Sunday { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ArmButtonText))]
    [NotifyPropertyChangedFor(nameof(IsArmed))]
    public partial bool Armed { get; set; }

    // ---- Status properties ----------------------------------------------------------

    [ObservableProperty] public partial string ServerName { get; set; } = "RB | Royal Battalion [ENG]";
    [ObservableProperty] public partial string StatusText { get; set; } = "Checking…";
    [ObservableProperty] public partial IBrush StatusBrush { get; set; } = Brushes.Gray;
    [ObservableProperty] public partial string PlayersText { get; set; } = "—";
    [ObservableProperty] public partial string MapText { get; set; } = "—";
    [ObservableProperty] public partial string LastCheckedText { get; set; } = "";

    [ObservableProperty] public partial bool SquadRunning { get; set; }
    [ObservableProperty] public partial string SquadStatusText { get; set; } = "Checking for Squad…";
    [ObservableProperty] public partial IBrush SquadStatusBrush { get; set; } = Brushes.Gray;

    [ObservableProperty] public partial string ActivityText { get; set; } = "Ready.";
    [ObservableProperty] public partial IBrush ActivityBrush { get; set; } = Brushes.Gray;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(JoinCommand))]
    public partial bool IsBusy { get; set; }

    public bool IsArmed => Armed;
    public string ArmButtonText => Armed ? "Disarm" : "Arm";

    // ---- Load / persist -------------------------------------------------------------

    private void LoadFromSettings(AppSettings s)
    {
        _loading = true;
        BridgeUrl = s.BridgeUrl;
        ApiKey = s.ApiKey;
        LiveThreshold = s.LiveThreshold;
        OverrideSeedAndJoin = s.OverrideSeedAndJoin;
        CloseToTray = s.CloseToTray;
        AutoStartSquad = s.AutoStartSquad;
        StartOnBoot = AutoStart.IsSupported ? AutoStart.IsEnabled() : s.StartOnBoot;

        if (TimeSpan.TryParseExact(s.JoinTime, "hh\\:mm", CultureInfo.InvariantCulture, out var t))
            JoinTime = t;

        Monday = s.Days[0]; Tuesday = s.Days[1]; Wednesday = s.Days[2]; Thursday = s.Days[3];
        Friday = s.Days[4]; Saturday = s.Days[5]; Sunday = s.Days[6];
        Armed = s.Armed;

        _bridge.BaseUrl = BridgeUrl;
        _bridge.ApiKey = ApiKey;
        _loading = false;
    }

    private void OnAnyPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_loading) return;
        switch (e.PropertyName)
        {
            case nameof(BridgeUrl):
                _bridge.BaseUrl = BridgeUrl;
                Persist();
                _ = RefreshServerAsync();
                break;
            case nameof(ApiKey):
                _bridge.ApiKey = ApiKey;
                Persist();
                break;
            case nameof(LiveThreshold):
                RecomputeStatus();
                Persist();
                break;
            case nameof(StartOnBoot):
                ApplyStartOnBoot();
                Persist();
                break;
            case nameof(OverrideSeedAndJoin):
            case nameof(CloseToTray):
            case nameof(AutoStartSquad):
            case nameof(JoinTime):
            case nameof(Monday): case nameof(Tuesday): case nameof(Wednesday):
            case nameof(Thursday): case nameof(Friday): case nameof(Saturday): case nameof(Sunday):
                Persist();
                break;
            case nameof(Armed):
                if (!Armed) { _pendingJoin = false; _joinCts?.Cancel(); }
                Persist();
                break;
        }
    }

    private AppSettings ToSettings() => new()
    {
        BridgeUrl = BridgeUrl,
        ApiKey = ApiKey,
        JoinTime = $"{JoinTime.Hours:D2}:{JoinTime.Minutes:D2}",
        Days = new[] { Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday },
        Armed = Armed,
        LiveThreshold = LiveThreshold,
        OverrideSeedAndJoin = OverrideSeedAndJoin,
        StartOnBoot = StartOnBoot,
        CloseToTray = CloseToTray,
        AutoStartSquad = AutoStartSquad,
    };

    private void Persist()
    {
        _settings = ToSettings();
        SettingsStore.Save(_settings);
    }

    private void ApplyStartOnBoot()
    {
        if (!AutoStart.IsSupported) return;
        try { AutoStart.Set(StartOnBoot); }
        catch { /* ignore */ }
    }

    // ---- Commands -------------------------------------------------------------------

    private bool CanJoin => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanJoin))]
    private async Task JoinAsync() => await DoJoinAsync(manual: true);

    [RelayCommand]
    private void ToggleArm() => Armed = !Armed;

    [RelayCommand]
    private async Task RefreshAsync() => await RefreshServerAsync();

    // ---- Join + status --------------------------------------------------------------

    private async Task DoJoinAsync(bool manual)
    {
        if (IsBusy) return;
        IsBusy = true;
        _joinCts = new CancellationTokenSource();
        var ct = _joinCts.Token;
        try
        {
            RefreshSquad();

            // If Squad isn't up, either start it and wait for the menu, or refuse.
            if (!SquadRunning)
            {
                if (!AutoStartSquad)
                {
                    SetActivity("Squad isn't running. Start it and wait at the main menu, then press Join.", BadBrush);
                    return;
                }

                SetActivity("Squad isn't running — launching it via Steam…", GoldBrush);
                var baseline = SquadLauncher.CurrentLogLength();
                SquadLauncher.Launch();

                var wait = await SquadLauncher.WaitForMainMenuAsync(
                    baseline,
                    TimeSpan.FromMinutes(3),
                    elapsed => SetActivity($"Waiting for Squad to reach the main menu… ({elapsed:mm\\:ss})", GoldBrush),
                    ct);

                RefreshSquad();

                if (wait == SquadWaitResult.Canceled) { SetActivity("Join canceled.", Brushes.Gray); return; }
                if (wait == SquadWaitResult.TimedOut)
                {
                    SetActivity("Timed out waiting for Squad to load. Once it's at the menu, press Join.", BadBrush);
                    return;
                }
                SetActivity("Squad is ready — joining…", GoodBrush);
            }

            // Squad is running / ready: fetch the link and open it.
            SetActivity(manual ? "Requesting join link…" : "Auto-join: requesting join link…", Brushes.Gray);
            var result = await _bridge.JoinAsync(ct);
            if (result.Server != null) ApplyServerInfo(result.Server);

            if (string.IsNullOrWhiteSpace(result.Url))
                throw new BridgeException("Bridge did not return a join link.");

            LinkLauncher.Open(result.Url!);
            SetActivity($"Opened join link — Squad should now be joining {ServerName}.", GoodBrush);
        }
        catch (OperationCanceledException)
        {
            SetActivity("Join canceled.", Brushes.Gray);
        }
        catch (BridgeException ex)
        {
            SetActivity($"Join failed: {ex.Message}", BadBrush);
        }
        catch (Exception ex)
        {
            SetActivity($"Join failed: {ex.Message}", BadBrush);
        }
        finally
        {
            IsBusy = false;
            _joinCts?.Dispose();
            _joinCts = null;
        }
    }

    private async Task RefreshServerAsync()
    {
        try
        {
            var server = await _bridge.GetServerAsync();
            ApplyServerInfo(server);
        }
        catch (BridgeException ex)
        {
            CurrentServer = null;
            StatusKind = ServerStatusKind.Offline;
            RecomputeStatus();
            LastCheckedText = $"Last check {DateTime.Now:HH:mm:ss} — {ex.Message}";
        }
        catch (Exception ex)
        {
            CurrentServer = null;
            StatusKind = ServerStatusKind.Unknown;
            RecomputeStatus();
            LastCheckedText = $"Last check {DateTime.Now:HH:mm:ss} — {ex.Message}";
        }
    }

    private ServerInfo? CurrentServer;
    private ServerStatusKind StatusKind = ServerStatusKind.Unknown;

    private void ApplyServerInfo(ServerInfo s)
    {
        CurrentServer = s;
        if (!string.IsNullOrWhiteSpace(s.Name)) ServerName = s.Name!;
        StatusKind = Evaluate(s);
        RecomputeStatus();
        LastCheckedText = $"Last check {DateTime.Now:HH:mm:ss}";
    }

    private ServerStatusKind Evaluate(ServerInfo s)
    {
        if (s.IsSeedingMap) return ServerStatusKind.Seeding;
        if (s.Players >= LiveThreshold) return ServerStatusKind.Live;
        return ServerStatusKind.LowPop;
    }

    private void RecomputeStatus()
    {
        var s = CurrentServer;
        if (s != null && StatusKind != ServerStatusKind.Offline)
            StatusKind = Evaluate(s);

        switch (StatusKind)
        {
            case ServerStatusKind.Live:
                StatusText = "LIVE"; StatusBrush = GoodBrush; break;
            case ServerStatusKind.Seeding:
                StatusText = "SEEDING"; StatusBrush = GoldBrush; break;
            case ServerStatusKind.LowPop:
                StatusText = "LOW POP"; StatusBrush = GoldBrush; break;
            case ServerStatusKind.Offline:
                StatusText = "OFFLINE"; StatusBrush = BadBrush; break;
            default:
                StatusText = "UNKNOWN"; StatusBrush = Brushes.Gray; break;
        }

        if (s != null)
        {
            PlayersText = $"{s.Players} / {s.MaxPlayers}";
            MapText = string.IsNullOrWhiteSpace(s.Map) ? "—" : s.Map!;
        }
        else
        {
            PlayersText = "—";
            MapText = "—";
        }
    }

    private bool IsLiveNow => StatusKind == ServerStatusKind.Live;

    private void RefreshSquad()
    {
        var running = SquadDetector.IsRunning();
        SquadRunning = running;
        if (running)
        {
            SquadStatusText = "Squad is running";
            SquadStatusBrush = GoodBrush;
        }
        else
        {
            SquadStatusText = "Squad not detected — start it and wait at the main menu";
            SquadStatusBrush = GoldBrush;
        }
    }

    // ---- Scheduler ------------------------------------------------------------------

    private async Task TickAsync()
    {
        RefreshSquad();
        await RefreshServerAsync();
        EvaluateSchedule();
    }

    private void EvaluateSchedule()
    {
        if (!Armed) { _pendingJoin = false; return; }

        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);

        // After a scheduled trigger whose conditions weren't met yet, keep checking and
        // join once they are (Squad running, and server live if the user requires it).
        if (_pendingJoin)
        {
            if (now - _pendingSince > MaxPendingWait)
            {
                _pendingJoin = false;
                _lastFiredDate = today; // don't retry again today
                SetActivity($"Gave up waiting to auto-join (needed: {PendingReason()}).", BadBrush);
            }
            else if (ConditionsMet())
            {
                _pendingJoin = false;
                _lastFiredDate = today;
                SetActivity("Conditions met — auto-joining now.", GoodBrush);
                _ = DoJoinAsync(manual: false);
            }
            return;
        }

        if (!IsScheduledDay(now.DayOfWeek)) return;
        if (_lastFiredDate == today) return;

        var scheduled = today.ToDateTime(TimeOnly.FromTimeSpan(JoinTime));
        if (now < scheduled) return;                       // not time yet
        if (now - scheduled > CatchUpWindow) return;       // missed the window

        if (ConditionsMet())
        {
            _lastFiredDate = today;
            _ = DoJoinAsync(manual: false);
        }
        else
        {
            _pendingJoin = true;
            _pendingSince = now;
            SetActivity($"Scheduled time reached — waiting: {PendingReason()}.", GoldBrush);
        }
    }

    /// <summary>
    /// Whether an auto-join may fire now. If Squad isn't running but auto-start is on, the
    /// join sequence itself will launch Squad and wait, so that counts as "can fire".
    /// </summary>
    private bool ConditionsMet()
    {
        var squadOk = SquadRunning || AutoStartSquad;
        var liveOk = OverrideSeedAndJoin || IsLiveNow;
        return squadOk && liveOk;
    }

    /// <summary>Human-readable description of what an auto-join is still waiting on.</summary>
    private string PendingReason()
    {
        var reasons = new List<string>();
        if (!SquadRunning && !AutoStartSquad) reasons.Add("start Squad and wait at the main menu");
        if (!OverrideSeedAndJoin && !IsLiveNow) reasons.Add("server to go live");
        return reasons.Count > 0 ? string.Join(" + ", reasons) : "ready";
    }

    private bool IsScheduledDay(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => Monday,
        DayOfWeek.Tuesday => Tuesday,
        DayOfWeek.Wednesday => Wednesday,
        DayOfWeek.Thursday => Thursday,
        DayOfWeek.Friday => Friday,
        DayOfWeek.Saturday => Saturday,
        DayOfWeek.Sunday => Sunday,
        _ => false,
    };

    // ---- helpers --------------------------------------------------------------------

    private void SetActivity(string text, IBrush brush)
    {
        void Apply()
        {
            ActivityText = $"{DateTime.Now:HH:mm:ss}  {text}";
            ActivityBrush = brush;
        }
        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }

    private static readonly IBrush GoodBrush = new SolidColorBrush(Color.Parse("#4ec86a"));
    private static readonly IBrush GoldBrush = new SolidColorBrush(Color.Parse("#c8a84e"));
    private static readonly IBrush BadBrush = new SolidColorBrush(Color.Parse("#e05a5a"));
}
