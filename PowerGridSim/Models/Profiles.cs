using Avalonia.Media.Imaging;
using System;

namespace PowerGridSim.Models
{
    internal static class LoadProfiles
    {
        public static readonly double[] Solar = { 0.0, 0.0, 0.0, 0.0, 0.0, 0.1, 0.3, 0.6, 0.8, 1.0, 1.0, 0.9, 0.7, 0.4, 0.2, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 };
        public static readonly double[] Wind = { 0.6, 0.6, 0.7, 0.7, 0.8, 0.8, 0.7, 0.6, 0.5, 0.5, 0.6, 0.7, 0.8, 0.8, 0.7, 0.6, 0.6, 0.7, 0.8, 0.9, 0.8, 0.7, 0.6, 0.6 };
        public static readonly double[] Industrial = { 0.3, 0.3, 0.3, 0.4, 0.5, 0.7, 0.9, 1.0, 1.0, 1.0, 1.0, 1.0, 0.9, 0.9, 0.9, 0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3, 0.3, 0.3 };
        public static readonly double[] Commercial = { 0.1, 0.1, 0.1, 0.1, 0.2, 0.4, 0.7, 0.9, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 0.9, 0.8, 0.7, 0.6, 0.4, 0.3, 0.2, 0.1, 0.1, 0.1 };
        public static readonly double[] Residential = { 0.2, 0.15, 0.15, 0.15, 0.2, 0.3, 0.5, 0.6, 0.5, 0.4, 0.4, 0.4, 0.4, 0.4, 0.4, 0.5, 0.7, 0.9, 1.0, 0.9, 0.7, 0.5, 0.3, 0.2 };

        public static double At(double[] profile, int hour) => profile[((hour % 24) + 24) % 24];
    }
    // months 1-12, seasons 13-17, annum 18
    internal static class UKTemps_avg
    {
        public static readonly double[] Values = { 3.8, 5.1, 7.8, 10.9, 13.8, 17.7, 19.0, 17.9, 14.4, 11.9, 8.9, 6.9, 5.31, 10.82, 18.19, 11.73, 11.54 };
    }
    internal static class UKTemps_min
    {
        public static readonly double[] Values = { 0.6, 2.2, 2.6, 5.0, 8.2, 12.4, 13.8, 12.3, 9.8, 8.7, 5.8, 4.0, 2.49, 5.29, 12.84, 8.12, 7.16 };
    }
    internal static class UKTemps_max
    {
        public static readonly double[] Values = { 7.0, 8.1, 12.9, 16.8, 19.3, 22.9, 24.3, 23.4, 19.0, 15.1, 12.0, 9.8, 8.16, 16.35, 23.58, 15.37, 15.94 };
    }

    internal readonly record struct CableConstructionProfile(
        double ColdWeight,
        double HotWeight,
        double EnvironmentOffsetC,
        double MaxRiseC,
        double TimeConstantHours,
        double HeatStressMultiplier);

    internal static class ConstructionProfiles
    {
        public const double ReferenceTempC = 11.54;//mean annul

        public static CableConstructionProfile For(NodeCableConstruction construction) => construction switch
        {
            NodeCableConstruction.Underground => new(
                ColdWeight: 0.40,
                HotWeight: 0.90,
                EnvironmentOffsetC: 3.0,
                MaxRiseC: 70.0,
                TimeConstantHours: 8.0,
                HeatStressMultiplier: 1.35),

            NodeCableConstruction.SubSea => new(
                ColdWeight: 0.20,
                HotWeight: 0.30,
                EnvironmentOffsetC: -2.0,
                MaxRiseC: 45.0,
                TimeConstantHours: 14.0,
                HeatStressMultiplier: 0.80),

            _ => new( //Overground
                ColdWeight: 1.00,
                HotWeight: 1.00,
                EnvironmentOffsetC: 0.0,
                MaxRiseC: 55.0,
                TimeConstantHours: 1.5,
                HeatStressMultiplier: 1.00)
        };
    }
}
