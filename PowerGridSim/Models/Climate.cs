using System;

namespace PowerGridSim.Models
{
    internal static class Climate
    {
        public const double MaxDailyDelta = 6.0;

        private static readonly double[] MonthMid = { 16, 45, 75, 105, 136, 166, 197, 228, 258, 289, 319, 350 };
        private static double? _ambientC;

        public static void Reset(double? initialAmbientC = null) => _ambientC = initialAmbientC;

        public static double AmbientC(int dayOfYear, double avgBias = 0.35)
        {
            var (avg, min, max) = MonthlyNormals(dayOfYear);
            if (max < min) max = min;

            double raw = min + Random.Shared.NextDouble() * (max - min);
            double w = Math.Clamp(avgBias, 0.0, 1.0);
            double trueC = Math.Clamp(raw * (1.0 - w) + avg * w, min, max);

            if (_ambientC is not double prev)
            {
                _ambientC = trueC;
                return trueC;
            }

            double delta = trueC - prev;
            double step = Random.Shared.NextDouble() * MaxDailyDelta;
            double next = prev + Math.Sign(delta) * Math.Min(Math.Abs(delta), step);

            _ambientC = next;
            return next;
        }

        private static (double Avg, double Min, double Max) MonthlyNormals(int dayOfYear)
        {
            double d = ((dayOfYear - 1) % 365 + 365) % 365 + 1;

            int i = 11;
            for (int k = 0; k < 12; k++)
                if (MonthMid[k] <= d) i = k;

            int next = (i + 1) % 12;
            double start = MonthMid[i];
            double end = next == 0 ? MonthMid[0] + 365.0 : MonthMid[next];
            double cur = (i == 11 && d < MonthMid[11]) ? d + 365.0 : d;

            double t = end > start ? Math.Clamp((cur - start) / (end - start), 0.0, 1.0) : 0.0;
            double smooth = 0.5 * (1.0 - Math.Cos(Math.PI * t));

            return (
                Lerp(UKTemps_avg.Values[i], UKTemps_avg.Values[next], smooth),
                Lerp(UKTemps_min.Values[i], UKTemps_min.Values[next], smooth),
                Lerp(UKTemps_max.Values[i], UKTemps_max.Values[next], smooth)
            );
        }

        private static double Lerp(double a, double b, double t) => a + (b - a) * t; // Linear Interpolation
    }
}