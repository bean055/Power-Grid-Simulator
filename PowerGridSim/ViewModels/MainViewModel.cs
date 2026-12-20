using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PowerGridSim.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using static PowerGridSim.Models.Record;

namespace PowerGridSim.ViewModels;

public partial class MainViewModel : ObservableObject
{
    public const double SecondsPerHour = 2.0;

    private readonly DispatcherTimer _timer;
    private long _lastTickTimestamp;

    [ObservableProperty] private PowerGridBlueprint? _blueprint;
    public BlueprintEditor Editor { get; }
    public event EventHandler? RedrawRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClockText))]
    private SimulationTimeline? _timeline;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnalyticsMode))]
    private bool _isLiveMapMode = true;
    public bool IsAnalyticsMode => !IsLiveMapMode;

    [ObservableProperty] private bool isConfigOpen;
    [ObservableProperty] private bool isEditingTownName;
    [ObservableProperty] private bool isEditingDuration;
    [ObservableProperty] private bool isChangingStartDay;

    [ObservableProperty] private string _draftTownName = "";
    [ObservableProperty] private double _draftDuration = 7;
    [ObservableProperty] private int _draftStartDay = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(HasNoSelection), nameof(SelectedTypeText))]
    private MapNode? _selectedNode;
    [ObservableProperty]
    private NodeState? _selectedState;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCableSelection), nameof(HasNoSelection), nameof(SelectedCableTypeText), nameof(SelectedCableRoute))]
    private GridCable? _selectedCable;
    [ObservableProperty]
    private CableState? _selectedCableState;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClockText))]
    private int _currentHour = 0;

    [ObservableProperty]
    private bool _isPlaying;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClockText))]
    private double _secondsIntoHour;

    public bool HasCableSelection => SelectedCable != null;
    public bool HasNoSelection => SelectedNode == null && SelectedCable == null;
    public string SelectedCableTypeText => SelectedCable == null ? "" : $"Cable: {SelectedCable.Type}";
    public string SelectedCableRoute => SelectedCable == null ? "" : $"{SelectedCable.FromNodeId} → {SelectedCable.ToNodeId}";

    public string ClockText
    {
        get
        {
            if (Timeline == null || Timeline.Frames.Count == 0) return "--";
            int h = Math.Clamp(CurrentHour, 0, Timeline.Frames.Count - 1);
            return $"{Timeline.Frames[h].TimeLabel}   |   {SecondsIntoHour:F1}s / {SecondsPerHour:F1}s";
        }
    }

    public bool HasSelection => SelectedNode != null;
    public string SelectedTypeText => SelectedNode switch
    {
        GeneratorNode g => $"Generator: {g.GeneratorType}",
        SubstationNode s => $"Substation: {s.SubstationType}",
        ConsumerNode c => $"Consumer: {c.ConsumerType}",
        _ => ""
    };

    public MainViewModel()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += OnTimerTick;
        Calendar = new StartDayCalendar(() => DraftStartDay, d => DraftStartDay = d, () => (int)DraftDuration);


        Blueprint = XmlMapLoader.Load(MapPaths.LoadPath);
        Editor = new BlueprintEditor(OnEditorBlueprintChanged);
        Editor.AttachBlueprint(Blueprint);

        if (Blueprint != null)
        {
            var imp = LineParameters.Calculate(Blueprint);
            for (int i = 0; i < imp.Length; i++)
                Debug.WriteLine(
                    $"{Blueprint.Cables[i].Id}: {imp[i].LengthKm:F1} km | R={imp[i].RPu:F4} pu | X={imp[i].XPu:F4} pu");

            RunSimulation();
        }
    }

    void RunSimulation()
    {
        if (Blueprint == null) return;

        var events = new List<SimEvent> { new(30, SimEventType.BreakCable, "Cable1") }; 
        Timeline = Simulator.Run(Blueprint, events, Blueprint.SimDuration*24);

        var f = Timeline.Frames[0];
        Debug.WriteLine(
            $"{Blueprint.TownName}: {Blueprint.Nodes.Count} nodes, {Blueprint.Cables.Count} cables");
    }

    [RelayCommand]
    private void SetMode(string mode)
    {
        IsLiveMapMode = mode == "LiveMap";
    }

    [RelayCommand]
    public void RemoveSelection()
    {
        if(SelectedNode is { } node)
    {
            Blueprint.Cables.RemoveAll(c => c.FromNodeId == node.Id || c.ToNodeId == node.Id);
            Blueprint.Nodes.Remove(node);
            SelectedNode = null;
        }
    else if (SelectedCable is { } cable)
        {
            Blueprint.Cables.Remove(cable);
            SelectedCable = null;
        }
        else return;

        Editor.RefreshAvailableNodes();   
        OnEditorBlueprintChanged();      
    }

    [RelayCommand]
    public void SaveMap()
    {
        if (Blueprint is null) return;
        XmlMapLoader.Save(Blueprint, MapPaths.UserMap);
    }

    [RelayCommand]
    public void ResetMap()
    {
        Pause();
        SelectedNode = null;
        SelectedCable = null;

        try { Blueprint = XmlMapLoader.Load(MapPaths.LoadPath); }
        catch (Exception ex)
        {
            Debug.WriteLine($"load failed: {ex.Message}");
            Blueprint = XmlMapLoader.Load(MapPaths.DefaultMap);
        }

        CurrentHour = 0;
        SecondsIntoHour = 0;
        RunSimulation();
    }

    [RelayCommand]
    private void OpenConfig()
    {
        if (Blueprint is null) return;
        DraftTownName = Blueprint.TownName;
        DraftDuration = Blueprint.SimDuration;
        DraftStartDay = Blueprint.StartDayOfYear;
        Calendar.SyncToStartDay();
        IsConfigOpen = true;
    }

    [RelayCommand]
    private void CloseConfig()
    {
        IsConfigOpen = false;
        IsEditingTownName = IsEditingDuration = IsChangingStartDay = false;
    }

    [RelayCommand]
    private void SaveConfig()
    {
        if (Blueprint is null) return;

        int duration = (int)Math.Clamp(Math.Round(DraftDuration), 1, 365);
        int startDay = Math.Clamp(DraftStartDay, 1, 365);
        bool rerun = duration != Blueprint.SimDuration || startDay != Blueprint.StartDayOfYear;

        if (!string.IsNullOrWhiteSpace(DraftTownName))
            Blueprint.TownName = DraftTownName.Trim();
        Blueprint.SimDuration = duration;
        Blueprint.StartDayOfYear = startDay;

        CloseConfig();

        if (rerun)
        {
            Pause();
            CurrentHour = 0;
            SecondsIntoHour = 0;
            RunSimulation();
            RedrawRequested?.Invoke(this, EventArgs.Empty);
        }
    }
    
    public StartDayCalendar Calendar { get; }
   
    partial void OnDraftStartDayChanged(int value) => Calendar?.Rebuild();
    partial void OnDraftDurationChanged(double value)
    {
        double c = Math.Clamp(Math.Round(value), 1, 365);
        if (c != value) { DraftDuration = c; return; }
        Calendar?.Rebuild();
    }

    // Time 

    [RelayCommand]
    public void TogglePlay()
    {
        if (IsPlaying) { Pause(); return; }
        if (Timeline == null || Timeline.Frames.Count == 0) return;

        if (CurrentHour >= Timeline.Frames.Count - 1)
        {
            CurrentHour = 0;
            SecondsIntoHour = 0;
        }
        Play();
    }

    [RelayCommand]
    public void StepForward()
    {
        Pause();
        if (Timeline == null) return;
        CurrentHour = Math.Min(CurrentHour + 1, Timeline.Frames.Count - 1);
        SecondsIntoHour = 0;
    }

    [RelayCommand]
    public void StepBack()
    {
        Pause();
        CurrentHour = Math.Max(CurrentHour - 1, 0);
        SecondsIntoHour = 0;
    }
    [RelayCommand]
    public void NextDay()
    {
        Pause();
        if (Timeline == null || Timeline.Frames.Count == 0) return;
        int target = (CurrentHour / 24 + 1) * 24;          
        if (target > Timeline.Frames.Count - 1) return;    
        CurrentHour = target;
        SecondsIntoHour = 0;
    }
    [RelayCommand]
    public void PreviousDay()
    {
        Pause();
        CurrentHour = Math.Max((CurrentHour / 24 - 1) * 24, 0);   
        SecondsIntoHour = 0;
    }

    public void Play()
    {
        _lastTickTimestamp = Stopwatch.GetTimestamp();
        IsPlaying = true;
        _timer.Start();
    }

    public void Pause()
    {
        _timer.Stop();
        IsPlaying = false;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (Timeline == null || Timeline.Frames.Count == 0) { Pause(); return; }

        double dt = Stopwatch.GetElapsedTime(_lastTickTimestamp).TotalSeconds;
        _lastTickTimestamp = Stopwatch.GetTimestamp();

        double t = SecondsIntoHour + dt;
        int last = Timeline.Frames.Count - 1;

        while (t >= SecondsPerHour)
        {
            t -= SecondsPerHour;
            if (CurrentHour >= last)
            {
                SecondsIntoHour = 0;
                Pause();
                return;
            }
            CurrentHour++;
        }
        SecondsIntoHour = t;
    }

    partial void OnCurrentHourChanged(int value) => RefreshSelectedState();
    partial void OnTimelineChanged(SimulationTimeline? value) => RefreshSelectedState();

    partial void OnSelectedNodeChanged(MapNode? value)
    {
        if (value != null) SelectedCable = null;
        RefreshSelectedState();
    }

    partial void OnSelectedCableChanged(GridCable? value)
    {
        if (value != null) SelectedNode = null;
        RefreshSelectedState();
    }

    void RefreshSelectedState()
    {
        SelectedState = null;
        SelectedCableState = null;
        if (Timeline == null || Timeline.Frames.Count == 0) return;
        int h = Math.Clamp(CurrentHour, 0, Timeline.Frames.Count - 1);

        if (SelectedNode != null && Timeline.Frames[h].NodeStates.TryGetValue(SelectedNode.Id, out var s))
            SelectedState = s;
        if (SelectedCable != null && Timeline.Frames[h].CableStates.TryGetValue(SelectedCable.Id, out var cs))
            SelectedCableState = cs;
    }
    private void OnEditorBlueprintChanged()
    {
        if (Blueprint is null) return;
        RunSimulation();
        OnPropertyChanged(nameof(Blueprint));
        RedrawRequested?.Invoke(this, EventArgs.Empty);
    }

}
