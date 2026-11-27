using System;
using System.Globalization;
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

    // Scheduler state
    private DateOnly? _lastFiredDate;
    private bool _waitingForLive;
    private DateTime _waitingSince;
    private static readonly TimeSpan CatchUpWindow = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan WaitForLiveMax = TimeSpan.FromMinutes(90);

    public MainViewModel()
    {
        _settings = SettingsStore.Load();
        LoadFromSettings(_settings);

        PropertyChanged += OnAnyPropertyChanged;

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
            case nameof(JoinTime):
            case nameof(Monday): case nameof(Tuesday): case nameof(Wednesday):
            case nameof(Thursday): case nameof(Friday): case nameof(Saturday): case nameof(Sunday):
                Persist();
                break;
            case nameof(Armed):
                if (!Armed) { _waitingForLive = false; }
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
        SetActivity(manual ? "Requesting join link…" : "Auto-join: requesting join link…", Brushes.Gray);
        try
        {
            var result = await _bridge.JoinAsync();
            if (result.Server != null) ApplyServerInfo(result.Server);

            if (string.IsNullOrWhiteSpace(result.Url))
                throw new BridgeException("Bridge did not return a join link.");

            LinkLauncher.Open(result.Url!);
            SetActivity($"Opened join link — Squad should now be joining {ServerName}.", GoodBrush);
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

    // ---- Scheduler ------------------------------------------------------------------

    private async Task TickAsync()
    {
        await RefreshServerAsync();
        EvaluateSchedule();
    }

    private void EvaluateSchedule()
    {
        if (!Armed) { _waitingForLive = false; return; }

        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);

        // If waiting for the server to go live after a scheduled trigger, join once live.
        if (_waitingForLive)
        {
            if (now - _waitingSince > WaitForLiveMax)
            {
                _waitingForLive = false;
                SetActivity("Gave up waiting for the server to go live.", BadBrush);
            }
            else if (IsLiveNow)
            {
                _waitingForLive = false;
                _lastFiredDate = today;
                SetActivity("Server is live — auto-joining now.", GoodBrush);
                _ = DoJoinAsync(manual: false);
                return;
            }
            else
            {
                return; // keep waiting
            }
        }

        if (!IsScheduledDay(now.DayOfWeek)) return;
        if (_lastFiredDate == today) return;

        var scheduled = today.ToDateTime(TimeOnly.FromTimeSpan(JoinTime));
        if (now < scheduled) return;                       // not time yet
        if (now - scheduled > CatchUpWindow) return;       // missed the window

        // Time to fire. By default we override seeding and join now; only wait for
        // live if the user cleared the override.
        if (!OverrideSeedAndJoin && !IsLiveNow)
        {
            _waitingForLive = true;
            _waitingSince = now;
            SetActivity($"Scheduled time reached — waiting for {ServerName} to go live…", GoldBrush);
            return;
        }

        _lastFiredDate = today;
        _ = DoJoinAsync(manual: false);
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
