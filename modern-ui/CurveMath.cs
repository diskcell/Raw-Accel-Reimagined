using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RawAccelModern
{
    /// <summary>
    /// Plain (x, y) pair used by the pure LUT math helpers. Kept independent from System.Windows.Point
    /// so CurveMath can be unit tested without referencing WPF assemblies.
    /// </summary>
    internal struct CurvePoint
    {
        public double X;
        public double Y;

        internal CurvePoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    internal sealed class CurveParameter
    {
        internal readonly string Key;
        internal readonly string Label;
        internal readonly double DefaultValue;
        private readonly double minimum;
        private readonly bool includeMinimum;
        private readonly double maximum;

        internal CurveParameter(string key, string label, double defaultValue, double minimum,
            bool includeMinimum = false, double maximum = Double.MaxValue)
        {
            Key = key;
            Label = label;
            DefaultValue = defaultValue;
            this.minimum = minimum;
            this.includeMinimum = includeMinimum;
            this.maximum = maximum;
        }

        internal bool IsCap { get { return Key == "x" || Key == "y"; } }

        internal bool IsValid(double value)
        {
            return (includeMinimum ? value >= minimum : value > minimum) && value <= maximum;
        }
    }

    /// <summary>
    /// Pure curve and LUT math extracted from the main window. Nothing here touches WPF controls,
    /// the driver wrapper or files, so every method can be unit tested in isolation.
    /// </summary>
    internal static class CurveMath
    {
        private static readonly CurveParameter Smooth = new CurveParameter("smooth", "Curve Smoothness", 0.5, 0, true, 1);
        private static readonly Dictionary<string, CurveParameter[]> ModeParameters =
            new Dictionary<string, CurveParameter[]>(StringComparer.OrdinalIgnoreCase)
            {
                { "jump", new[]
                    {
                        new CurveParameter("x", "Jump Speed", 15, 0),
                        new CurveParameter("y", "Jump Multiplier", 1.5, 0),
                        Smooth
                    }
                },
                { "synchronous", new[]
                    {
                        new CurveParameter("syncSpeed", "Sync Speed", 5, 0),
                        new CurveParameter("motivity", "Motivity", 1.5, 1),
                        new CurveParameter("gamma", "Gamma", 1, 0),
                        Smooth
                    }
                },
                { "power", new[]
                    {
                        new CurveParameter("exponentPower", "Power Exponent", 0.05, 0),
                        new CurveParameter("scale", "Power Scale", 1, 0),
                        new CurveParameter("outputOffset", "Power Output Offset", 0, 0, true),
                        new CurveParameter("x", "Power Input Cap", 15, 0, true),
                        new CurveParameter("y", "Power Output Cap", 1.5, 0, true)
                    }
                }
            };

        internal static IList<CurveParameter> GetModeParameters(string mode)
        {
            CurveParameter[] parameters;
            return ModeParameters.TryGetValue(mode, out parameters) ? Array.AsReadOnly(parameters) : null;
        }

        internal static bool IsPowerCapValid(string mode, double input, double output, double offset)
        {
            if (mode == "in_out" && (input <= 0 || output <= 0)) return false;
            return mode == "input" || output == 0 || output >= offset;
        }

        internal static List<double> SamplePreview(double maximumInputSpeed, Func<double, double> ratioAtSpeed)
        {
            List<double> values = new List<double>(101);
            for (int i = 0; i <= 100; i++)
            {
                double speed = Math.Max(0.01, maximumInputSpeed * (i / 100.0));
                double ratio = ratioAtSpeed(speed);
                // Leave headroom for graph ticks and reject unusable results before drawing.
                if (Double.IsNaN(ratio) || Math.Abs(ratio) > Double.MaxValue / 128)
                    throw new ArithmeticException("The engine returned a non-finite or out-of-range curve.");
                values.Add(Math.Max(0, ratio));
            }
            return values;
        }

        internal static List<double> SampleNaturalFallback(double maximumInputSpeed, double sensitivity, double offset, double decay, double limit)
        {
            decay = Math.Max(0.01, decay);
            limit = Math.Max(0, limit);
            List<double> values = new List<double>(101);
            for (int i = 0; i <= 100; i++)
            {
                double speed = maximumInputSpeed * i / 100.0;
                double rise = speed <= offset ? 0 : 1 - Math.Exp(-(speed - offset) * decay / 22.0);
                values.Add(sensitivity * (1 + rise * limit / 2.0));
            }
            return values;
        }

        /// <summary>
        /// Parses a user typed number, accepting both '.' and ',' as decimal separator.
        /// Returns <paramref name="fallback"/> when the text is null, empty or not a number.
        /// </summary>
        internal static double ParseNumber(string text, double fallback)
        {
            double value;
            return Double.TryParse((text ?? String.Empty).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? value : fallback;
        }

        internal static double Clamp(double value, double minimum, double maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        /// <summary>
        /// Smooths a sampled series with an exponential moving average. <paramref name="halfLife"/> is the
        /// time after which a sample is weighted at half its original value (0 = no smoothing) and
        /// <paramref name="cap"/> optionally limits each sample (0 = no cap).
        /// </summary>
        internal static List<double> SmoothValues(IList<double> source, double halfLife, double cap)
        {
            List<double> result = new List<double>();
            if (source == null || source.Count == 0) return result;
            double previous = cap > 0 ? Math.Min(source[0], cap) : source[0];
            double blend = halfLife <= 0 ? 1.0 : 1.0 - Math.Exp(-2.0 / Math.Max(0.1, halfLife));
            foreach (double sample in source)
            {
                double target = cap > 0 ? Math.Min(sample, cap) : sample;
                previous += (target - previous) * blend;
                result.Add(previous);
            }
            return result;
        }

        /// <summary>Arrow length used by the directional preview for a given output/input ratio.</summary>
        internal static double AxisArrowLength(double ratio, double baseLength)
        {
            return baseLength + Math.Log10(Math.Max(0.1, ratio)) * baseLength * 0.48;
        }

        /// <summary>
        /// Rounds a desired chart input maximum up to a "nice" value (1, 2, 2.5, 5 or 10 times a power of ten).
        /// Invalid or non-positive input returns <paramref name="minimum"/>.
        /// </summary>
        internal static double RoundUpChartInputMaximum(double value, double minimum)
        {
            if (Double.IsNaN(value) || Double.IsInfinity(value) || value <= 0) return minimum;
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)));
            double[] increments = { 1, 2, 2.5, 5, 10 };
            foreach (double increment in increments)
            {
                double candidate = increment * magnitude;
                if (candidate >= value) return candidate;
            }
            return 10 * magnitude;
        }

        /// <summary>
        /// Finds the curve sample whose output (input * ratio) is closest to <paramref name="outputSpeed"/>.
        /// The curve holds <c>ratio</c> samples evenly spaced from 0 to <paramref name="maximumInput"/>.
        /// </summary>
        internal static void FindCurvePositionFromOutput(IList<double> curve, double maximumInput, double outputSpeed, out double inputSpeed, out double ratio)
        {
            inputSpeed = 0;
            ratio = curve == null || curve.Count == 0 ? 1 : curve[0];
            if (curve == null || curve.Count < 2) return;
            double bestDifference = Double.MaxValue;
            for (int i = 0; i < curve.Count; i++)
            {
                double candidateInput = maximumInput * i / (curve.Count - 1.0);
                double candidateOutput = candidateInput * curve[i];
                double difference = Math.Abs(candidateOutput - outputSpeed);
                if (difference < bestDifference)
                {
                    bestDifference = difference;
                    inputSpeed = candidateInput;
                    ratio = curve[i];
                }
            }
        }

        /// <summary>
        /// Linearly interpolates the curve ratio at <paramref name="inputSpeed"/> (clamped to [0, maximumInput]).
        /// Returns 1 when the curve has no samples.
        /// </summary>
        internal static double CurveRatioAt(IList<double> curve, double maximumInput, double inputSpeed)
        {
            if (curve == null || curve.Count == 0) return 1;
            if (maximumInput <= 0) return curve[0];
            double position = Math.Max(0, Math.Min(maximumInput, inputSpeed)) / maximumInput * (curve.Count - 1);
            int lower = (int)Math.Floor(position);
            int upper = Math.Min(curve.Count - 1, lower + 1);
            double fraction = position - lower;
            return curve[lower] * (1 - fraction) + curve[upper] * fraction;
        }

        /// <summary>
        /// Parses free-edit LUT points written as "x,y;x,y" (also accepting line breaks as separators).
        /// Requires between 2 and <paramref name="maximumPoints"/> points, non-negative finite coordinates
        /// and strictly ascending X values separated by at least <paramref name="minimumGap"/>.
        /// </summary>
        internal static bool TryParseLutPoints(string text, int maximumPoints, double minimumGap, out List<CurvePoint> points)
        {
            points = new List<CurvePoint>();
            string[] entries = (text ?? String.Empty).Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (entries.Length < 2 || entries.Length > maximumPoints) return false;

            double previousX = Double.NegativeInfinity;
            foreach (string entry in entries)
            {
                string[] coordinates = entry.Trim().Split(',');
                double x;
                double y;
                if (coordinates.Length != 2 ||
                    !Double.TryParse(coordinates[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                    !Double.TryParse(coordinates[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                    Double.IsNaN(x) || Double.IsInfinity(x) || Double.IsNaN(y) || Double.IsInfinity(y) ||
                    x < 0 || y < 0 || x - previousX < minimumGap)
                {
                    points.Clear();
                    return false;
                }
                points.Add(new CurvePoint(x, y));
                previousX = x;
            }
            return true;
        }

        /// <summary>
        /// Orders LUT points by X, drops negative coordinates, keeps at most <paramref name="maximumPoints"/>
        /// and collapses points whose X values differ by less than <paramref name="minimumGap"/> (the later one wins).
        /// </summary>
        internal static List<CurvePoint> NormalizeLutPoints(IList<CurvePoint> points, int maximumPoints, double minimumGap)
        {
            List<CurvePoint> ordered = (points ?? new List<CurvePoint>())
                .Where(point => point.X >= 0 && point.Y >= 0)
                .OrderBy(point => point.X)
                .Take(maximumPoints)
                .ToList();
            List<CurvePoint> result = new List<CurvePoint>();
            foreach (CurvePoint point in ordered)
            {
                if (result.Count > 0 && Math.Abs(result[result.Count - 1].X - point.X) < minimumGap)
                    result[result.Count - 1] = point;
                else
                    result.Add(point);
            }
            return result;
        }

        /// <summary>Builds the identity LUT (y = x) with <paramref name="intervalCount"/> intervals of <paramref name="step"/>.</summary>
        internal static List<CurvePoint> CreateIdentityLutPoints(double step, int intervalCount)
        {
            List<CurvePoint> result = new List<CurvePoint>();
            for (int i = 0; i <= intervalCount; i++)
            {
                double x = i * step;
                result.Add(new CurvePoint(x, x));
            }
            return result;
        }
    }
}
