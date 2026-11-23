using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PowerGridSim.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;

namespace PowerGridSim.ViewModels;

public enum EditMode
{
    Node,
    Cable
}

public partial class BlueprintEditor : ObservableObject
{
    private const double WorldW = 9600, WorldH = 5400;
    private const double MaxRatingMva = 10000;
    private readonly Action _onBlueprintChanged;
    private PowerGridBlueprint? _blueprint;

    [ObservableProperty]
    private bool _isPopupOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNodeMode), nameof(IsCableMode))]
    private EditMode _mode = EditMode.Node;

    public bool IsNodeMode => Mode == EditMode.Node;
    public bool IsCableMode => Mode == EditMode.Cable;
    public IReadOnlyList<EditMode> Modes { get; } =
    Enum.GetValues<EditMode>();

    //  SHARED
    [ObservableProperty]
    private string _nameInput = string.Empty;

    [ObservableProperty]
    private string _nominalMvaInput = "100";

    //  NODES

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(IsGeneratorSelected),
        nameof(IsSubstationSelected),
        nameof(IsConsumerSelected))]
    private PowerGridBlueprint.NewNodeType _selectedNodeType =
        PowerGridBlueprint.NewNodeType.DistributionSubstation;

    public bool IsGeneratorSelected => SelectedNodeType is
        PowerGridBlueprint.NewNodeType.PowerPlant or
        PowerGridBlueprint.NewNodeType.AlternativeGeneration or
        PowerGridBlueprint.NewNodeType.HVDC_Link;

    public bool IsSubstationSelected => SelectedNodeType is
        PowerGridBlueprint.NewNodeType.TransmissionSubstation or
        PowerGridBlueprint.NewNodeType.GridSupplyPoint or
        PowerGridBlueprint.NewNodeType.DistributionSubstation;

    public bool IsConsumerSelected => SelectedNodeType is
        PowerGridBlueprint.NewNodeType.IndustrialConsumer or
        PowerGridBlueprint.NewNodeType.CommercialConsumer or
        PowerGridBlueprint.NewNodeType.ResidentialConsumer;

    [ObservableProperty]
    private string _xInput = "4500";

    [ObservableProperty]
    private string _yInput = "2500";

    [ObservableProperty]
    private string _nominalKvInput = "0"; // 0 = use DefaultKV

    // Generator
    [ObservableProperty]
    private string _voltageSetpointPuInput = "1.02";

    [ObservableProperty]
    private string _minMvarInput = "0";

    [ObservableProperty]
    private string _maxMvarInput = "0";

    // Substation
    [ObservableProperty]
    private string _primaryKvInput = "0";

    [ObservableProperty]
    private string _secondaryKvInput = "0";

    // Consumer
    [ObservableProperty]
    private string _powerFactorInput = "0"; // 0 =type default

    //  CABLE

    [ObservableProperty]
    private NodeCableType _cableType = NodeCableType.DistributionLine;

    [ObservableProperty]
    private string? _fromNodeId;

    [ObservableProperty]
    private string? _toNodeId;

    [ObservableProperty]
    private string _lengthKmInput = "0"; // 0 =  LineParameters

    [ObservableProperty]
    private string _repairHoursInput = "4";

    // Validation

    [ObservableProperty]
    private string? _validationError;

    public ObservableCollection<string> AvailableNodeIds { get; } = new();

    public IReadOnlyList<PowerGridBlueprint.NewNodeType> NodeTypes { get; } =
        Enum.GetValues<PowerGridBlueprint.NewNodeType>();

    public IReadOnlyList<NodeCableType> CableTypes { get; } =
        Enum.GetValues<NodeCableType>();

    public BlueprintEditor(Action onBlueprintChanged)
    {
        _onBlueprintChanged = onBlueprintChanged ?? throw new ArgumentNullException(nameof(onBlueprintChanged));
        ApplyNodeDefaults();
    }

    partial void OnSelectedNodeTypeChanged(PowerGridBlueprint.NewNodeType value) => ApplyNodeDefaults();
    partial void OnCableTypeChanged(NodeCableType value) { if (Mode == EditMode.Cable) NominalMvaInput = DefaultCableRating(value); }
    partial void OnModeChanged(EditMode value)
    {
        ValidationError = null;
        NominalMvaInput = value == EditMode.Node ? DefaultNodeRating(SelectedNodeType) : DefaultCableRating(CableType);
    }

    private void ApplyNodeDefaults()
    {
        if (Mode == EditMode.Node) NominalMvaInput = DefaultNodeRating(SelectedNodeType);
        PowerFactorInput = SelectedNodeType switch
        {
            PowerGridBlueprint.NewNodeType.IndustrialConsumer => "0.90",
            PowerGridBlueprint.NewNodeType.CommercialConsumer => "0.95",
            _ => "0.97"
        };
    }

    private static string DefaultNodeRating(PowerGridBlueprint.NewNodeType t) => t switch
    {
        PowerGridBlueprint.NewNodeType.PowerPlant => "1000",
        PowerGridBlueprint.NewNodeType.AlternativeGeneration => "150",
        PowerGridBlueprint.NewNodeType.HVDC_Link => "500",
        PowerGridBlueprint.NewNodeType.TransmissionSubstation => "2000",
        PowerGridBlueprint.NewNodeType.GridSupplyPoint => "1000",
        PowerGridBlueprint.NewNodeType.DistributionSubstation => "500",
        PowerGridBlueprint.NewNodeType.IndustrialConsumer => "500",
        PowerGridBlueprint.NewNodeType.CommercialConsumer => "300",
        _ => "300"
    };

    private static string DefaultCableRating(NodeCableType t) =>
        t == NodeCableType.TransmissionLine ? "500" : "300";

    public void AttachBlueprint(PowerGridBlueprint? blueprint)
    {
        _blueprint = blueprint;
        RefreshAvailableNodes();
    }

    public void RefreshAvailableNodes()
    {
        AvailableNodeIds.Clear();
        if (_blueprint is null) return;

        foreach (var node in _blueprint.Nodes)
            AvailableNodeIds.Add(node.Id);

        FromNodeId ??= AvailableNodeIds.FirstOrDefault();
        ToNodeId ??= AvailableNodeIds.Skip(1).FirstOrDefault() ?? AvailableNodeIds.FirstOrDefault();
    }

    [RelayCommand]
    public void OpenPopup(EditMode mode)
    {
        if (_blueprint is null) return;

        RefreshAvailableNodes();
        ValidationError = null;
        if (Mode == mode) OnModeChanged(mode); else Mode = mode;
        NameInput = string.Empty;
        IsPopupOpen = true;
    }

    [RelayCommand]
    public void CancelPopup()
    {
        ValidationError = null;
        IsPopupOpen = false;
    }

    [RelayCommand]
    public void ConfirmAdd()
    {
        if (_blueprint is null) { ValidationError = "No active blueprint loaded."; return; }
        ValidationError = null;

        if (Mode == EditMode.Node)
        {
            if (!TryCreateNode(out var node, out var error)) { ValidationError = error; return; }
            _blueprint.Nodes.Add(node!);
        }
        else
        {
            if (!TryCreateCable(out var cable, out var error)) { ValidationError = error; return; }
            _blueprint.Cables.Add(cable!);
        }

        var blueprintErrors = _blueprint.Validate();
        if (blueprintErrors.Count > 0)
        {
            ValidationError = string.Join("; ", blueprintErrors);
            if (Mode == EditMode.Node) _blueprint.Nodes.RemoveAt(_blueprint.Nodes.Count - 1);
            else _blueprint.Cables.RemoveAt(_blueprint.Cables.Count - 1);
            return;
        }

        RefreshAvailableNodes();
        IsPopupOpen = false;
        _onBlueprintChanged();
    }

    private bool TryCreateNode(out MapNode? node, out string? error)
    {
        node = null; error = null;

        if (!TryParseDouble(XInput, out double x) || !TryParseDouble(YInput, out double y))
        { error = "X and Y must be valid numbers."; return false; }
        if (x < 0 || x > WorldW || y < 0 || y > WorldH)
        { error = $"X must be 0 – {WorldW:0} and Y 0 – {WorldH:0}"; return false; }

        if (!TryParseDouble(NominalMvaInput, out double mva) || mva <= 0 || mva > MaxRatingMva)
        { error = $"Rating must be between 0 and {MaxRatingMva:0} MVA"; return false; }

        if (!TryParseDouble(NominalKvInput, out double nominalKv) || nominalKv < 0 || nominalKv > 1000)
        { error = "Nominal kV must be 0 (default) to 1000"; return false; }

        var nextId = NextUniqueId(GetNodeIdPrefix(SelectedNodeType), _blueprint!.Nodes.Select(n => n.Id), "-");
        var created = PowerGridBlueprint.NodeCreation.Create(SelectedNodeType, NameInput, x, y);
        created.Id = nextId;
        created.Name = string.IsNullOrWhiteSpace(NameInput) ? nextId : NameInput.Trim();
        created.Rating = new PowerRating(mva);
        created.NominalKV = nominalKv;   // 0 = DefaultKV

        switch (created)
        {
            case GeneratorNode gen:
                if (!TryParseDouble(VoltageSetpointPuInput, out double vSet) || vSet < 0.9 || vSet > 1.1)
                { error = "Voltage setpoint must be between 0.90 and 1.10 pu"; return false; }
                if (!TryParseDouble(MinMvarInput, out double minQ) || !TryParseDouble(MaxMvarInput, out double maxQ))
                { error = "Min/Max Mvar must be valid numbers (0 = default)"; return false; }
                if (minQ > maxQ)
                { error = "Min Mvar cannot be greater than Max Mvar."; return false; }
                gen.VoltageSetpointPu = vSet;
                gen.MinMvar = minQ;
                gen.MaxMvar = maxQ;
                break;

            case SubstationNode sub:
                if (!TryParseDouble(PrimaryKvInput, out double priKv) || priKv < 0 || priKv > 1000 ||
                    !TryParseDouble(SecondaryKvInput, out double secKv) || secKv < 0 || secKv > 1000)
                { error = "Primary/Secondary kV must be 0 (default) to 1000"; return false; }
                sub.PrimaryKV = priKv;
                sub.SecondaryKV = secKv;
                break;

            case ConsumerNode con:
                if (!TryParseDouble(PowerFactorInput, out double pf) || pf < 0.5 || pf > 1.0)
                { error = "Power factor must be between 0.5 and 1.0"; return false; }
                con.PowerFactor = pf;
                break;
        }

        node = created;
        return true;
    }

    private bool TryCreateCable(out GridCable? cable, out string? error)
    {
        cable = null; error = null;

        if (string.IsNullOrWhiteSpace(FromNodeId) || string.IsNullOrWhiteSpace(ToNodeId))
        { error = "Both From and To nodes must be selected"; return false; }
        if (FromNodeId == ToNodeId)
        { error = "From and To nodes cannot be the same"; return false; }
        if (_blueprint!.Cables.Any(c =>
                (c.FromNodeId == FromNodeId && c.ToNodeId == ToNodeId) ||
                (c.FromNodeId == ToNodeId && c.ToNodeId == FromNodeId)))
        { error = "A cable between these nodes already exists"; return false; }

        if (!TryParseDouble(NominalMvaInput, out double mva) || mva <= 0 || mva > MaxRatingMva)
        { error = $"Rating must be between 0 and {MaxRatingMva:0} MVA"; return false; }

        if (!TryParseDouble(LengthKmInput, out double lengthKm) || lengthKm < 0 || lengthKm > 1000)
        { error = "Length must be 0 (auto) to 1000 km"; return false; }

        if (!TryParseDouble(RepairHoursInput, out double repairHours) || repairHours < 0 || repairHours > 720)
        { error = "Repair hours must be 0 – 720"; return false; }

        var nextId = NextUniqueId("Cable", _blueprint.Cables.Select(c => c.Id), "");

        cable = new GridCable
        {
            Id = nextId,
            Name = string.IsNullOrWhiteSpace(NameInput) ? nextId : NameInput.Trim(),
            Type = CableType,
            FromNodeId = FromNodeId,
            ToNodeId = ToNodeId,
            LengthKm = lengthKm,
            RepairHours = repairHours,
            Rating = new PowerRating(mva)
        };
        return true;
    }

    private static string GetNodeIdPrefix(PowerGridBlueprint.NewNodeType type) => type switch
    {
        PowerGridBlueprint.NewNodeType.PowerPlant => "Genr-PowerPlant",
        PowerGridBlueprint.NewNodeType.AlternativeGeneration => "Gen-Alternative",
        PowerGridBlueprint.NewNodeType.HVDC_Link => "Genr-HVDC",
        PowerGridBlueprint.NewNodeType.TransmissionSubstation => "SbStn-Transmission",
        PowerGridBlueprint.NewNodeType.GridSupplyPoint => "SbStn-GSP",
        PowerGridBlueprint.NewNodeType.DistributionSubstation => "SbStn-Distribution",
        PowerGridBlueprint.NewNodeType.IndustrialConsumer => "Cons-Industrial",
        PowerGridBlueprint.NewNodeType.CommercialConsumer => "Cons-Commercial",
        PowerGridBlueprint.NewNodeType.ResidentialConsumer => "Cons-Residential",
        _ => type.ToString()
    };

    private static string NextUniqueId(string prefix, IEnumerable<string> existingIds, string separator)
    {
        var set = existingIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int n = 1;
        while (set.Contains($"{prefix}{separator}{n}"))
            n++;
        return $"{prefix}{separator}{n}";
    }

    private static bool TryParseDouble(string? text, out double value) =>
        double.TryParse(
            text?.Trim(),
            NumberStyles.Float | NumberStyles.AllowThousands,
            CultureInfo.InvariantCulture,
            out value);

}