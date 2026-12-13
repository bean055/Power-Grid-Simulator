using System;
using System.Collections.Generic;
using static PowerGridSim.Models.Record;

namespace PowerGridSim.Models
{
    public sealed class CableThermals
    {
        private readonly Dictionary<string, double> _conductorTempC = new();
        private readonly Dictionary<string, int> _overloadHours = new();

        public IReadOnlyDictionary<string, double> ConductorTemperaturesC => _conductorTempC;
        public IReadOnlyDictionary<string, int> OverloadHours => _overloadHours;

        public CableThermals(PowerGridBlueprint bp, double? initialTempC = null)
        {
            ArgumentNullException.ThrowIfNull(bp);
            Reset(bp, initialTempC);
        }

        public void Reset(PowerGridBlueprint bp, double? initialTempC = null)
        {
            ArgumentNullException.ThrowIfNull(bp);

            _conductorTempC.Clear();
            _overloadHours.Clear();

            double baseAmbient = initialTempC ?? Climate.AmbientC(bp.StartDayOfYear);
            foreach (var cable in bp.Cables)
            {
                _conductorTempC[cable.Id] = EffectiveAmbientC(cable, baseAmbient);
                _overloadHours[cable.Id] = 0;
            }
        }

        public double EffectiveAmbientC(GridCable cable, double mapAmbientC)
        {
            ArgumentNullException.ThrowIfNull(cable);

            var p = ConstructionProfiles.For(cable.Construction);
            double diffFromRef = mapAmbientC - ConstructionProfiles.ReferenceTempC;
            double weight = diffFromRef >= 0 ? p.HotWeight : p.ColdWeight;

            return ConstructionProfiles.ReferenceTempC + (diffFromRef * weight) + p.EnvironmentOffsetC;
        }

        public double StepCable(
            GridCable cable,
            double mapAmbientC,
            double loadRatio,
            double deltaHours = 1.0)
        {
            ArgumentNullException.ThrowIfNull(cable);

            var p = ConstructionProfiles.For(cable.Construction);
            double envAmbient = EffectiveAmbientC(cable, mapAmbientC);

            double clampedLoad = Math.Max(0.0, loadRatio);
            double ageFactor = 1.0 + Math.Clamp(cable.AgeYears / 60.0, 0.0, 1.0) * 0.25;
            double heatBoost = envAmbient > 20.0
                ? 1.0 + ((envAmbient - 20.0) / 20.0) * 0.20 * p.HeatStressMultiplier
                : 1.0;

            double heatingRise = p.MaxRiseC * (clampedLoad * clampedLoad) * ageFactor * heatBoost;
            double targetTemp = envAmbient + heatingRise;

            if (!_conductorTempC.TryGetValue(cable.Id, out double currentTemp))
                currentTemp = envAmbient;

            double hours = Math.Max(0.0, deltaHours);
            double alpha = hours > 0.0 ? 1.0 - Math.Exp(-hours / p.TimeConstantHours) : 0.0;
            double nextTemp = currentTemp + (targetTemp - currentTemp) * alpha;

            _conductorTempC[cable.Id] = nextTemp;

            if (clampedLoad > 1.0)
                _overloadHours[cable.Id] = (_overloadHours.TryGetValue(cable.Id, out int h) ? h : 0) + 1;
            else
                _overloadHours[cable.Id] = 0;

            return nextTemp;
        }
    }
}